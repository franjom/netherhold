// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>Action 11, <c>0x00497DF0</c>: a room knocked down tile by tile through the tile's own
/// health, and the hero who does it on stepping in (state 267). room-health.md §4–5, ADR-0342.</summary>
public class RoomAttackTests
{
    private const byte Keeper = 3;
    private const byte Rival = 4;

    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static WorldState World()
    {
        return WorldState.FromMap(
        Db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
    }

    private static void Paint(WorldState world, RoomTypeId type, int x0, int y, int width, PlayerId owner)
    {
        for (int x = x0; x < x0 + width; x++)
        {
            RoomRules.Place(Db, ref world.Tile(x, y), Db.Room(type), owner);
        }
    }

    private static int Attack(WorldState world, TilePos at, PlayerId playerId)
    {
        var sim = new GameSimulation(Db, world, seed: 1, [new Systems.TileWorkSystem()]);
        for (int i = 1; i <= 100; i++)
        {
            world.QueueWork(new TileWorkOrder(world.TileIndex(at), TileWorkKind.AttackRoom, playerId));
            sim.Tick(InputFrame.Empty);
            if (Db.RoomByTerrain(world.Tile(at).TerrainId) is null)
            {
                return i;
            }
        }
        throw new InvalidOperationException("the tile never fell");
    }

    [Fact]
    public void AHeroKnocksARoomTileDownInThreeBlows_ThroughTheTilesOwnHealth()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 3, Keeper);
        RoomInstance before = RoomIndex.RoomAt(world, Db, (5 * world.Width) + 6)!;

        Assert.Equal(-3750, TileWorkRules.HeroAttackRoomPerApplication(Db));
        Assert.Equal(3, Attack(world, new TilePos(6, 5), PlayerIds.Good));

