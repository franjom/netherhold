// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The slap's state moves 67, 77 and 120 and their reaction (slap-states.md, ADR-0401).</summary>
public class SlapStateTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Goblin = Dk2TerrainFixture.GoblinCreatureId;
    private const byte Imp = Dk2TerrainFixture.ImpCreatureId;

    /// <summary>A clip of 20 frames at 20 a second in art slot 4, which action 19 plays, for the
    /// Goblin and the Imp.</summary>
    private static GameDatabase Db()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[SlapRules.ReactionArtSlot] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId is Goblin or Imp ? c with { ArtSlots = slots } : c),
            basis.Variables, objects: basis.Objects.Values, shots: basis.Shots.Values);
    }

    private static WorldState Open(GameDatabase db)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y < 19; y++)
        {
            for (int x = 1; x < 19; x++)
        {
            ref TileState tile = ref world.Tile(x, y);
            tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
            tile.OwnerPlayerId = Keeper;
        }
        }

        return world;
    }

    private static void Room(GameDatabase db, WorldState world, RoomTypeId type, int x0, int y0)
    {
        for (int y = y0; y < y0 + 3; y++)
        {
            for (int x = x0; x < x0 + 3; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(type), Keeper);
            }
        }
    }

    private static GameSimulation Sim(GameDatabase db, WorldState world, ListEventSink sink)
    {
        var sim = new GameSimulation(db, world, seed: 7, [new HandSystem(), new CreatureStatusSystem(), new SlapReactionStep()]);
        sim.ObserveWith(sink);
        return sim;
    }

    /// <summary>Runs the reaction's turns after the slap's own, through its end: the slap's turn starts action 19 with its
    /// clip, and the poll that sees the clip's first wrap ends it, one turn before the computed hold is over.</summary>
    private static void SitOut(GameSimulation sim, CreatureState creature)
    {
        int hold = AnimationTimingRules.CountedHoldTicks(sim.Database.CreatureById(creature.CreatureTypeId), SlapRules.ReactionArtSlot, 0);
        for (int age = 1; age < hold; age++)
        {
            sim.Tick();
        }
    }

    [Fact]
    public void AnIdleCreatureSlappedGoesTo77_HoldsForAction19_ThenIdles()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, CreatureStateMachine.Idle);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, sink);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        long entered = goblin.StateEnteredTick;
        int hold = AnimationTimingRules.CountedHoldTicks(db.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0);
        Assert.True(hold > 1);
        Assert.Equal(sim.CurrentTick.Value - 1, entered);
        Assert.Equal(entered + hold, goblin.ActionUntilTick);   // action 19 begins on the slap's turn (0x0046F21D); the clip's poll ends it, not this marker
        for (int i = 0; i < hold - 2; i++)   // the clip runs, wrapping on the last
        {
            Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
            sim.Tick();
        }
        Assert.True((goblin.ActionAnimationFlags & ActionAnimationFlags.Wrapped) != 0);
        sim.Tick();   // the poll that sees the wrap ends it
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal(entered + hold - 1, sim.CurrentTick.Value - 1);
        Assert.Equal(1, world.Player(Keeper).SlapCount);
        Assert.Contains(sink.Events, e => e.Kind == "slap_reaction");
    }

    [Fact]
    public void ASecondSlapOnAWorkshopRecoilEntersItAfreshAndKeepsTheRunningClip()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        Room(db, world, RoomTypeId.Workshop, 3, 3);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(4, 4));
        goblin.CurrentJob = JobType.Manufacture;
        StatePlacement.Place(goblin, WorkshopStep.ChoosingState + 2);   // 65, at work
        goblin.HeldPlace = new RoomPlace((4 * world.Width) + 4, RoomCapacityRules.Units);
        goblin.ActionUntilTick = long.MaxValue;
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, sink);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        Assert.Equal(SlapRules.WorkshopState, goblin.Dk2StateId);
        long entered = goblin.StateEnteredTick;
        int hold = AnimationTimingRules.CountedHoldTicks(db.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0);
        Assert.Equal(entered + hold, goblin.ActionUntilTick);
        sim.Tick();   // the clip runs, not yet wrapped
        int phase = goblin.ActionAnimationPhase;
        Assert.True(phase > 0);

        // The second slap ends the running action (0x0048B9D4) and sets 67 again, whose entry is this turn's (0x00476F93);
        // the begin keeps the running clip (0x004967BA), so it neither cries nor lasts longer.
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        Assert.Equal((SlapRules.WorkshopState, entered + 2, entered + 2 + hold), (goblin.Dk2StateId, goblin.StateEnteredTick, goblin.ActionUntilTick));
        Assert.True(goblin.ActionAnimationPhase > phase);
        Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped);
        Assert.Equal(ActionAnimationFlags.Loop, goblin.ActionAnimationFlags);

        sim.Run(2);   // the wrap, then its poll ends it where the first slap's would have
        Assert.Equal(WorkshopStep.ChoosingState, goblin.Dk2StateId);
        Assert.Equal(0, goblin.ActionUntilTick);
        Assert.True(goblin.HeldPlace.IsHeld);
    }

    [Fact]
    public void AWorkerSlappedIdlesAfterTheReaction_TheTableRefusing10From77()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        CreatureState imp = world.SpawnCreature(db, Imp, Keeper, new TilePos(9, 9));
        StatePlacement.Place(imp, ImpStates.TaskSelection);
        GameSimulation sim = Sim(db, world, new ListEventSink());

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, imp.Id)));
        Assert.Equal(SlapRules.ReactionState, imp.Dk2StateId);
        SitOut(sim, imp);

        // 0x0046F1F0 asks 10 for a worker, which the transition table refuses from category 7, so
        // its 0 drops the worker to 1, and 1 sends it on to 10.
        Assert.Equal(CreatureStateMachine.Idle, imp.Dk2StateId);
    }

    [Fact]
    public void AManufacturerSlappedInItsKeepersWorkshopGoesTo67_EndingItsWork_ThenBackTo63()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        Room(db, world, RoomTypeId.Workshop, 3, 3);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(4, 4));
        goblin.CurrentJob = JobType.Manufacture;
        StatePlacement.Place(goblin, WorkshopStep.ChoosingState + 2);   // 65, at work
        goblin.HeldPlace = new RoomPlace((4 * world.Width) + 4, RoomCapacityRules.Units);
        goblin.ActionUntilTick = long.MaxValue;
        GameSimulation sim = Sim(db, world, new ListEventSink());

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        Assert.Equal(SlapRules.WorkshopState, goblin.Dk2StateId);
        int hold = AnimationTimingRules.CountedHoldTicks(db.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0);
        Assert.Equal(goblin.StateEnteredTick + hold, goblin.ActionUntilTick);   // its work ended (0x00496D20), action 19 begun
        SitOut(sim, goblin);

        Assert.Equal(WorkshopStep.ChoosingState, goblin.Dk2StateId);
        Assert.True(goblin.HeldPlace.IsHeld);
    }

    [Fact]
    public void ACaptiveSlappedInItsJailersPrisonGoesTo120_ThenBackTo115()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        Room(db, world, RoomTypeId.Prison, 3, 3);
        CreatureState captive = world.SpawnCreature(db, Goblin, PlayerIds.Good, new TilePos(4, 4));
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, (4 * world.Width) + 4));
        GameSimulation sim = Sim(db, world, new ListEventSink());

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, captive.Id)));
        Assert.Equal(SlapRules.PrisonState, captive.Dk2StateId);
        SitOut(sim, captive);

        Assert.Equal(PrisonRules.DecidingState, captive.Dk2StateId);
        Assert.True(PrisonRules.IsImprisoned(captive));
    }

    [Fact]
    public void ASlapWhoseMoveTheTableRefusesDoesNothingMore_NoDamageNoCount()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, 218);   // frozen: the table refuses 77 from it
        goblin.FrozenTicks = 1000;
        int health = goblin.Health;
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, sink);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));

        Assert.Equal(218, goblin.Dk2StateId);
        Assert.Equal(health, goblin.Health);
        Assert.Equal(0, world.Player(Keeper).SlapCount);
        Assert.Contains(sink.Events, e => e.Kind == "slap_ignored");
    }

    [Fact]
    public void ACreatureSlappedMidWalkStopsWhereItIs()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(3, 9));
        bool routed = false;
        var walk = new Probe(context =>
        {
            if (routed)
            {
                return;
            }

            routed = context.Navigation.TryRoute(goblin, new TilePos(15, 9), Navigation.MoveOptions.Loose);
        });
        var sim = new GameSimulation(db, world, seed: 7, [walk, new HandSystem(), new CreatureStatusSystem(), new SlapReactionStep(), new CreatureMovementSystem()]);
        sim.Tick();
        Assert.True(routed && goblin.HasRoute);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        (int x, int y) = (goblin.PosX, goblin.PosY);
        for (int i = 0; i < 5; i++)
        {
            sim.Tick();
        }

        Assert.False(goblin.HasRoute);
        Assert.Equal((x, y), (goblin.PosX, goblin.PosY));
    }

    /// <summary>The late chooser takes the finished recoil off on the end turn (0x0048BE50), so a later slap plays the
    /// whole recoil and cries again, on the very next turn or long after.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(40)]
    public void ASlapAfterTheRecoilPlaysItWholeAgain(int turnsBetween)
    {
        GameDatabase db = WithStandingArt(Db());
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, CreatureStateMachine.Idle);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 7, HandAndCreatures());
        sim.ObserveWith(sink);

        int first = RecoilTurns(sim, goblin);
        Assert.NotEqual(SlapRules.ReactionArtSlot, goblin.ActionArtSlot);
        sim.Run(turnsBetween);
        int second = RecoilTurns(sim, goblin);

        int hold = AnimationTimingRules.CountedHoldTicks(db.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0);
        Assert.Equal((hold - 1, hold - 1), (first, second));
        Assert.Equal(2, sink.Events.Count(e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped));
    }

    /// <summary>The dispatcher runs one handler a turn (0x004772AA): the state after the reaction has its first turn on
    /// the next one, so an Imp idles on the end turn and looks for work on the turn after.</summary>
    [Fact]
    public void TheStateAfterTheRecoilHasItsFirstTurnOnTheNextOne()
    {
        GameDatabase db = WithStandingArt(Db());
        WorldState world = Open(db);
        CreatureState imp = world.SpawnCreature(db, Imp, Keeper, new TilePos(9, 9));
        StatePlacement.Place(imp, ImpStates.TaskSelection);
        var sim = new GameSimulation(db, world, seed: 7, HandAndCreatures());

        RecoilTurns(sim, imp);
        Assert.Equal((CreatureStateMachine.Idle, sim.CurrentTick.Value - 1), (imp.Dk2StateId, imp.StateEnteredTick));

        sim.Tick();
        Assert.NotEqual(CreatureStateMachine.Idle, imp.Dk2StateId);
    }

    /// <summary>A slap at work ends the running action before its move (0x0048B9D4), so nothing of it is left for the action poll
    /// that runs before the reaction's first turn.</summary>
    [Fact]
    public void ASlapInTheWorkshopEndsTheWorkBeforeTheReactionsFirstTurn()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        Room(db, world, RoomTypeId.Workshop, 3, 3);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(4, 4));
        StatePlacement.Place(goblin, WorkshopStep.ChoosingState + 2);   // 65, at work
        goblin.HeldPlace = new RoomPlace((4 * world.Width) + 4, RoomCapacityRules.Units);
        goblin.ActionUntilTick = long.MaxValue;
        var sim = new GameSimulation(db, world, seed: 7, [new HandSystem()]);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));

        Assert.Equal((SlapRules.WorkshopState, 0L), (goblin.Dk2StateId, goblin.ActionUntilTick));
    }

    /// <summary>A creature felled earlier in the sweep has left the reaction in DK2: it neither cries nor recoils.</summary>
    [Fact]
    public void ACreatureFelledThisTurnDoesNotBeginTheRecoil()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, SlapRules.ReactionState);
        goblin.StateEnteredTick = 0;
        goblin.CollapseDue = true;
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 7, [new SlapReactionStep()]);
        sim.ObserveWith(sink);

        sim.Tick();

        Assert.NotEqual(SlapRules.ReactionArtSlot, goblin.ActionArtSlot);
        Assert.DoesNotContain(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped);
    }

    /// <summary>A Wait job's hold ends the dispatcher's turn before the handler, without the state's age (0x0047700E): the
    /// recoil begins on the first turn the hold lets through.</summary>
    [Fact]
    public void AHeldDispatcherPutsTheRecoilOff()
    {
        GameDatabase db = Db();
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, SlapRules.ReactionState);
        goblin.StateEnteredTick = 0;
        goblin.SuspendTicks = 1;
        var sim = new GameSimulation(db, world, seed: 7, [new CreatureUpdateSystem(new SlapReactionStep())]);

        sim.Tick();
        Assert.NotEqual(SlapRules.ReactionArtSlot, goblin.ActionArtSlot);

        sim.Tick();
        Assert.Equal(SlapRules.ReactionArtSlot, goblin.ActionArtSlot);
    }

    /// <summary>The fight scan passes over state 77 (0x0045EA27-0x0045EA37): an enemy on the next tile does not cut the recoil
    /// short, and is taken only after it.</summary>
    [Fact]
    public void AnEnemyBesideItDoesNotCutTheRecoilShort()
    {
        (GameSimulation sim, CreatureState goblin, CreatureState enemy) = BesideAFrozenEnemy();

        int turns = RecoilTurns(sim, goblin);

        int hold = AnimationTimingRules.CountedHoldTicks(sim.Database.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0);
        Assert.Equal((hold - 1, CreatureStateMachine.Idle, 0), (turns, goblin.Dk2StateId, goblin.FightTargetId));

        for (int i = 0; i < 10 && goblin.FightTargetId == 0; i++)
        {
            sim.Tick();
        }

        Assert.Equal(enemy.Id, goblin.FightTargetId);
    }

    /// <summary>The control: unslapped, the same creature in the same place takes the enemy within the turns a recoil lasts.</summary>
    [Fact]
    public void TheSameCreatureUnslappedTakesTheEnemyInThatTime()
    {
        (GameSimulation sim, CreatureState goblin, CreatureState enemy) = BesideAFrozenEnemy();

        sim.Run(AnimationTimingRules.CountedHoldTicks(sim.Database.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0));

        Assert.Equal(enemy.Id, goblin.FightTargetId);
    }

    /// <summary>The scan's exemption is for 77 alone (0x0045EA27): a creature slapped at its work, in 67, still takes the enemy
    /// beside it.</summary>
    [Fact]
    public void ACreatureSlappedAtWorkIsStillScannedForAFight()
    {
        (GameSimulation sim, CreatureState goblin, CreatureState enemy) = BesideAFrozenEnemy();
        Room(sim.Database, sim.World, RoomTypeId.Workshop, 8, 8);
        StatePlacement.Place(goblin, WorkshopStep.ChoosingState + 2);   // 65, at work
        goblin.HeldPlace = new RoomPlace((9 * sim.World.Width) + 9, RoomCapacityRules.Units);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        Assert.Equal((SlapRules.WorkshopState, 0), (goblin.Dk2StateId, goblin.FightTargetId));
        goblin.FightProcessCounter = 9;   // the throttle's period is over, so the next turn of the recoil scans
        sim.Tick();

        Assert.Equal(enemy.Id, goblin.FightTargetId);
    }

    private static (GameSimulation Sim, CreatureState Goblin, CreatureState Enemy) BesideAFrozenEnemy()
    {
        GameDatabase db = WithStandingArt(Db());
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        CreatureState enemy = world.SpawnCreature(db, Goblin, PlayerIds.Good, new TilePos(10, 9));
        StatePlacement.Place(goblin, CreatureStateMachine.Idle);
        StatePlacement.Place(enemy, 218);   // frozen: it stands there and does nothing
        enemy.FrozenTicks = 1000;
        return (new GameSimulation(db, world, seed: 7, HandAndCreatures()), goblin, enemy);
    }

    /// <summary>A freeze ends the recoil's action (0x0048CB97) and the late chooser replaces its clip (0x0048C647), whichever turn
    /// of the recoil it falls on: after the thaw a slap plays the whole recoil.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ASlapAfterAFreezeMidRecoilPlaysItWhole(int turnsIntoTheRecoil)
    {
        GameDatabase db = WithStandingArt(Db());
        WorldState world = Open(db);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, CreatureStateMachine.Idle);
        long freezeAt = turnsIntoTheRecoil;
        bool froze = false;
        var freeze = new Probe(context =>
        {
            if (context.Tick.Value == freezeAt)
            {
                froze = Combat.StatusEffectRules.Freeze(context, goblin, db.CreatureById(Goblin), 20);
            }
        });
        var sim = new GameSimulation(db, world, seed: 7, [freeze, .. HandAndCreatures()]);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        sim.Run(40);
        Assert.True(froze);
        Assert.Equal(0, goblin.FrozenTicks);

        int hold = AnimationTimingRules.CountedHoldTicks(db.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0);
        Assert.Equal(hold - 1, RecoilTurns(sim, goblin));
    }

    /// <summary>The hand and the whole creature update, in the declared order.</summary>
    private static ISimulationSystem[] HandAndCreatures()
    {
        return [.. Dk2TerrainFixture.DefaultSystems().Where(system => system is HandSystem or HandActionSystem or CreatureUpdateSystem)];
    }

    /// <summary>Slaps the creature and runs to the end of its reaction; the turns from the slap's to the end's.</summary>
    private static int RecoilTurns(GameSimulation sim, CreatureState creature)
    {
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, creature.Id)));
        Assert.Equal(SlapRules.ReactionState, creature.Dk2StateId);
        int turns = 0;
        while (creature.Dk2StateId == SlapRules.ReactionState && turns < 20)
        {
            sim.Tick();
            turns++;
        }

        return turns;
    }

    private static GameDatabase WithStandingArt(GameDatabase basis)
    {
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c =>
            {
                CreatureAnimationTiming[] slots = [.. c.ArtSlots];
                slots[1] = slots[39] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
                return c with { ArtSlots = slots };
            }),
            basis.Variables, objects: basis.Objects.Values, shots: basis.Shots.Values);
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _body;

        public Probe(Action<SimulationContext> body)
        {
            _body = body;
        }

        public string Name
        {
            get
            {
                return "Probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _body(context);
        }
    }
}
