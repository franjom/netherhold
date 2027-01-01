// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>What a defeat does — docs/research/win-and-defeat.md §7, DK2's general consequence
/// arm: on the death turn the heart's gold becomes neutral piles, rooms go neutral and claimed
/// ground falls; from the fifth turn workers die and the rest leave through the nearest portal,
/// which is neutral by then.</summary>
public class DefeatTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;

    [Fact]
    public void DefeatLeavesAHeldCreatureAloneUntilItIsReleased()
    {
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon();
        goblin.InHand = true;
        int state = goblin.Dk2StateId;
        GameSimulation sim = Simulation(db, world);
        sim.Run(6);
        Assert.Equal(state, goblin.Dk2StateId);
        Assert.NotEqual(CreatureActivity.Leaving, goblin.Activity);
        Assert.NotNull(world.CreatureById(goblin.Id));

        goblin.InHand = false;
        sim.Tick();
        Assert.Equal(CreatureActivity.Leaving, goblin.Activity);
        sim.Run(200);
        Assert.Null(world.CreatureById(goblin.Id));
    }

    [Fact]
    public void OnTheDeathTurn_TheHeartsGoldScatters_RoomsGoNeutral_AndClaimedGroundFalls()
    {
        (GameDatabase db, WorldState world, int deposited, CreatureState imp, CreatureState goblin, CreatureState rivals) = FallenDungeon();
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        sim.Run(1);

        // The heart's stored gold lies on its tiles as neutral piles; the keeper's store is empty.
        Assert.Equal(deposited, FloorGold.Total(world, db));
        Assert.Equal(0, GoldStore.Total(world, Keeper));
        Assert.All(world.Objects.Where(o => FloorGold.IsPile(db, o)), o => Assert.Equal(PlayerIds.Neutral, o.OwnerPlayerId));

        // The heart is kept (its ruin); the lair and the portal go to the neutral player.
        Assert.Equal(Keeper, world.Tile(new TilePos(3, 3)).OwnerPlayerId);
        Assert.Equal(PlayerIds.Neutral, world.Tile(new TilePos(9, 3)).OwnerPlayerId);
        Assert.Equal(PlayerIds.Neutral, world.Tile(new TilePos(12, 3)).OwnerPlayerId);
        Assert.Equal(Rival, world.Tile(new TilePos(9, 8)).OwnerPlayerId);

        // Claimed ground without a room falls to its destroyed terrain: a path to dirt, a wall to rock.
        Assert.Equal(Dk2TerrainFixture.DirtPath, world.Tile(new TilePos(8, 3)).TerrainId);
        // 0x0044FC40(x, y, type, NEUTRAL, 1, 1): the neutral player, ownable or not (Q514).
        Assert.Equal(PlayerIds.Neutral, world.Tile(new TilePos(8, 3)).OwnerPlayerId);
        Assert.Equal(Dk2TerrainFixture.Rock, world.Tile(new TilePos(8, 4)).TerrainId);
        Assert.Equal(PlayerIds.Neutral, world.Tile(new TilePos(8, 4)).OwnerPlayerId);

        // The creatures wait until the fifth turn.
        Assert.True(imp.Health > 0);
        Assert.NotEqual(CreatureActivity.Leaving, goblin.Activity);
        Assert.Contains(sink.Events, e => e.Kind == "dungeon_fell" && e.Detail.Contains("rooms_to_neutral=2"));
        _ = rivals;
    }

    [Fact]
    public void FromTheFifthTurn_WorkersDie_AndTheRestLeaveThroughTheNowNeutralPortal()
    {
        (GameDatabase db, WorldState world, _, CreatureState imp, CreatureState goblin, CreatureState rivals) = FallenDungeon();
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        // Turns 0..4: nothing happens to the creatures (died + 4 < now is first true at turn 5).
        sim.Run(5);
        Assert.True(imp.Health > 0);
        Assert.NotEqual(CreatureActivity.Leaving, goblin.Activity);

        sim.Run(1);
        Assert.Contains(sink.Events, e => e.Kind == "worker_killed" && e.Detail.Contains("creature=" + imp.Id));
        Assert.True(imp.Health == 0 || world.CreatureById(imp.Id) is null);
        Assert.Equal(CreatureActivity.Leaving, goblin.Activity);
        Assert.Equal(CreatureActivity.Idle, rivals.Activity);

        // The portal went neutral on the death turn and is still the way out.
        sim.Run(200);
        Assert.Null(world.CreatureById(goblin.Id));
        Assert.Contains(sink.Events, e => e.Kind == "creature_left" && e.Detail.Contains("creature=" + goblin.Id));
        Assert.NotNull(world.CreatureById(rivals.Id));
    }

    [Fact]
    public void TheFallenKeepersCreaturesLeaveThroughARivalsPortal_TheNearestEntranceOfAnyone()
    {
        // creature-leaving.md §1: state 194 walks every player's rooms and takes the nearest
        // Portal or Hero Portal by straight line, whoever owns it.
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon(portalOwner: Rival);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        sim.Run(206);

        Assert.Equal(Rival, world.Tile(new TilePos(12, 3)).OwnerPlayerId);
        Assert.Null(world.CreatureById(goblin.Id));
        Assert.Contains(sink.Events, e => e.Kind == "creature_left" && e.Detail.Contains("creature=" + goblin.Id));
    }

    [Fact]
    public void TheWalkOutIsOneNinetyFourThenSixTowardsOneNinetyFiveThenOneNinetySix()
    {
        // creature-leaving.md §1: 194 routes in state 6, resuming 195; 196 sacks and removes.
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon();
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        sim.Run(6);
        Assert.Equal(6, goblin.Dk2StateId);
        Assert.Equal(LeavingRules.AtTheEntranceState, goblin.UtilityNewState);
        Assert.Equal(LeavingRules.ChoosingState, goblin.StateBeforeUtilityState);

        sim.Run(200);
        Assert.Null(world.CreatureById(goblin.Id));
        Assert.Equal(LeavingRules.SackedState, goblin.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void ACreatureFightingWhenItsKeeperFallsWalksOutFromOneNinetyFour()
    {
        // The fight is let go first, then 194 set, so the walk saves 194 as its caller.
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon();
        StatePlacement.Place(goblin, 199);
        StatePlacement.As(goblin, CreatureActivity.Fighting);
        GameSimulation sim = Simulation(db, world);

        sim.Run(6);

        Assert.Equal(CreatureActivity.Leaving, goblin.Activity);
        Assert.Equal((6, LeavingRules.ChoosingState, LeavingRules.AtTheEntranceState),
            (goblin.Dk2StateId, goblin.StateBeforeUtilityState, goblin.UtilityNewState));
    }

    /// <summary>0x004DAD09-0x004DAD2F: the fallen keeper's creature bound to him, on a device or in a pit, has its health
    /// zeroed and is freed by the next turn's removal walk; one bound to another keeper is spared.</summary>
    [Theory]
    [InlineData(TortureRules.TorturedState, Keeper, true)]
    [InlineData(CombatPitRules.WaitingState, Keeper, true)]
    [InlineData(PrisonRules.InTheCellState, Rival, false)]
    [InlineData(TortureRules.TorturedState, Rival, false)]
    public void TheSweepEndsACreatureBoundToTheFallenKeeper_AndSparesOneBoundToAnother(int state, byte holder, bool ends)
    {
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon();
        StatePlacement.Place(goblin, state);
        goblin.PrisonOwnerPlayerId = holder;
        int health = goblin.Health;
        var sim = new GameSimulation(db, world, 1, [new CreatureRemovalSystem(), new CreatureHealthSystem(), new DungeonHeartSystem()]);

        int turns = 0;
        while (turns < 12 && goblin.Health == health)
        {
            sim.Tick();
            turns++;
        }

        Assert.Equal(ends ? 6 : 12, turns);   // the death turn and five more
        Assert.Equal((state, ends ? 0 : health), (goblin.Dk2StateId, goblin.Health));
        Assert.False(CreatureDeathRules.IsDying(goblin));
        sim.Tick();
        Assert.Equal(ends, world.CreatureById(goblin.Id) is null || CreatureDeathRules.IsCorpse(goblin));
    }

    /// <summary>The removal walk takes, from the turn after the first sweep, a fallen keeper's creature with no health and no
    /// collapse due; not one another keeper holds, nor a standing keeper's.</summary>
    [Theory]
    [InlineData(6, false, false, false, true)]
    [InlineData(5, false, false, false, false)]
    [InlineData(6, true, false, false, false)]
    [InlineData(6, false, true, false, false)]
    [InlineData(6, false, false, true, false)]
    public void TheRemovalWalkFreesOnlyWhatTheSweepZeroed(int turn, bool collapseDue, bool heldByAnother, bool standingKeepers, bool freed)
    {
        (_, WorldState world, _, _, CreatureState goblin, CreatureState rivals) = FallenDungeon();
        CreatureState creature = standingKeepers ? rivals : goblin;
        var sim = new GameSimulation(Dk2TerrainFixture.Database(), world, 1, [new CreatureRemovalSystem()]);
        sim.Run(turn);
        (creature.Health, creature.CollapseDue) = (0, collapseDue);
        creature.PrisonOwnerPlayerId = heldByAnother ? Rival : PrisonRules.NoPrison;

        sim.Tick();

        Assert.Equal(freed, world.CreatureById(creature.Id) is null || CreatureDeathRules.IsCorpse(creature));
    }

    /// <summary>The fall hands the rooms to neutral first, which sends everyone on a device to 136 and everyone in a pit to
    /// 141 (<c>0x004F1FB0</c>, <c>0x004D8000</c>), and those bind them to the new owner before the sweep: it spares them.</summary>
    [Theory]
    [InlineData(RoomTypeId.TortureChamber, TortureRules.TorturedState)]
    [InlineData(RoomTypeId.CombatPit, CombatPitRules.WaitingState)]
    public void ACreatureOnItsOwnKeepersDeviceOrInHisPitIsReboundToNeutralAndOutlivesTheSweep(RoomTypeId type, int state)
    {
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon(fall: false);
        Paint(db, world, type, Keeper, 12, 8, 16, 12);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, 1, Dk2TerrainFixture.DefaultSystems());
        sim.ObserveWith(sink);
        sim.Tick();   // the chamber puts up its own furniture
        ObjectState? wheel = world.Objects.FirstOrDefault(o => o.AutoPlaced && o.ObjectTypeId == TortureRules.WheelObjectId);
        TilePos at = wheel is null ? new TilePos(14, 10) : new TilePos(wheel.TileIndex % world.Width, wheel.TileIndex / world.Width);
        (goblin.PosX, goblin.PosY) = (CreatureState.CentreOf(at.X), CreatureState.CentreOf(at.Y));
        goblin.StopMoving();
        if (type == RoomTypeId.TortureChamber)
        {
            Assert.NotNull(wheel);
            Assert.True(TortureRules.TryStrapAtCurrentDevice(new StateHookContext(world, db), goblin));
        }
        else
        {
            Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), goblin, CombatPitRules.ArrivingState));
            goblin.PitStateEnteredTick = -1;
        }

        sim.Run(4);
        Assert.Equal((Keeper, true), (goblin.PrisonOwnerPlayerId, goblin.HeldPlace.IsHeld));

        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        sim.Run(20);

        Assert.NotNull(world.CreatureById(goblin.Id));
        Assert.Equal(PlayerIds.Neutral, goblin.PrisonOwnerPlayerId);
        Assert.Equal(state, goblin.Dk2StateId == 6 ? goblin.UtilityNewState : goblin.Dk2StateId);
        Assert.True(goblin.Health > 0);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "bound_creature_ended");
    }

    [Fact]
    public void ACreatureInATortureStateWithNoKeeperBindingIsMarchedOut()
    {
        // The rule refuses 194 from the Torture category, but the sweep sets 1 before it
        // (0x004DAE0D-0x004DAE1D), so the creature leaves its device (Q1858).
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon();
        StatePlacement.Place(goblin, TortureRules.TorturedState);
        StatePlacement.As(goblin, CreatureActivity.BeingTortured);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        sim.Run(6);
        Assert.Equal(CreatureActivity.Leaving, goblin.Activity);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
        sim.Run(200);
        Assert.Null(world.CreatureById(goblin.Id));
    }

    /// <summary>What the sweep lets be (<c>0x004DAD6A-0x004DAE01</c>): one marked as leaving on any walk or wandering, and
    /// one still joining. A creature on another walk without the mark is sent to 194 (Q1860).</summary>
    [Theory]
    [InlineData(true, ImpStates.Wandering, true)]
    [InlineData(true, 6, true)]
    [InlineData(true, 7, true)]
    [InlineData(true, 5, false)]
    [InlineData(false, 6, false)]
    [InlineData(false, ImpStates.Wandering, false)]
    [InlineData(false, PortalRules.JoiningState, true)]
    [InlineData(true, PortalRules.JoiningState, true)]
    [InlineData(true, PortalRules.JoiningState, false, 0)]   // a marked one only while its action runs (0x004DADA1)
    public void TheSweepLetsLeaversWalkAndWander(bool marked, int state, bool kept, int actionUntil = 1000)
    {
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon();
        var sim = new GameSimulation(db, world, 1, [new DungeonHeartSystem()]);
        sim.Run(5);
        StatePlacement.Place(goblin, state);
        goblin.UtilityNewState = CreatureStateMachine.Idle;
        goblin.LeavingDungeon = marked;
        goblin.ActionUntilTick = actionUntil;

        sim.Tick();

        Assert.Equal(kept ? state : LeavingRules.ChoosingState, goblin.Dk2StateId);
        // Only a marked one that was stopped has its action ended (0x004DADC6).
        Assert.Equal(marked && !kept ? 0 : actionUntil, goblin.ActionUntilTick);
    }

    /// <summary>With no entrance left a fallen keeper's creature wanders, and goes on wandering.</summary>
    [Fact]
    public void WithNoEntranceTheFallenKeepersCreaturesWander()
    {
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, _) = FallenDungeon();
        for (int i = 0; i < 9; i++)
        {
            Claim(world, Dk2TerrainFixture.ClaimedPath, PlayerIds.Neutral, 12 + (i % 3), 3 + (i / 3));
        }

        var sim = new GameSimulation(db, world, 1,
            [new DungeonHeartSystem(), new CreatureUpdateSystem(new TravelArrivalSystem(), new CreatureAngerSystem(), new CreatureJobSystem(), new CreatureMovementSystem())]);
        sim.Run(6);
        var tiles = new HashSet<TilePos>();
        bool wandered = false;
        for (int t = 0; t < 200; t++)
        {
            sim.Tick();
            wandered |= goblin.Dk2StateId == ImpStates.Wandering;
            tiles.Add(goblin.Tile);
        }

        Assert.NotNull(world.CreatureById(goblin.Id));
        Assert.True(wandered);
        Assert.True(tiles.Count > 5, $"{tiles.Count} tiles");   // its keeper owns no ground now: only the mark lets it wander
    }

    [Fact]
    public void DeathTurn_CleansEveryRetainedRoomAfterTransfers_AndLeavesTransferredObjects()
    {
        // Synthetic membership tests the cleanup adapter. Native mixed Heart lists would
        // stall in the earlier gold prepass (DK2-075); valid native reachability is unknown.
        (GameDatabase db, WorldState world, _, _, _, _) = FallenDungeon();
        Paint(db, world, RoomTypeId.DungeonHeart, Keeper, 3, 10, 7, 14);
        IReadOnlyList<RoomInstance> rooms = RoomLists.Of(world, db, Keeper);
        RoomInstance[] retained = [.. rooms.Where(room => DefeatRules.IsKept(room.Definition))];
        Assert.Equal(2, retained.Length);
        RoomInstance transferred = rooms.First(room => !DefeatRules.IsKept(room.Definition));
        var linked = new List<ObjectState>();
        foreach (RoomInstance room in retained)
        {
            ObjectState thing = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, room.TileIndices[0]);
            RoomStoredObjects.Link(thing, room);
            linked.Add(thing);
            ObjectState book = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, Keeper, room.TileIndices[0]);
            RoomStoredObjects.Link(book, room);
            linked.Add(book);
        }
        ObjectState untouched = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, transferred.TileIndices[0]);
        RoomStoredObjects.Link(untouched, transferred);
        Simulation(db, world).Run(1);
        Assert.All(linked, thing =>
        {
            Assert.Equal(-1, thing.StoredRoomAnchorTileIndex);
            Assert.Equal(-1, thing.HatcheryRoomAnchorTileIndex);
            if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
            {
                Assert.True(thing.ChickenCanEscape);
            }
        });
        Assert.Equal(transferred.TileIndices[0], untouched.StoredRoomAnchorTileIndex);
    }

    [Fact]
    public void UnlinkStoredObjects_ReleasesSeveralKindsAndCapacity_WithoutDeletingThem()
    {
        (GameDatabase db, WorldState world, _, _, _, _) = FallenDungeon();
        IReadOnlyList<RoomInstance> rooms = RoomLists.Of(world, db, Keeper);
        RoomInstance room = rooms[0];
        RoomInstance otherRoom = rooms[1];
        var objects = new List<ObjectState>();
        foreach (byte kind in (byte[])[HatcheryRules.ChickenObjectId, ResearchTreeRules.BookObjectTypeId])
        {
            ObjectState thing = world.SpawnObject(db, kind, Keeper, room.TileIndices[0]);
            RoomStoredObjects.Link(thing, room);
            objects.Add(thing);
        }
        ObjectState other = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, otherRoom.TileIndices[0]);
        RoomStoredObjects.Link(other, otherRoom);
        Assert.True(RoomStoredObjects.UsedCapacity(world, db, room) > 0);
        RoomStoredObjects.UnlinkAll(world, room);
        Assert.All(objects, thing => Assert.Equal(-1, thing.StoredRoomAnchorTileIndex));
        Assert.Equal(0, RoomStoredObjects.UsedCapacity(world, db, room));
        Assert.True(objects[0].ChickenCanEscape);
        Assert.All(objects, thing => Assert.Same(thing, world.ObjectById(thing.Id)));
        Assert.Equal(otherRoom.TileIndices[0], other.StoredRoomAnchorTileIndex);
    }

    [Fact]
    public void StoredMembershipChangesHashAndSurvivesSnapshotAndWorldCopy()
    {
        (GameDatabase db, WorldState world, _, _, _, _) = FallenDungeon();
        GameSimulation sim = Simulation(db, world);
        RoomInstance room = RoomLists.Of(world, db, Keeper)[0];
        ObjectState book = world.SpawnObject(db, ResearchTreeRules.BookObjectTypeId, Keeper, room.TileIndices[0]);
        ulong before = sim.StateHash();
        RoomStoredObjects.Link(book, room);
        Assert.NotEqual(before, sim.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db);
        Assert.Equal(room.TileIndices[0], restored.World.ObjectById(book.Id)!.StoredRoomAnchorTileIndex);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        var copy = WorldState.CopyOf(world);
        Assert.Equal(room.TileIndices[0], copy.ObjectById(book.Id)!.StoredRoomAnchorTileIndex);
    }

    /// <summary>Q1857: from the fifth turn the health of every creature of the fallen keeper that lies unconscious is
    /// zeroed (<c>0x004DACFE</c>), in a rival's prison or in an Imp's arms too, and its next update removes it. A body that
    /// is dead already rots on.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void FromTheFifthTurn_TheUnconsciousDie(bool imprisoned, bool carried)
    {
        (GameDatabase db, WorldState world, _, _, CreatureState goblin, CreatureState rivals) = FallenDungeon();
        CreatureState corpse = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(10, 7));
        corpse.Health = 0;
        CreatureDeathRules.BecomeCorpse(world, db, corpse);
        // The creatures before the players, as in DK2's turn.
        var sim = new GameSimulation(db, world, 1, [new CreatureHealthSystem(), new DungeonHeartSystem()]);
        foreach (CreatureState down in new[] { goblin, rivals })
        {
            down.Health = 0;
            Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), down));
        }

        if (imprisoned)
        {
            goblin.PrisonOwnerPlayerId = Rival;
        }

        CreatureState carrier = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Rival, new TilePos(10, 6));
        if (carried)
        {
            CarryRules.PickUp(carrier, goblin);
        }

        sim.Run(6);
        Assert.Equal(0, CreatureDeathRules.DyingCountdown(db, goblin));
        Assert.True(CreatureDeathRules.DyingCountdown(db, rivals) > 0);
        Assert.True(CreatureDeathRules.IsDying(goblin));
        sim.Tick();
        Assert.True(world.CreatureById(goblin.Id) is null || CreatureDeathRules.IsCorpse(goblin));
        Assert.Equal((-1, -1), (carrier.CarriedCreatureId, goblin.CarriedByCreatureId));
        Assert.True(CreatureDeathRules.IsDying(rivals));
        Assert.True(CreatureDeathRules.IsCorpse(corpse));
        Assert.False(CreatureDeathRules.BodyWindowElapsed(db, corpse));
    }

    /// <summary>Q1856, through the fall itself: a mask asked for while the Heart stood is not kept for its ruin, and the
    /// ruin has the one obstacle where the live Heart has its five things.</summary>
    [Fact]
    public void TheFallLeavesOneObstacleOnTheHeart()
    {
        (GameDatabase db, WorldState world, _, _, _, _) = FallenDungeon();
        var steering = new DK2.Simulation.Navigation.WorldSteering(db, world);
        var centre = new DK2.Simulation.Steering.Fixed16Vector(CreatureState.CentreOf(5) << 4, CreatureState.CentreOf(5) << 4);
        var before = new List<DK2.Simulation.Steering.SteeringObstacle>();
        var after = new List<DK2.Simulation.Steering.SteeringObstacle>();
        steering.Refresh();
        steering.CollectObstacles(centre, 1 << 16, before);
        new GameSimulation(db, world, 1, [new DungeonHeartSystem()]).Run(60); // past the opening, which holds the ruin back
        Assert.True(world.Player(Keeper).HeartRuined);
        steering.Refresh();
        steering.CollectObstacles(centre, 1 << 16, after);

        Assert.True(before.Count > 1);
        Assert.Equal(centre, Assert.Single(after).Pos);
        Assert.False(steering.InsideHeartKeepOut(CreatureState.CentreOf(5), CreatureState.CentreOf(5)));
    }

    // ------------------------------------------------------------------ helpers

    private static (GameDatabase, WorldState, int, CreatureState, CreatureState, CreatureState) FallenDungeon(byte portalOwner = Keeper, bool fall = true)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                ref TileState tile = ref world.Tile(new TilePos(x, y));
                if (tile.TerrainId is Dk2TerrainFixture.Rock or Dk2TerrainFixture.Gold or Dk2TerrainFixture.Gems)
                {
                    tile.TerrainId = Dk2TerrainFixture.DirtPath;
                }
            }
        }

        Paint(db, world, RoomTypeId.DungeonHeart, Keeper, 3, 3, 7, 7);
        Paint(db, world, RoomTypeId.Lair, Keeper, 9, 3, 10, 4);
        Paint(db, world, RoomTypeId.Portal, portalOwner, 12, 3, 14, 5);
        Paint(db, world, RoomTypeId.Lair, Rival, 9, 8, 9, 8);
        Claim(world, Dk2TerrainFixture.ClaimedPath, Keeper, 8, 3);
        Claim(world, Dk2TerrainFixture.ReinforcedWall, Keeper, 8, 4);

        int deposited = GoldStore.Deposit(world, db, Keeper, 400);
        Assert.True(deposited > 0, "the heart stores gold");

        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(9, 6));
        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(10, 6));
        CreatureState rivals = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(9, 9));

        if (fall)
        {
            world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        }

        return (db, world, deposited, imp, goblin, rivals);
    }

    private static void Paint(GameDatabase db, WorldState world, RoomTypeId type, byte player, int x0, int y0, int x1, int y1)
    {
        RoomDef room = db.Room(type);
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                RoomRules.Place(db, ref world.Tile(new TilePos(x, y)), room, player);
            }
        }
    }

    private static void Claim(WorldState world, byte terrainId, byte player, int x, int y)
    {
        ref TileState tile = ref world.Tile(new TilePos(x, y));
        tile.TerrainId = terrainId;
        tile.OwnerPlayerId = player;
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world)
    {
        return new GameSimulation(db, world, 1, [new DungeonHeartSystem(), new CreatureAngerSystem(), new CreatureNeedsSystem(jobs: new CreatureJobSystem()), new CreatureMovementSystem(), new CreatureHealthSystem()]);
    }
}