        // Claimed Path, still the keeper's, and the two ends are two rooms at full health.
        Assert.Equal(Dk2TerrainFixture.ClaimedPath, world.Tile(6, 5).TerrainId);
        Assert.Equal(Keeper, world.Tile(6, 5).OwnerPlayerId);
        Assert.Equal(RoomHealthRules.Cap(Db, before) / 3, RoomHealthRules.Health(world, Db, RoomIndex.RoomAt(world, Db, (5 * world.Width) + 5)!));
        Assert.Equal(1, RoomIndex.RoomAt(world, Db, (5 * world.Width) + 7)!.TileCount);
    }

    [Fact]
    public void AnyoneElseUsesTheirWorkRate()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 1, Keeper);

        // −1500 / 4 × 80% = −300 against 10000.
        Assert.Equal(34, Attack(world, new TilePos(5, 5), Rival));
    }

    /// <summary>Action 11's experience award is in its Good arm only (<c>0x00497DF0</c>, ADR-0386):
    /// a hero's blow pays it 20; a rival keeper's creature knocking down a room earns nothing.</summary>
    [Fact]
    public void OnlyAGoodAttackerEarnsExperienceFromARoomBlow()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 3, Keeper);
        CreatureState hero = world.SpawnCreature(Db, Dk2TerrainFixture.ImpCreatureId, PlayerIds.Good, new TilePos(5, 4));
        CreatureState rival = world.SpawnCreature(Db, Dk2TerrainFixture.ImpCreatureId, Rival, new TilePos(7, 4));
        world.QueueWork(new TileWorkOrder((5 * world.Width) + 5, TileWorkKind.AttackRoom, PlayerIds.Good, hero.Id));
        world.QueueWork(new TileWorkOrder((5 * world.Width) + 7, TileWorkKind.AttackRoom, Rival, rival.Id));

        new GameSimulation(Db, world, seed: 1, [new Systems.TileWorkSystem()]).Tick(InputFrame.Empty);

        Assert.Equal(20, hero.ExperiencePoints);
        Assert.Equal(0, rival.ExperiencePoints);
    }

    [Fact]
    public void OnlyABuildableRoomCanBeKnockedDown()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 1, Keeper);
        Paint(world, RoomTypeId.Portal, 7, 5, 1, Keeper);

        Assert.True(TileWorkRules.Applies(Db, world.Tile(5, 5), TileWorkKind.AttackRoom, PlayerIds.Good));
        Assert.False(TileWorkRules.Applies(Db, world.Tile(7, 5), TileWorkKind.AttackRoom, PlayerIds.Good));
        Assert.False(TileWorkRules.Applies(Db, world.Tile(9, 9), TileWorkKind.AttackRoom, PlayerIds.Good));
    }

    /// <summary>The survivors keep the old room's share of health (<c>0x004ED440</c>).</summary>
    [Fact]
    public void TheRoomsThatAreLeftKeepItsShareOfHealth()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 3, Keeper);
        RoomInstance room = RoomIndex.RoomAt(world, Db, (5 * world.Width) + 5)!;
        RoomHealthRules.Set(world, Db, room, RoomHealthRules.Cap(Db, room) / 2);

        Attack(world, new TilePos(6, 5), PlayerIds.Good);

        int perTile = RoomHealthRules.MaxPerTile(Db, room.Definition);
        Assert.Equal(perTile / 2, RoomHealthRules.Health(world, Db, RoomIndex.RoomAt(world, Db, (5 * world.Width) + 5)!));
        Assert.Equal(perTile / 2, RoomHealthRules.Health(world, Db, RoomIndex.RoomAt(world, Db, (5 * world.Width) + 7)!));
    }

    [Fact]
    public void ATreasuryTileKnockedDownDropsItsGoldOnTheFloor_AndPaysNoRefund()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 1, Keeper);
        GoldStore.Deposit(world, Db, Keeper, 1500);

        var sim = new GameSimulation(Db, world, seed: 1, [new Systems.TileWorkSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        for (int i = 0; i < 3; i++)
        {
            world.QueueWork(new TileWorkOrder((5 * world.Width) + 5, TileWorkKind.AttackRoom, PlayerIds.Good));
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(0, GoldStore.Total(world, Keeper));
        Assert.Contains(sink.Events, e => e.Kind == "gold_spilled" && e.Detail.Contains("amount=1500"));
        Assert.Equal(1500, world.Objects.Where(o => o.TileIndex == (5 * world.Width) + 5).Sum(o => o.GoldHeld));
    }

    [Fact]
    public void ABridgeKnockedDownLeavesTheWaterItSpanned()
    {
        WorldState world = World();
        ref TileState tile = ref world.Tile(5, 9);
        tile.TerrainId = Dk2TerrainFixture.Water;
        RoomRules.Place(Db, ref tile, Db.Room(RoomTypeId.WoodenBridge), Keeper);

        // A bridge tile holds 2000: one hero blow.
        Assert.Equal(1, Attack(world, new TilePos(5, 9), PlayerIds.Good));
        Assert.Equal(Dk2TerrainFixture.Water, world.Tile(5, 9).TerrainId);
    }

    [Fact]
    public void JobArrivalStartsIndependentActionAndEnters181()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 1, Keeper);
        CreatureState knight = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        CreatureStateMachine.TrySetState(new StateHookContext(world, Db), knight, 180);
        var sim = new GameSimulation(Db, world, 1, [new Systems.HeroSystem()]);
        sim.Tick();
        Assert.Equal(181, knight.Dk2StateId);
        Assert.Equal(11, (int)knight.ClaimAction.Kind);
        Assert.Equal(new TilePos(5, 5), knight.ClaimAction.Target);
    }

    [Fact]
    public void AnUnhappyConvertedHeroDispatchesDestroyEnemyRooms()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = 60, Name = "ConvertedHero", Unknown_0F4C = 120,
            UnhappyJobs = [new CreatureJobPreference(JobType.DestroyEnemyRooms, 0, 0, 100)],
        });
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        RoomRules.Place(db, ref world.Tile(5, 5), db.Room(RoomTypeId.Treasury), Keeper);
        CreatureState creature = world.SpawnCreature(db, 60, Keeper, new TilePos(5, 5));
        creature.Anger.Treatment = CreatureAngerRules.UnhappyAt(db.CreatureById(60));
        var sim = new GameSimulation(db, world, 42, [new Systems.CreatureJobSystem()]);
        for (int tick = 0; tick < 100 && creature.CurrentJob != JobType.DestroyEnemyRooms; tick++)
        {
            sim.Tick();
        }
        Assert.Equal(JobType.DestroyEnemyRooms, creature.CurrentJob);
        Assert.Equal(Keeper, creature.GoodJobPlayerId);
        Assert.Equal(179, creature.Dk2StateId);
    }

    [Fact]
    public void Action11KeepsItsTargetAcrossIdleFallbackAndSave()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 1, Keeper);
        CreatureState knight = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        CreatureStateMachine.TrySetState(new StateHookContext(world, Db), knight, 181);
        var sim = new GameSimulation(Db, world, 1, [new Systems.HeroSystem()]);
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, knight.Dk2StateId);
        Assert.Equal(ClaimActionKind.AttackRoom, knight.ClaimAction.Kind);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), Db, [new Systems.HeroSystem()]);
        for (int tick = 0; tick < 30; tick++)
        {
            sim.Tick(); restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    [Fact]
    public void RoomBlowsWaitForTheArtFiveClip()
    {
        var art = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        art[5] = new CreatureAnimationTiming
        {
            ResourceType = 6, Flags = CreatureAnimationFlags.Present,
            FrameCount = 11, FramesPerSecond = 20,
        };
        var db = new GameDatabase(Db.Terrain.Values, Db.Rooms.Values,
            Db.Creatures.Values.Select(c => c.CreatureId == Dk2TerrainFixture.KnightCreatureId ? c with { ArtSlots = art } : c),
            Db.Variables, objects: Db.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        RoomRules.Place(db, ref world.Tile(5, 5), db.Room(RoomTypeId.Treasury), Keeper);
        CreatureState knight = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        CreatureStateMachine.TrySetState(new StateHookContext(world, db), knight, 267);
        var sim = new GameSimulation(db, world, 1, [new Systems.HeroSystem()]);
        var hits = new List<int>();
        sim.Tick();
        int previousHealth = world.Tile(5, 5).Health;
        for (int tick = 1; tick <= 14; tick++)
        {
            sim.Tick();
            int health = world.Tile(5, 5).Health;
            if (health != previousHealth) { hits.Add(tick); }
            previousHealth = health;
        }
        Assert.Equal(new[] { 1, 5, 9 }, hits);
    }

    [Fact]
    public void EqualDistanceRoomsUseTheOwnersNewestFirstList()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 4, 5, 1, Keeper);
        Paint(world, RoomTypeId.Treasury, 6, 5, 1, Keeper);
        CreatureState creature = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, Keeper, new TilePos(5, 5));
        var probe = new Probe((context, current) =>
        {
            RoomInstance room = RoomAttackRules.NearestBuildableRoom(context, Keeper, current)!;
            Assert.Equal(new TilePos(6, 5), new TilePos(room.CentreFieldX, room.CentreFieldY));
        });
        new GameSimulation(Db, world, 1, [probe]).Tick();
    }

    [Fact]
    public void ALeaderRecruitsOnlyItsOwnPartyIncludingSavedFollowingState()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 1, Keeper);
        CreatureState leader = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        leader.Flags |= 2;
        leader.PartyId = 1;
        leader.GoodJobPlayerId = Keeper;
        CreatureState follower = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(4, 5));
        follower.Flags |= 4;
        follower.PartyId = 1;
        follower.UtilityNewState = HeroJobRules.FollowingState;
        CreatureState enemy = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, Rival, new TilePos(3, 5));
        enemy.Flags |= 4;
        enemy.PartyId = 1;
        enemy.UtilityNewState = HeroJobRules.FollowingState;
        CreatureStateMachine.TrySetState(new StateHookContext(world, Db), leader, 180);
        var probe = new Probe((context, current) =>
        {
            if (current != leader) { return; }
            Assert.True(RoomAttackRules.Arrive(context, "test", current));
        });
        new GameSimulation(Db, world, 1, [probe]).Tick();
        Assert.Equal(JobType.DestroyEnemyRooms, follower.GoodJob);
        Assert.Equal(Keeper, follower.GoodJobPlayerId);
        Assert.Equal(0, follower.GoodJobActionPointId);
        Assert.Equal(226, follower.Dk2StateId);
        Assert.Equal(JobType.None, enemy.GoodJob);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TargetSelectionKeepsExplicitTargetsAndUsesNativePlayerOrderForTies(bool explicitTarget)
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with { CreatureId = 60, Unknown_0F4C = 120 });
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        CreatureState keeper = world.SpawnCreature(db, 60, Keeper, new TilePos(4, 5));
        world.SpawnCreature(db, 60, Rival, new TilePos(6, 5));
        keeper.GoodJob = JobType.Wait;
        keeper.GoodJobActionPointId = 77;
        keeper.GoodJobPlayerId = explicitTarget ? Keeper : (byte)0;
        var probe = new Probe((context, current) =>
        {
            if (current != keeper) { return; }
            PlayerId expected = explicitTarget ? Keeper : world.ActivePlayerOrder.First(player => player == Keeper || player == Rival);
            Assert.Equal(expected, HeroJobRules.TargetPlayer(world, db, current));
            Assert.Equal(JobType.Wait, current.GoodJob);
            Assert.Equal(77, current.GoodJobActionPointId);
        });
        new GameSimulation(db, world, 1, [probe]).Tick();
    }

    [Fact]
    public void AGoodRoomAttackAwardsExperienceEvenWhenItsTargetHasGone()
    {
        WorldState world = World();
        CreatureState knight = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        CreatureStateMachine.TrySetState(new StateHookContext(world, Db), knight, 180);
        var sim = new GameSimulation(Db, world, 1, [new Systems.HeroSystem()]);
        sim.Tick();
        Assert.Equal(0, knight.ExperiencePoints);
        sim.Tick();
        Assert.True(knight.ExperiencePoints > 0);
        Assert.Equal(ClaimActionKind.AttackRoom, knight.ClaimAction.Kind);
        Assert.True((knight.ActionAnimationFlags & ActionAnimationFlags.Stop) != 0);
    }

    [Fact]
    public void ArrivalWaitsForAnotherCurrentAction()
    {
        WorldState world = World();
        CreatureState knight = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        CreatureStateMachine.TrySetState(new StateHookContext(world, Db), knight, 180);
        knight.ActionUntilTick = 100;
        var sim = new GameSimulation(Db, world, 1, [new Systems.HeroSystem()]);
        sim.Tick();
        Assert.Equal(180, knight.Dk2StateId);
        Assert.Equal(ClaimActionKind.None, knight.ClaimAction.Kind);
        Assert.Equal(100, knight.ActionUntilTick);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(194, false)]
    public void TunnelFeasibilityHonoursTheWorkersTransitionGate(int state, bool allowed)
    {
        WorldState world = World();
        CreatureState worker = world.SpawnCreature(Db, Dk2TerrainFixture.ImpCreatureId, PlayerIds.Good, new TilePos(5, 5));
        worker.Dk2StateId = state;
        var probe = new Probe((context, current) => Assert.Equal(allowed, TunnelRules.CouldTunnel(context, current)));
        new GameSimulation(Db, world, 1, [probe]).Tick();
    }

    [Fact]
    public void AGoodStrikeOnANonbuildableRoomAwardsExperienceWithoutDamage()
    {
        var db = new GameDatabase(Db.Terrain.Values,
            Db.Rooms.Values.Select(room => room.TypeId == RoomTypeId.Treasury ? room with { Flags = room.Flags & ~RoomFlags.Buildable } : room),
            Db.Creatures.Values, Db.Variables, objects: Db.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, Keeper]);
        RoomRules.Place(db, ref world.Tile(5, 5), db.Room(RoomTypeId.Treasury), Keeper);
        CreatureState knight = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        knight.Dk2StateId = 180;
        var sim = new GameSimulation(db, world, 1, [new Systems.HeroSystem()]);
        sim.Tick();
        int health = world.Tile(5, 5).Health;
        sim.Tick();
        Assert.Equal(health, world.Tile(5, 5).Health);
        Assert.True(knight.ExperiencePoints > 0);
        Assert.Equal(ClaimActionKind.AttackRoom, knight.ClaimAction.Kind);
        Assert.False((knight.ActionAnimationFlags & ActionAnimationFlags.Stop) != 0);
    }

    [Fact]
    public void State181DrawsOneRoomTileAndRequestsItEvenWhenUnwalkable()
    {
        var db = new GameDatabase(Db.Terrain.Values.Select(terrain => terrain.TerrainId == Dk2TerrainFixture.TreasuryTerrain
                ? terrain with { Flags = terrain.Flags | TerrainFlags.Solid } : terrain),
            Db.Rooms.Values, Db.Creatures.Values, Db.Variables, objects: Db.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, Keeper]);
        for (int x = 5; x <= 6; x++)
        {
            RoomRules.Place(db, ref world.Tile(x, 5), db.Room(RoomTypeId.Treasury), Keeper);
        }
        CreatureState knight = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(3, 5));
        knight.GoodJobPlayerId = Keeper;
        knight.Dk2StateId = 181;
        var probe = new Probe((context, current) =>
        {
            RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(5, 5)))!;
            IReadOnlyList<int> tiles = SlabChain.Order(world, room);
            (ulong S0, ulong S1, ulong S2, ulong S3) state = context.Rng.SaveState();
            var expected = SimRandom.Restore(state);
            int chosen = tiles[expected.NextInt(tiles.Count)];
            Assert.False(new WorldPathGrid(db, world, db.CreatureById(current.CreatureTypeId)).IsWalkable(chosen % world.Width, chosen / world.Width));
            Assert.False(RoomAttackRules.AttackRoom(context, "test", current));
            Assert.Equal(new DK2.Simulation.Steering.Fixed16Vector(CreatureState.CentreOf(chosen % world.Width) * 16,
                CreatureState.CentreOf(chosen / world.Width) * 16), current.Body.PathTargetPos);
            Assert.Equal(expected.SaveState(), context.Rng.SaveState());
        });
        new GameSimulation(db, world, 7, [probe]).Tick();
    }

    private sealed class Probe : Systems.ICreatureUpdateStep
    {
        private readonly Action<SimulationContext, CreatureState> _observe;

        public Probe(Action<SimulationContext, CreatureState> observe)
        {
            _observe = observe;
        }

        public string Name
        {
            get { return "RoomAttackProbe"; }
        }

        public void Execute(SimulationContext context)
        {
            Systems.CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            _observe(context, creature);
        }
    }

    // ---- the hero who does it ----------------------------------------------

    private static (GameSimulation Sim, CreatureState Knight, ListEventSink Sink) KnightSteppingInto(
        WorldState world, int x, int y, bool destroysRooms = true)
    {
        CreatureState knight = world.SpawnCreature(Db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(x, y));
        knight.DestroysRooms = destroysRooms;
        knight.LastPosX = CreatureState.CentreOf(x - 1);
        knight.LastPosY = CreatureState.CentreOf(y);

        // One creature update, as SimulationSystems composes it: this update's copy (0x00489FE6) runs before
        // the hero's handler, so the arm sees the step in only through the pair the copy replaced; then the
        // mover carries the walk to the centre.
        var sim = new GameSimulation(Db, world, seed: 1,
            [new Systems.TileWorkSystem(), new Systems.CreatureUpdateSystem(
                new Systems.PreviousPositionStep(), new Systems.HeroSystem(), new Systems.CreatureMovementSystem())]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, knight, sink);
    }

    [Fact]
    public void AHeroWithDestroysRoomsKnocksDownTheRoomTileItStepsOnto_ThenGoesBackToIdle_ThroughTheActionClock()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 3, Keeper);
        (GameSimulation sim, CreatureState knight, ListEventSink sink) = KnightSteppingInto(world, 5, 5);

        var states = new List<int>();
        for (int i = 0; i < 80; i++)
        {
            sim.Tick(InputFrame.Empty);
            states.Add(knight.Dk2StateId);
        }

        Assert.Contains(sink.Events, e => e.Kind == "room_attack_begun");
        Assert.Contains(RoomAttackRules.DestroyingRoomsState, states);
        Assert.Equal(Dk2TerrainFixture.ClaimedPath, world.Tile(5, 5).TerrainId);
        Assert.Equal(Dk2TerrainFixture.TreasuryTerrain, world.Tile(6, 5).TerrainId);
        Assert.NotEqual(RoomAttackRules.DestroyingRoomsState, knight.Dk2StateId);
    }

    [Theory]
    [InlineData(false, Keeper)]
    [InlineData(true, PlayerIds.Neutral)]
    [InlineData(true, PlayerIds.Good)]
    public void NoHeroAttacksANeutralOrAGoodRoom_NorOneWithoutDestroysRooms(bool destroysRooms, byte owner)
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 3, owner);
        (GameSimulation sim, _, ListEventSink sink) = KnightSteppingInto(world, 5, 5, destroysRooms);

        for (int i = 0; i < 80; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.DoesNotContain(sink.Events, e => e.Kind == "room_attack_begun");
        Assert.Equal(Dk2TerrainFixture.TreasuryTerrain, world.Tile(5, 5).TerrainId);
    }

    [Fact]
    public void APitFighterOrAHeroThatMayNotLookForAFightDoesNotStop()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Treasury, 5, 5, 3, Keeper);
        (GameSimulation sim, CreatureState knight, ListEventSink sink) = KnightSteppingInto(world, 5, 5);
        knight.CombatPitFighter = true;
        for (int i = 0; i < 4; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.DoesNotContain(sink.Events, e => e.Kind == "room_attack_begun");

        WorldState world2 = World();
        Paint(world2, RoomTypeId.Treasury, 5, 5, 3, Keeper);
        (GameSimulation sim2, CreatureState chicken, ListEventSink sink2) = KnightSteppingInto(world2, 5, 5);
        chicken.ChickenTicks = 100;   // a chicken may not look for a fight (0x0045A6D0)
        for (int i = 0; i < 4; i++)
        {
            sim2.Tick(InputFrame.Empty);
        }

        Assert.DoesNotContain(sink2.Events, e => e.Kind == "room_attack_begun");
    }

    [Fact]
    public void AHeroDoesNotStopForAPortal_WhichIsNotBuildable()
    {
        WorldState world = World();
        Paint(world, RoomTypeId.Portal, 5, 5, 3, Keeper);
        (GameSimulation sim, _, ListEventSink sink) = KnightSteppingInto(world, 5, 5);

        for (int i = 0; i < 80; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.DoesNotContain(sink.Events, e => e.Kind == "room_attack_begun");
    }
}
