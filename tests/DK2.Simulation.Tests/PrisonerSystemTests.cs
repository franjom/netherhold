// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>The captive's states a turn at a time (0x00473130 to 0x00473920, Q1758, Q1370) and the roll at the claim
/// (0x004E5C77, Q1447), on a 5 x 5 Prison whose floor is (4..6, 3..5) or a 3 x 3 one whose floor is (5, 4).</summary>
public sealed class PrisonerSystemTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte GoblinId = 7;
    private static readonly TilePos Middle = new TilePos(5, 4);

    private static GameDatabase Db
    {
        get
        {
            return Dk2TerrainFixture.Database();
        }
    }

    private static WorldState World(GameDatabase db, int first = 3, int size = 5)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        for (int y = first - 1; y < first - 1 + size; y++)
        {
            for (int x = first; x < first + size; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), Keeper);
            }
        }

        return world;
    }

    private static (GameSimulation Sim, ListEventSink Sink) Simulation(GameDatabase db, WorldState world, params ISimulationSystem[] first)
    {
        var sim = new GameSimulation(db, world, 42, [.. first, new CreatureMovementSystem(), new PrisonerSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }

    private static CreatureState Captive(GameDatabase db, WorldState world, TilePos at, int state)
    {
        CreatureState captive = world.SpawnCreature(db, GoblinId, Rival, at);
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, world.TileIndex(at)));
        StatePlacement.Place(captive, state);
        return captive;
    }

    private static CreatureState Hungry(GameDatabase db, WorldState world, TilePos at, int state)
    {
        return Captive(db, world, at, state).Hungry(EatingRules.HungerFill(db, db.CreatureById(GoblinId), 1));
    }

    private static ObjectState Bird(GameDatabase db, WorldState world, int x, int y)
    {
        ObjectState bird = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, ((y >> 12) * world.Width) + (x >> 12));
        bird.PosX = x;
        bird.PosY = y;
        return bird;
    }

    private static void Walked(CreatureState captive)
    {
        captive.StopMoving();
        captive.UtilityNewState = CreatureStateMachine.Idle;
    }

    [Fact]
    public void AnAdmissionOnTheRimGoesIdleAndIsNobodysCaptive()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world, new TilePos(3, 3), PrisonRules.AdmittedState);

        Simulation(db, world).Sim.Tick();

        Assert.Equal(CreatureStateMachine.Idle, captive.Dk2StateId);
        Assert.False(PrisonRules.HasKeeperBinding(captive));
    }

    [Theory]
    [InlineData(PrisonRules.DecidingState)]
    [InlineData(PrisonRules.InTheCellState)]
    public void ACaptivePushedOntoTheRimStaysACaptive(int state)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world, new TilePos(3, 3), state);

        Simulation(db, world).Sim.Run(40);

        Assert.True(PrisonRules.HasKeeperBinding(captive));
        Assert.Equal(new TilePos(3, 3), captive.Tile);   // from the rim the draw finds rim, which 115 does not walk to
        Assert.Contains(captive.Dk2StateId, new[] { PrisonRules.DecidingState, PrisonRules.InTheCellState });
    }

    [Fact]
    public void AnAdmissionOnTheFloorOfAnotherRoomIsNobodysCaptive()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        for (int y = 3; y <= 5; y++)
        {
            for (int x = 9; x <= 11; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Treasury), Keeper);
            }
        }

        CreatureState captive = Captive(db, world, new TilePos(10, 4), PrisonRules.AdmittedState);

        Simulation(db, world).Sim.Tick();

        Assert.Equal(CreatureStateMachine.Idle, captive.Dk2StateId);
        Assert.False(PrisonRules.HasKeeperBinding(captive));
    }

    [Fact]
    public void AnAdmissionTakesTheJailerWhoOwnsTheCellNow()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world, Middle, PrisonRules.AdmittedState);
        captive.PrisonOwnerPlayerId = Rival;

        Simulation(db, world).Sim.Tick();

        Assert.Equal(PrisonRules.DecidingState, captive.Dk2StateId);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
    }

    [Fact]
    public void OnlyOneFifteenAsksHunger_AndNotTwiceInAGameSecond()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Hungry(db, world, Middle, PrisonRules.InTheCellState);
        Bird(db, world, CreatureState.CentreOf(6), CreatureState.CentreOf(5));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        for (int turn = 0; turn < 2000 && captive.Dk2StateId == PrisonRules.InTheCellState; turn++)
        {
            Assert.DoesNotContain(sink.Events, e => e.Kind.StartsWith("prisoner_food", StringComparison.Ordinal));
            sim.Tick();
        }

        Assert.Equal(PrisonRules.DecidingState, captive.Dk2StateId);
        long asked = sim.CurrentTick.Value;
        sim.Tick();
        Assert.Equal((PrisonRules.SeekingFoodState, asked), (captive.Dk2StateId, captive.LastFoodAttemptTick));

        StatePlacement.Place(captive, PrisonRules.DecidingState);
        sim.Tick();
        Assert.Equal(PrisonRules.InTheCellState, captive.Dk2StateId);   // within the second it takes a step instead
        Assert.Equal(asked, captive.LastFoodAttemptTick);
    }

    [Fact]
    public void OneSeventeenScaresTheBirdAndClearsTheDrainsCount()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Hungry(db, world, Middle, PrisonRules.SeekingFoodState);
        captive.HookCountdown = 9;
        ObjectState bird = Bird(db, world, CreatureState.CentreOf(6), CreatureState.CentreOf(5));
        int health = captive.Health = 500;
        (GameSimulation sim, _) = Simulation(db, world);

        sim.Tick();

        Assert.True(bird.ChickenScared);
        Assert.Equal((byte)ChickenProcess.Reaction, bird.ProcessState);
        Assert.Equal((0, health), (captive.HookCountdown, captive.Health));
        Assert.Equal((6, PrisonRules.EatingState), (captive.Dk2StateId, captive.UtilityNewState));

        sim.Tick();   // the bite it still had eight turns to wait for (0x004736BE)
        Assert.Equal(health - PrisonRules.WitherIntervalSeconds * 3, captive.Health);
    }

    [Fact]
    public void TheNearestFoodIsByItsPoint_NotItsTile()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Hungry(db, world, Middle, PrisonRules.SeekingFoodState);
        Bird(db, world, (6 << 12) + 0xF00, CreatureState.CentreOf(4));
        ObjectState near = Bird(db, world, (4 << 12) + 0xF00, CreatureState.CentreOf(4));
        ObjectState far = Bird(db, world, (4 << 12) + 0x100, CreatureState.CentreOf(5));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick();

        Assert.Contains(sink.Events, e => e.Kind == "prisoner_food_chosen" && e.Detail.Contains($"object={near.Id} "));
        Assert.False(far.ChickenScared);
    }

    /// <summary>The search is strict, so of two tiles as near the first along the slab chain keeps it; on one tile the
    /// list is newest first.</summary>
    [Fact]
    public void OfEquallyNearFoodTheFirstTileInTheChainAndThereTheLatestArrivalIsChosen()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Hungry(db, world, Middle, PrisonRules.SeekingFoodState);
        RoomInstance prison = RoomIndex.RoomAt(world, db, world.TileIndex(Middle))!;
        int[] sides = [world.TileIndex(new TilePos(4, 4)), world.TileIndex(new TilePos(6, 4))];
        int first = -1;
        foreach (int tile in SlabChain.Order(world, prison))
        {
            if (sides.Contains(tile))
            {
                first = tile;
                break;
            }
        }

        foreach (int x in new[] { 4, 6, 4, 6 })
        {
            Bird(db, world, CreatureState.CentreOf(x), CreatureState.CentreOf(4));
        }

        ObjectState latest = world.Objects.Last(o => o.TileIndex == first);

        Assert.Same(latest, EatingRules.NearestFoodIn(world, db, prison, CreatureState.CentreOf(5), CreatureState.CentreOf(4)));
        Assert.Same(latest, EatingRules.NearestFoodIn(world, db, prison, latest.PosX, latest.PosY));
    }

    [Fact]
    public void OneEighteenEatsTheLatestArrivalOnItsTile()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Hungry(db, world, Middle, PrisonRules.EatingState);
        ObjectState older = Bird(db, world, CreatureState.CentreOf(5), CreatureState.CentreOf(4));
        ObjectState newer = Bird(db, world, CreatureState.CentreOf(5), CreatureState.CentreOf(4));

        Simulation(db, world).Sim.Tick();

        Assert.NotNull(world.ObjectById(older.Id));
        Assert.Null(world.ObjectById(newer.Id));
    }

    [Fact]
    public void OneSeventeenOffThePrisonOrWithNoFoodGoesBackToTheCell()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState outside = Captive(db, world, new TilePos(10, 4), PrisonRules.SeekingFoodState);
        CreatureState hungry = Hungry(db, world, Middle, PrisonRules.SeekingFoodState);
        Bird(db, world, CreatureState.CentreOf(10), CreatureState.CentreOf(5));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick();

        Assert.Equal((PrisonRules.InTheCellState, PrisonRules.InTheCellState), (outside.Dk2StateId, hungry.Dk2StateId));
        Assert.Equal(0, outside.Anger.Hunger);
        Assert.Equal(PrisonRules.AngerPerFailedFoodSearch(db.CreatureById(GoblinId)), hungry.Anger.Hunger);
        Assert.Single(sink.Events, e => e.Kind == "prisoner_no_food");
    }

    [Fact]
    public void OneEighteenEatsOnlyOnItsOwnTile_AndTheNextStateWaitsATurn()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Hungry(db, world, Middle, PrisonRules.EatingState);
        ObjectState beside = Bird(db, world, CreatureState.CentreOf(6), CreatureState.CentreOf(4));
        (GameSimulation sim, _) = Simulation(db, world);

        sim.Tick();
        Assert.Equal(PrisonRules.SeekingFoodState, captive.Dk2StateId);
        Assert.NotNull(world.ObjectById(beside.Id));

        Walked(captive);
        StatePlacement.Place(captive, PrisonRules.EatingState);
        ObjectState under = Bird(db, world, CreatureState.CentreOf(5), CreatureState.CentreOf(4));
        sim.Tick();
        Assert.Null(world.ObjectById(under.Id));
        Assert.NotNull(world.ObjectById(beside.Id));
        Assert.Equal((PrisonRules.AfterEatingState, 0), (captive.Dk2StateId, captive.HungerNeed));
    }

    [Fact]
    public void OneTwentySixGoesBackThroughOneFourteenOnAPrisonTile_AndIdleOffIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState inside = Captive(db, world, Middle, PrisonRules.ReturningState);
        CreatureState outside = Captive(db, world, new TilePos(10, 4), PrisonRules.ReturningState);
        inside.StateEnteredTick = outside.StateEnteredTick = -2;
        (GameSimulation sim, _) = Simulation(db, world);

        sim.Tick();

        Assert.Equal((PrisonRules.AdmittedState, CreatureStateMachine.Idle), (inside.Dk2StateId, outside.Dk2StateId));
    }

    /// <summary>Puts a creature into the cell through the simulation's own hooks, as the hand does.</summary>
    private sealed class PutIn : ISimulationSystem
    {
        private readonly CreatureState _captive;
        private readonly TilePos _at;
        private readonly int _turn;

        public PutIn(CreatureState captive, TilePos at, int turn = 0)
        {
            _captive = captive;
            _at = at;
            _turn = turn;
        }

        public string Name
        {
            get
            {
                return "PutIn";
            }
        }

        public int Before { get; private set; } = -1;

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value != _turn)
            {
                return;
            }

            Before = SimRandom.Restore(context.Rng.SaveState()).NextInt(100);
            Assert.True(PrisonRules.Imprison(context.Hooks, _captive, Keeper, context.World.TileIndex(_at), dropped: true));
        }
    }

    [Fact]
    public void OneTooManyBreaksTheJailOnARollBelowFifty_AtTheClaimAndNeverLater()
    {
        int broke = 0, held = 0;
        for (ulong seed = 1; seed <= 24; seed++)
        {
            GameDatabase db = Db;
            WorldState world = World(db, 4, 3);
            CreatureState[] before = [Captive(db, world, Middle, PrisonRules.InTheCellState), Captive(db, world, Middle, PrisonRules.InTheCellState)];
            CreatureState last = world.SpawnCreature(db, GoblinId, Rival, Middle);
            var put = new PutIn(last, Middle);
            var sim = new GameSimulation(db, world, seed, [put, new CreatureMovementSystem(), new PrisonSystem(), new PrisonerSystem()]);
            var sink = new ListEventSink();
            sim.ObserveWith(sink);

            sim.Tick();
            bool breaks = put.Before < 50;
            Assert.Equal(breaks ? 1 : 0, sink.Events.Count(e => e.Kind == "jail_break"));
            Assert.All(before, c => Assert.Equal(breaks, JailBreakRules.IsEscaping(c)));
            if (breaks)
            {
                broke++;
                Assert.NotEqual(0, JailBreakRules.DoorOf(world, RoomIndex.RoomAt(world, db, world.TileIndex(Middle))!) & JailBreakRules.Broken);
                continue;
            }

            held++;
            sim.Run(60);
            Assert.DoesNotContain(sink.Events, e => e.Kind == "jail_break");
        }

        Assert.True(broke > 3 && held > 3, $"{broke} broke, {held} held");
    }

    [Theory]
    [InlineData(49, true)]
    [InlineData(50, false)]
    public void FortyNineBreaksTheJailForOneTooMany_AndFiftyDoesNot(int roll, bool breaks)
    {
        GameDatabase db = Db;
        for (ulong seed = 1; seed < 3000; seed++)
        {
            WorldState world = World(db, 4, 3);
            Captive(db, world, Middle, PrisonRules.InTheCellState);
            Captive(db, world, Middle, PrisonRules.InTheCellState);
            var put = new PutIn(world.SpawnCreature(db, GoblinId, Rival, Middle), Middle);
            var sink = new ListEventSink();
            var sim = new GameSimulation(db, world, seed, [put]);
            sim.ObserveWith(sink);

            sim.Tick();
            if (put.Before == roll)
            {
                Assert.Equal(breaks, sink.Events.Any(e => e.Kind == "jail_break"));
                return;
            }
        }

        Assert.Fail($"no seed draws {roll}");
    }

    [Fact]
    public void TheStepIsSoughtInThePrisonItHoldsAPlaceIn_NotTheOneItStandsIn()
    {
        GameDatabase db = Db;
        WorldState world = World(db, 2, 5);
        for (int y = 2; y <= 6; y++)
        {
            for (int x = 8; x <= 12; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), Keeper);
            }
        }

        CreatureState captive = Captive(db, world, new TilePos(4, 4), PrisonRules.DecidingState);
        Assert.True(captive.HeldPlace.IsHeld);
        (captive.PosX, captive.PosY) = (CreatureState.CentreOf(10), CreatureState.CentreOf(4));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick();

        Assert.Equal(PrisonRules.InTheCellState, captive.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "prisoner_stepped");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheDrainTakesNothingFromACaptiveThatHoldsNoPlace(bool holds)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world, Middle, PrisonRules.InTheCellState);
        captive.Health = 500;
        captive.HookCountdown = 0;
        if (!holds)
        {
            captive.HeldPlace = RoomPlace.None;
        }

        Simulation(db, world).Sim.Tick();

        Assert.Equal(holds ? 500 - (PrisonRules.WitherIntervalSeconds * 3) : 500, captive.Health);
    }

    [Fact]
    public void TheOneThatTipsTheBalanceStays_AndAFullButNotOverfullCellRollsNothing()
    {
        GameDatabase db = Db;
        WorldState world = World(db, 4, 3);
        CreatureState first = Captive(db, world, Middle, PrisonRules.InTheCellState);
        CreatureState second = world.SpawnCreature(db, GoblinId, Rival, Middle);
        CreatureState third = world.SpawnCreature(db, GoblinId, Rival, Middle);
        CreatureState fourth = world.SpawnCreature(db, GoblinId, Rival, Middle);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, [new PutIn(second, Middle), new PutIn(third, Middle, 1), new PutIn(fourth, Middle, 1)]);
        sim.ObserveWith(sink);

        sim.Tick();
        Assert.DoesNotContain(sink.Events, e => e.Kind == "jail_break");
        sim.Tick();

        Assert.Contains(sink.Events, e => e.Kind == "jail_break" && e.Detail == "player=3 over=2 capacity=2");
        Assert.Equal(PrisonRules.AdmittedState, fourth.Dk2StateId);
        Assert.Equal(Keeper, fourth.PrisonOwnerPlayerId);
        Assert.All(new[] { first, second, third }, c => Assert.True(JailBreakRules.IsEscaping(c)));
    }

    [Fact]
    public void AReleasedCreatureWalksToAPointOnItsOwnTileLikeAnyOther()
    {
        GameDatabase db = Db;
        WorldState world = World(db, 4, 3);
        CreatureState[] before = [Captive(db, world, Middle, PrisonRules.InTheCellState), Captive(db, world, Middle, PrisonRules.InTheCellState),
            Captive(db, world, Middle, PrisonRules.InTheCellState)];
        CreatureState last = world.SpawnCreature(db, GoblinId, Rival, Middle);
        var sim = new GameSimulation(db, world, 42, [new PutIn(last, Middle)]);

        sim.Tick();

        Assert.All(before, c => Assert.Equal(1, c.Body.PathTotalCount));
        Assert.Equal(3, before.Select(c => c.Body.PathTargetPos).Distinct().Count());
    }
}
