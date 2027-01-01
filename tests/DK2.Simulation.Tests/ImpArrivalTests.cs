// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>What an Imp does where its walk ends. State 6 (<c>0x00470C80</c>) only asks whether the
/// route's progress is 1.0 and then sets the resumed state, whose handler runs on the next turn and
/// looks at the world as it is by then.</summary>
public sealed class ImpArrivalTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte GoblinId = 7;
    private static readonly TilePos Face = new TilePos(4, 2);
    private static readonly TilePos Stand = new TilePos(3, 2);

    private static (GameSimulation Sim, ListEventSink Events, CreatureState Imp) Start(int state, TileWorkKind work = default)
    {
        GameDatabase db = IdleActionClockTests.WithImpIdleArt(Dk2TerrainFixture.Database());
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]);
        foreach (TilePos own in new TilePos[] { Stand, new TilePos(2, 2), new TilePos(3, 3), new TilePos(3, 1) })
        {
            world.Tile(own).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(own).OwnerPlayerId = Keeper;
        }

        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, Stand);
        imp.TargetWork = work;
        imp.TargetTileIndex = work == default ? -1 : world.TileIndex(Face);
        StatePlacement.Place(imp, state);
        imp.StateEnteredTick = 0;
        var sim = new GameSimulation(db, world, 3, [new ImpTaskSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, events, imp);
    }

    private static void SpendTheSeam(WorldState world)
    {
        ref TileState tile = ref world.Tile(Face);
        tile.TerrainId = Dk2TerrainFixture.DirtPath;
        tile.OwnerPlayerId = PlayerIds.Neutral;
        tile.DigTaskOutlivesWallFor = tile.DigTaskOutlivesWallFor.With(Keeper);
    }

    private static void MendTheWall(GameSimulation sim)
    {
        ref TileState tile = ref sim.World.Tile(Face);
        tile.TerrainId = Dk2TerrainFixture.ReinforcedWall;
        tile.OwnerPlayerId = Keeper;
        tile.Health = sim.Database.TerrainById(Dk2TerrainFixture.ReinforcedWall).MaxHealth;
    }

    /// <summary>A reinforcer still walking, its route unfinished, to a wall tile.</summary>
    private static CreatureState Reinforcer(GameSimulation sim, PlayerId owner, int wall)
    {
        CreatureState imp = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.ImpCreatureId, owner, Stand);
        imp.TargetWork = TileWorkKind.Reinforce;
        imp.TargetTileIndex = wall;
        Away(imp);
        CreatureStateMachine.BeginTravel(new StateHookContext(sim.World, sim.Database), imp, 6, ImpStates.For(TileWorkKind.Reinforce).Entry);
        return imp;
    }

    /// <summary>A route two tiles long that no mover walks here.</summary>
    private static void Away(CreatureState imp)
    {
        var far = new Fixed16Vector(CreatureState.CentreOf(1) << 4, CreatureState.CentreOf(2) << 4);
        RouteWindow.Load(imp.Body, [far], far, 0);
    }

    private static void Room(GameSimulation sim, RoomTypeId type, int x0, int y0)
    {
        for (int y = y0; y < y0 + 3; y++)
        {
            for (int x = x0; x < x0 + 3; x++)
            {
                RoomRules.Place(sim.Database, ref sim.World.Tile(x, y), sim.Database.Room(type), Keeper);
            }
        }
        Dk2TerrainFixture.FurnishRooms(sim.Database, sim.World);
    }

    /// <summary>A last step that ends within a sixteenth of a tile of the point makes the progress 1.0, with
    /// the route not yet marked finished (<c>0x00470DE1</c>): the walk ends then, and the object is taken on
    /// the turn after.</summary>
    [Fact]
    public void AWalkEndsAtProgressOneAndTheObjectIsTakenTheTurnAfter()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(6);
        Dk2TerrainFixture.LibraryRoom(sim.World, sim.Database, new TilePos(2, 2), Keeper);
        ObjectState book = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.SpellBookObjectId, PlayerIds.Neutral, sim.World.TileIndex(Stand));
        imp.UtilityNewState = ImpStates.PickingUpObject;
        imp.TargetObjectId = book.Id;
        imp.Body.Pos = new Fixed16Vector(imp.PosX << 4, imp.PosY << 4);
        RouteWindow.Load(imp.Body, [imp.Body.Pos], imp.Body.Pos, 0);
        imp.Body.PathTotalDist = Fixed16.One;
        Assert.True(imp.HasRoute);

        sim.Tick();

        Assert.Equal(ImpStates.PickingUpObject, imp.Dk2StateId);
        Assert.False(imp.HasRoute);
        Assert.Equal(-1, imp.CarriedObjectId);

        sim.Tick();

        Assert.Equal(6, imp.Dk2StateId);
        Assert.Equal(book.Id, imp.CarriedObjectId);
    }

    /// <summary>A crate stays in the Imp's arms on the turn its walk ends; 32 and 35 set it down on the next
    /// (<c>0x00466DF0</c>, <c>0x004671B0</c>).</summary>
    [Theory]
    [InlineData(32)]
    [InlineData(35)]
    public void ACarriedCrateIsSetDownTheTurnAfterTheWalk(int resume)
    {
        (GameSimulation sim, _, CreatureState imp) = Start(6);
        ObjectState crate = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.AlarmCrateObjectId, PlayerIds.Neutral, sim.World.TileIndex(Stand));
        ObjectCarryRules.TakeHold(imp, crate);
        imp.TargetTileIndex = sim.World.TileIndex(Stand);
        imp.UtilityNewState = resume;

        sim.Tick();

        Assert.Equal(resume, imp.Dk2StateId);
        Assert.Equal(crate.Id, imp.CarriedObjectId);

        sim.Tick();

        Assert.Equal(-1, imp.CarriedObjectId);
        Assert.False(crate.BeingDragged);
    }

    /// <summary>State 30 offers the tile's objects to the destination helper newest first and goes past one
    /// it refuses (<c>0x00466C45</c>-<c>0x00466C93</c>).</summary>
    [Fact]
    public void StateThirtyTakesTheNextObjectWhenTheNewestHasNowhereToGo()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.PickingUpObject);
        Dk2TerrainFixture.LibraryRoom(sim.World, sim.Database, new TilePos(2, 2), Keeper);
        int here = sim.World.TileIndex(Stand);
        ObjectState book = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.SpellBookObjectId, PlayerIds.Neutral, here);
        ObjectState crate = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.AlarmCrateObjectId, PlayerIds.Neutral, here);
        imp.TargetObjectId = crate.Id;   // no Workshop

        sim.Tick();

        Assert.Equal(book.Id, imp.CarriedObjectId);
        Assert.False(crate.BeingDragged);
    }

    /// <summary>State 42 offers each creature of the tile to <c>0x0046E610</c> and takes the first it accepts
    /// (<c>0x00467D70</c>-<c>0x00467D92</c>): with no Prison the enemy on top is refused.</summary>
    [Fact]
    public void StateFortyTwoTakesTheNextCasualtyWhenTheNewestHasNowhereToGo()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.PickingUpCasualty);
        WorldState world = sim.World;
        var hooks = new StateHookContext(world, sim.Database);
        var lair = new TilePos(2, 2);
        RoomRules.Place(sim.Database, ref world.Tile(lair), sim.Database.Room(RoomTypeId.Lair), Keeper);
        CreatureState own = world.SpawnCreature(sim.Database, GoblinId, Keeper, lair);
        Assert.True(LairRules.TryPlaceBedInAnyLair(world, sim.Database, own));
        own.PosX = CreatureState.CentreOf(Stand.X);
        CreatureState enemy = world.SpawnCreature(sim.Database, GoblinId, Rival, Stand);
        foreach (CreatureState body in new CreatureState[] { own, enemy })
        {
            body.Health = 0;
            Assert.True(CreatureDeathRules.Collapse(hooks, body));
        }
        imp.TargetBodyId = enemy.Id;

        sim.Tick();

        Assert.Equal(own.Id, imp.CarriedCreatureId);
        Assert.Equal(6, imp.Dk2StateId);
        Assert.Equal(ImpStates.CarryingToLair, imp.UtilityNewState);
    }

    [Fact]
    public void StateThirtyTakesTheNewestOfTwoObjectsThatBothHaveAPlace()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.PickingUpObject);
        Dk2TerrainFixture.LibraryRoom(sim.World, sim.Database, new TilePos(2, 2), Keeper);
        int here = sim.World.TileIndex(Stand);
        ObjectState older = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.SpellBookObjectId, PlayerIds.Neutral, here);
        ObjectState newer = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.SpellBookObjectId, PlayerIds.Neutral, here);
        imp.TargetObjectId = older.Id;

        sim.Tick();

        Assert.Equal(newer.Id, imp.CarriedObjectId);
    }

    [Fact]
    public void StateFortyTwoTakesTheNewestOfTwoCasualtiesThatBothHaveAPlace()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.PickingUpCasualty);
        foreach (TilePos lair in new TilePos[] { new TilePos(2, 2), new TilePos(3, 3), new TilePos(3, 1) })
        {
            RoomRules.Place(sim.Database, ref sim.World.Tile(lair), sim.Database.Room(RoomTypeId.Lair), Keeper);
        }
        var bodies = new CreatureState[2];
        for (int i = 0; i < 2; i++)
        {
            bodies[i] = sim.World.SpawnCreature(sim.Database, GoblinId, Keeper, Stand);
            bodies[i].Health = 0;
            Assert.True(CreatureDeathRules.Collapse(new StateHookContext(sim.World, sim.Database), bodies[i]));
        }
        imp.TargetBodyId = bodies[0].Id;

        sim.Tick();

        Assert.Equal(bodies[1].Id, imp.CarriedCreatureId);
    }

    /// <summary>State 40 looks only at the things of the Imp's own tile (<c>0x00467934</c>).</summary>
    [Theory]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public void StateFortyTakesNoCorpseFromAnotherTile(int x, bool taken)
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.PickingUpCorpse);
        Room(sim, RoomTypeId.Graveyard, 4, 1);
        CreatureState body = sim.World.SpawnCreature(sim.Database, GoblinId, Keeper, new TilePos(x, 2));
        CreatureDeathRules.BecomeCorpse(sim.World, sim.Database, body);
        imp.TargetBodyId = body.Id;

        sim.Tick();

        Assert.Equal(taken ? body.Id : -1, imp.CarriedCreatureId);
        Assert.Equal(taken ? 6 : ImpStates.TaskSelection, imp.Dk2StateId);
    }

    /// <summary>A crate goes where its carrier goes, all the way to the blueprint.</summary>
    [Fact]
    public void ACrateOnItsWayToABlueprintFollowsItsCarrier()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(6);
        ObjectState crate = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.AlarmCrateObjectId, PlayerIds.Neutral, sim.World.TileIndex(Stand));
        ObjectCarryRules.TakeHold(imp, crate);
        imp.UtilityNewState = CrateRules.InstallTrapState;
        imp.TargetTileIndex = sim.World.TileIndex(new TilePos(2, 2));
        Away(imp);
        imp.PosX = CreatureState.CentreOf(2) + 0x123;

        sim.Tick();

        Assert.Equal(6, imp.Dk2StateId);
        Assert.Equal(sim.World.TileIndex(new TilePos(2, 2)), crate.TileIndex);
        Assert.Equal(imp.PosX, crate.PosX);
    }

    /// <summary>State 32 on a tile that is no Workshop asks the helper again, which resumes in 32
    /// (<c>0x0046E581</c>): the crate goes on to another Workshop.</summary>
    [Fact]
    public void ACrateWhoseWorkshopIsGoneIsCarriedOnToAnother()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.CarryingStateFor(ObjectFlags.TypeCrate));
        Room(sim, RoomTypeId.Workshop, 1, 1);
        SpendTheSeam(sim.World);   // open floor beside the Workshop
        imp.PosX = CreatureState.CentreOf(Face.X);
        ObjectState crate = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.AlarmCrateObjectId, PlayerIds.Neutral, sim.World.TileIndex(Face));
        ObjectCarryRules.TakeHold(imp, crate);
        imp.TargetTileIndex = sim.World.TileIndex(Face);

        sim.Tick();

        Assert.Equal(6, imp.Dk2StateId);
        Assert.Equal(ImpStates.CarryingStateFor(ObjectFlags.TypeCrate), imp.UtilityNewState);
        Assert.Equal(crate.Id, imp.CarriedObjectId);
        Assert.Equal(RoomTypeId.Workshop, RoomIndex.RoomAt(sim.World, sim.Database, imp.TargetTileIndex)!.Definition.TypeId);
    }

    /// <summary>A casualty that died on the way is no casualty (<c>0x0046E62D</c>): state 42 leaves it and
    /// sets 10.</summary>
    [Fact]
    public void StateFortyTwoDoesNotTakeACorpse()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.PickingUpCasualty);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 4; x <= 6; x++)
            {
                RoomRules.Place(sim.Database, ref sim.World.Tile(x, y), sim.Database.Room(RoomTypeId.Graveyard), Keeper);
            }
        }
        Dk2TerrainFixture.FurnishRooms(sim.Database, sim.World);
        CreatureState body = sim.World.SpawnCreature(sim.Database, GoblinId, Keeper, Stand);
        CreatureDeathRules.BecomeCorpse(sim.World, sim.Database, body);
        imp.TargetBodyId = body.Id;

        sim.Tick();

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Equal(-1, imp.CarriedCreatureId);
        Assert.Equal(-1, imp.TargetBodyId);
    }

    /// <summary>State 25 (<c>0x00465790</c>) asks only for the task, which outlives the seam: the miner turns
    /// and enters 26, which raises the claim on the floor.</summary>
    [Fact]
    public void AMinerArrivingAtASpentSeamGoesOnToTwentySixAndRaisesTheClaim()
    {
        (GameSimulation sim, ListEventSink events, CreatureState imp) = Start(ImpStates.For(TileWorkKind.MineGold).Entry, TileWorkKind.MineGold);
        SpendTheSeam(sim.World);

        sim.Tick();

        Assert.Equal(ImpStates.For(TileWorkKind.MineGold).Work, imp.Dk2StateId);
        Assert.DoesNotContain(events.Events, e => e.Kind == "job_abandoned");

        sim.Tick();

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Single(events.Events, e => e.Kind == "claim_raised");
    }

    /// <summary>State 26 tests the pile in the miner's cell (<c>0x004659F9</c>) before the seam
    /// (<c>0x00465A44</c>): over the limit it leaves for 10 with the task standing and no claim.</summary>
    [Fact]
    public void AMinerOnAnOverfullPileLeavesASpentSeamWithoutRaisingTheClaim()
    {
        (GameSimulation sim, ListEventSink events, CreatureState imp) = Start(ImpStates.For(TileWorkKind.MineGold).Work, TileWorkKind.MineGold);
        SpendTheSeam(sim.World);
        ObjectState pile = FloorGold.Drop(sim.World, sim.Database, sim.World.TileIndex(Stand), 1)!;
        pile.GoldHeld = FloorGold.MaxPile(sim.Database) + 50_000;

        sim.Tick();

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Contains(events.Events, e => e.Kind == "job_abandoned" && e.Detail.Contains("reason=pile_underfoot_full"));
        Assert.DoesNotContain(events.Events, e => e.Kind == "claim_raised");
        Assert.True(sim.World.Tile(Face).DigTaskOutlivesWallFor.Contains(Keeper));
    }

    /// <summary>The reinforcer that finds the wall finished deletes its task (<c>0x00466629</c>); another that
    /// was still walking to it arrives in 21, finds no task (<c>0x00466301</c>) and sets 10, never 22.</summary>
    [Fact]
    public void AReinforcerArrivingAtAWallAnotherFinishedGoesToTaskSelection()
    {
        (int entry, int work) = ImpStates.For(TileWorkKind.Reinforce);
        (GameSimulation sim, _, CreatureState finisher) = Start(work, TileWorkKind.Reinforce);
        CreatureState rival = Reinforcer(sim, Rival, finisher.TargetTileIndex);
        CreatureState elsewhere = Reinforcer(sim, Keeper, finisher.TargetTileIndex + 1);
        CreatureState walker = Reinforcer(sim, Keeper, finisher.TargetTileIndex);
        MendTheWall(sim);

        for (int i = 0; i < 20 && finisher.Dk2StateId == work; i++)
        {
            sim.Tick();
        }

        Assert.Equal(ImpStates.TaskSelection, finisher.Dk2StateId);
        Assert.Equal(6, walker.Dk2StateId);   // the walk does not look at the task
        Assert.True(walker.WallTaskGone);
        Assert.False(rival.WallTaskGone);     // each keeper has its own pool
        Assert.False(elsewhere.WallTaskGone);

        walker.StopMoving();
        sim.Tick();
        Assert.Equal(entry, walker.Dk2StateId);
        sim.Tick();
        Assert.Equal(ImpStates.TaskSelection, walker.Dk2StateId);
        Assert.False(walker.WallTaskGone);
    }

    /// <summary>Only the reinforcer that deletes the task fills the corners; one whose task is gone leaves 22
    /// at the test before (<c>0x004663D5</c>).</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void AReinforcerWhoseTaskIsGoneFillsNoCorner(bool gone, bool fills)
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.For(TileWorkKind.Reinforce).Work, TileWorkKind.Reinforce);
        MendTheWall(sim);
        // A finished wall diagonally beyond, rock beside it above and open floor to the right: the rock is a corner.
        sim.World.Tile(5, 1) = sim.World.Tile(Face);
        sim.World.Tile(5, 2).TerrainId = Dk2TerrainFixture.DirtPath;
        ref TileState corner = ref sim.World.Tile(4, 1);
        corner.TerrainId = Dk2TerrainFixture.Rock;
        corner.OwnerPlayerId = PlayerIds.Neutral;
        corner.Health = sim.Database.TerrainById(Dk2TerrainFixture.Rock).StartingHealth;
        imp.WallTaskGone = gone;

        for (int i = 0; i < 20 && imp.Dk2StateId != ImpStates.TaskSelection; i++)
        {
            sim.Tick();
        }

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Equal(fills, sim.World.Tile(4, 1).TerrainId != Dk2TerrainFixture.Rock);
    }

    /// <summary>A casualty healed or lifted during the walk does not turn the Imp back (<c>0x00470C80</c> does
    /// not look at it); 42 then finds nobody and sets 10 (<c>0x00467D94</c>).</summary>
    [Fact]
    public void AnImpWalksOnToACasualtyThatIsNoLongerThere()
    {
        (GameSimulation sim, ListEventSink events, CreatureState imp) = Start(6);
        CreatureState body = sim.World.SpawnCreature(sim.Database, GoblinId, Keeper, Stand);
        body.InHand = true;
        imp.TargetBodyId = body.Id;
        imp.UtilityNewState = ImpStates.PickingUpCasualty;
        var far = new Fixed16Vector(CreatureState.CentreOf(1) << 4, CreatureState.CentreOf(2) << 4);
        RouteWindow.Load(imp.Body, [far], far, 0);

        sim.Tick();
        Assert.Equal(6, imp.Dk2StateId);

        imp.StopMoving();
        sim.Tick();
        Assert.Equal(ImpStates.PickingUpCasualty, imp.Dk2StateId);
        sim.Tick();
        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Contains(events.Events, e => e.Kind == "body_abandoned");
    }

    /// <summary>States 34 and 36 take the newest fitting crate of its tile (<c>0x00467071</c>-<c>0x0046710E</c>).</summary>
    [Fact]
    public void AFetcherTakesTheNewestFittingCrateOfTheTile()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(CrateRules.FetchTrapCrateState);
        int here = sim.World.TileIndex(Stand);
        ObjectState older = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.AlarmCrateObjectId, PlayerIds.Neutral, here);
        ObjectState newer = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.AlarmCrateObjectId, PlayerIds.Neutral, here);
        imp.TargetObjectId = older.Id;
        imp.CrateFetchObjectTypeId = older.ObjectTypeId;
        imp.TargetTileIndex = sim.World.TileIndex(new TilePos(2, 2));

        sim.Tick();

        Assert.Equal(newer.Id, imp.CarriedObjectId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFetcherLeavesACrateThatIsHeldOverTheTile(bool byTheHand)
    {
        (GameSimulation sim, _, CreatureState imp) = Start(CrateRules.FetchTrapCrateState);
        int here = sim.World.TileIndex(Stand);
        ObjectState held = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.AlarmCrateObjectId, PlayerIds.Neutral, here);
        if (byTheHand)
        {
            held.InHand = true;
        }
        else
        {
            ObjectCarryRules.TakeHold(sim.World.SpawnCreature(sim.Database, GoblinId, Keeper, Stand), held);
        }
        imp.TargetObjectId = held.Id;
        imp.CrateFetchObjectTypeId = held.ObjectTypeId;
        imp.TargetTileIndex = sim.World.TileIndex(new TilePos(2, 2));

        sim.Tick();

        Assert.Equal(-1, imp.CarriedObjectId);
        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
    }

    /// <summary>State 23 (<c>0x00466660</c>) asks only for the wall's kind-16 entry, which outlives the repair
    /// (<c>0x0046680E</c>): the repairer turns to the mended wall, enters 24, and 24 sets 10.</summary>
    [Fact]
    public void ARepairerArrivingAtAMendedWallStillEntersTwentyFour()
    {
        (GameSimulation sim, ListEventSink events, CreatureState imp) = Start(ImpStates.For(TileWorkKind.RepairWall).Entry, TileWorkKind.RepairWall);
        var entry = new RepairTaskEntry();
        entry.Holders[3] = imp.Id;
        sim.World.RepairTaskEntries.Add((Keeper, Face), entry);
        MendTheWall(sim);

        sim.Tick();

        Assert.Equal(ImpStates.For(TileWorkKind.RepairWall).Work, imp.Dk2StateId);
        Assert.DoesNotContain(events.Events, e => e.Kind == "job_abandoned");

        sim.Tick();

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
    }

    [Fact]
    public void ARepairerWhoseWallHasNoEntryGoesToTaskSelection()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.For(TileWorkKind.RepairWall).Entry, TileWorkKind.RepairWall);
        MendTheWall(sim);

        sim.Tick();

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
    }

    [Fact]
    public void TheDeletedWallTaskSurvivesASave()
    {
        (GameSimulation sim, _, CreatureState imp) = Start(ImpStates.For(TileWorkKind.Reinforce).Entry, TileWorkKind.Reinforce);
        ulong before = sim.StateHash();
        imp.WallTaskGone = true;
        Assert.NotEqual(before, sim.StateHash());

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database);

        Assert.True(restored.World.CreatureById(imp.Id)!.WallTaskGone);
    }
}
