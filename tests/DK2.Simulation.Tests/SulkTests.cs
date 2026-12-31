// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

public sealed class SulkTests
{
    private static (GameDatabase Database, WorldState World, CreatureState Creature) Setup(bool bed = true, bool onlySulk = false)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        if (onlySulk)
        {
            CreatureDef definition = database.CreatureById(Dk2TerrainFixture.GoblinCreatureId) with
            {
                UnhappyJobs = [new CreatureJobPreference(JobType.Sulk, 0, 0, 100)],
                AngryJobs = [new CreatureJobPreference(JobType.Sulk, 0, 0, 100)],
            };
            database = new GameDatabase(database.Terrain.Values, database.Rooms.Values,
                database.Creatures.Values.Select(c => c.CreatureId == definition.CreatureId ? definition : c),
                database.Variables, objects: database.Objects.Values);
        }
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [(byte)0, (byte)3, PlayerIds.Good, PlayerIds.Neutral]);
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = 3;
            }
        }
        RoomRules.Place(database, ref world.Tile(5, 5), database.Room(RoomTypeId.Lair), 3);
        CreatureState creature = world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId, 3, new TilePos(5, 5));
        if (bed)
        {
            LairRules.PlaceBed(world, database, creature, (5 * world.Width) + 5);
        }
        return (database, world, creature);
    }

    [Fact]
    public void StandingJobDispatchStartsSulkInThePersonalBedRoom()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.GoodJob = JobType.Sulk;
        new GameSimulation(database, world, 1, [new Probe(context =>
            Assert.True(HeroJobRules.Dispatch(context, "test", creature)))]).Tick();
        Assert.Equal(85, creature.Dk2StateId);
        Assert.Equal(JobType.Sulk, creature.CurrentJob);
    }

    [Fact]
    public void StateHandlerStartsTheSulkActionOnItsFirstTurn()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        creature.Anger.Treatment = 1000;
        new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]).Tick();
        Assert.Equal(25, CreatureCurrentAction.IndexOf(creature, database.CreatureById(creature.CreatureTypeId), new GameTick(0)));
    }

    [Fact]
    public void CategoryHookHealsAndCoolsOnAbsoluteSecondBeforeTheHandler()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        creature.Anger.Treatment = 1000;
        creature.Anger.Treatment = 1000;
        creature.Health = 1;
        var simulation = new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]);
        simulation.Run(3);
        Assert.Equal((1000, 1), (creature.Anger.Treatment, creature.Health));
        simulation.Tick();   // DK2's turn 4, ours plus one (0x0047AC79)
        Assert.Equal(450, creature.Anger.Treatment);
        Assert.Equal(101, creature.Health);
        Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
    }

    [Fact]
    public void ZeroTreatmentEndsTheDispatcherBeforeAnyJobOrNeedsHandler()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        creature.Anger.Company = 20000;
        creature.SulkCountdownTicks = 99;
        new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]).Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(99, creature.SulkCountdownTicks);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    [Theory]
    [InlineData(20000)]
    [InlineData(30000)]
    public void RealMoodChooserStartsThePersonalBedJobAndDefersItsHandler(int anger)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(onlySulk: true);
        creature.Anger.Treatment = anger;
        var simulation = new GameSimulation(database, world, 1, [new Systems.CreatureAngerSystem(), new Systems.CreatureJobSystem()]);
        simulation.Tick();
        Assert.Equal(JobType.Sulk, creature.CurrentJob);
        Assert.Equal(85, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        simulation.Tick();
        Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
        Assert.InRange(creature.SulkCountdownTicks, 19, 31);
    }

    [Fact]
    public void ActionBeginRequestsTheTableSoundAndTheExplicitStateSound()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        creature.Anger.Treatment = 1000;
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        ThingSoundRequest[] sounds = [.. sink.Events.Where(e => e.ThingSound.HasValue).Select(e => e.ThingSound!.Value)];
        Assert.Equal(2, sounds.Length);
        Assert.All(sounds, sound =>
        {
            Assert.Equal(ThingSoundEvent.Sulking, sound.Event);
            Assert.Equal(SoundSourceId.Of(new CreatureId(creature.Id)), sound.Source);
        });
    }

    [Fact]
    public void ARoomWithoutAPersonalBedCannotStartTheJob()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(bed: false);
        creature.GoodJob = JobType.Sulk;
        new GameSimulation(database, world, 1, [new Probe(context =>
            Assert.False(HeroJobRules.Dispatch(context, "test", creature)))]).Tick();
        Assert.Equal(JobType.None, creature.CurrentJob);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void FirstTurnDrawsDurationBeforeFacingAndDecrementsAfterStartingAction(ulong seed)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        creature.Anger.Treatment = 1000;
        new GameSimulation(database, world, seed, [new Probe(context =>
        {
            var expected = SimRandom.Restore(context.Rng.SaveState());
            int durationTicks = (expected.NextInt(4) + 5) * SimulationTiming.OriginalTicksPerGameSecond;
            int targetHeading = durationTicks % SimulationTiming.TicksFromSeconds(2) == 0 ? expected.NextInt(512) : 0;
            Assert.True(SulkRules.Turn(context, creature));
            Assert.Equal(durationTicks - 1, creature.SulkCountdownTicks);
            Assert.Equal(expected.SaveState(), context.Rng.SaveState());
            Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
            Assert.Equal(0, creature.ActionArtSlot);
            int heading = 0;
            int remaining = DK2.Simulation.Steering.Bearing.TurnToward(ref heading, targetHeading,
                SimulationTiming.TurnRatePerTick(database.CreatureById(creature.CreatureTypeId)));
            Assert.Equal(heading, creature.Heading);
            Assert.Equal(remaining == 0 ? 0 : targetHeading, creature.SulkTargetHeading);
        })]).Tick();
    }

    [Fact]
    public void AConsecutiveSulkRetainsTheWrappedLoopUntilTheLateAdvance()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -10);
        creature.Anger.Treatment = 1000;
        creature.SulkCountdownTicks = 16;
        creature.IdleAction = IdleActionId.Sulk;
        creature.ActionUntilTick = -1;
        creature.ActionArtSlot = 9;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped;
        creature.ActionAnimationPhase = 1000;
        creature.ActionAnimationRate = 100;
        new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]).Tick();
        Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
        Assert.Equal(1100, creature.ActionAnimationPhase);
        Assert.Equal(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, creature.ActionAnimationFlags);
        Assert.Equal(0, creature.ActionCount);
        Assert.Equal(15, creature.SulkCountdownTicks);
    }

    /// <summary>The late chooser (0x0048BE50) keeps the same slot once Complete rather than restarting it.</summary>
    [Fact]
    public void AFinishedSulkClipIsNotRestartedByTheChooser()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -10);
        creature.Anger.Treatment = 1000;
        creature.SulkCountdownTicks = 16;
        creature.IdleAction = IdleActionId.Sulk;
        creature.ActionUntilTick = -1;
        creature.ActionArtSlot = 9;
        creature.ActionAnimationFlags = ActionAnimationFlags.Complete;
        creature.ActionAnimationPhase = 4096;
        creature.ActionAnimationRate = 0;
        new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]).Tick();
        Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
        Assert.Equal(9, creature.ActionArtSlot);
        Assert.Equal(ActionAnimationFlags.Complete, creature.ActionAnimationFlags);
        Assert.Equal(4096, creature.ActionAnimationPhase);
    }

    /// <summary>0x004784C0: a refused start falls through to the next job in record order rather than ending
    /// the angry selection, and the successful one is stamped.</summary>
    [Fact]
    public void ARefusedAngrySulkFallsThroughToTheNextAngryJob()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(bed: false);
        CreatureDef goblin = database.CreatureById(Dk2TerrainFixture.GoblinCreatureId) with
        {
            AngryJobs = [new CreatureJobPreference(JobType.Sulk, 0, 0, 100), new CreatureJobPreference(JobType.DestroyWalls, 0, 0, 0)],
        };
        database = new GameDatabase(database.Terrain.Values, database.Rooms.Values,
            database.Creatures.Values.Select(c => c.CreatureId == goblin.CreatureId ? goblin : c),
            database.Variables, objects: database.Objects.Values);
        // No lair anywhere: the lair attempt fails and the roll runs; with no bed the sulk refuses.
        world.Tile(5, 5).TerrainId = Dk2TerrainFixture.ClaimedPath;
        creature.Anger.Treatment = CreatureAngerRules.AngryAt(goblin) + 1;
        var events = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1, [new Systems.CreatureNeedsSystem(jobs: new Systems.CreatureJobSystem())]);
        simulation.ObserveWith(events);
        simulation.Run(SimulationTiming.OriginalTicksPerGameSecond + 1);

        SimEvent roll = Assert.Single(events.Events, e => e.Kind == "creature_angry");
        Assert.Contains("chose=DestroyWalls", roll.Detail);
        Assert.Equal(Math.Max(1, roll.Tick.Value), creature.LastAngryChoiceTick);
        Assert.NotEqual(JobType.Sulk, creature.CurrentJob);
    }

    [Fact]
    public void ANoArtSulkStillLivesUntilItsDurationExpires()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        database = new GameDatabase(database.Terrain.Values, database.Rooms.Values,
            database.Creatures.Values.Select(c => c.CreatureId == creature.CreatureTypeId
                ? c with { ArtSlots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount] } : c),
            database.Variables, objects: database.Objects.Values);
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        creature.Anger.Treatment = 1000;
        var simulation = new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]);
        simulation.Tick();
        Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
        Assert.Equal(0, creature.ActionAnimationRate);
        Assert.True((creature.ActionAnimationFlags & ActionAnimationFlags.Complete) != 0);
        simulation.Run(4);
        Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    [Fact]
    public void MissingBedAtZeroKeepsTheHandlerAndSkipsTheWanderDraw()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup(bed: false);
        creature.StateEnteredTick = -10;
        creature.SulkCountdownTicks = 0;
        creature.SulkTargetHeading = 1;
        new GameSimulation(database, world, 1, [new Probe(context =>
        {
            (ulong, ulong, ulong, ulong) before = context.Rng.SaveState();
            Assert.True(SulkRules.Turn(context, creature));
            Assert.Equal(before, context.Rng.SaveState());
            Assert.Equal(0, creature.SulkCountdownTicks);
        })]).Tick();
    }

    [Fact]
    public void TheCategoryHookDoesNotCoolTwiceAtTheOldPerSecondPhase()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        creature.Anger.Treatment = 20000;
        var simulation = new GameSimulation(database, world, 1, [new Systems.CreatureAngerSystem(), new Systems.CreatureJobSystem()]);
        simulation.Run(4);
        Assert.Equal(19450, creature.Anger.Treatment);
        simulation.Run(4);
        Assert.Equal(18900, creature.Anger.Treatment);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void CategoryHookSkipsHealingNonpositiveHealthButStillCools(int health)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.Health = health;
        creature.Anger.Treatment = 1000;
        new GameSimulation(database, world, 1, [new Probe(context =>
            Assert.True(SulkRules.UpdateCategory(context, creature)))]).Run(4);
        Assert.Equal(health, creature.Health);
        Assert.Equal(450, creature.Anger.Treatment);
    }

    [Fact]
    public void InitialRoomTravelDoesNotRunTheSulkCategoryHook()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.Anger.Treatment = 1000;
        CreatureStateMachine.BeginTravel(new StateHookContext(world, database), creature,
            6, 85);
        new GameSimulation(database, world, 1, [new Systems.CreatureNeedsSystem(jobs: new Systems.CreatureJobSystem())]).Run(4);
        Assert.Equal(1000, creature.Anger.Treatment);
    }

    [Fact]
    public void PersonalBedWanderKeepsTheSulkCategoryHook()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.Anger.Treatment = 1000;
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, 85, -1);
        CreatureStateMachine.BeginTravel(new StateHookContext(world, database), creature,
            6, 85);
        new GameSimulation(database, world, 1, [new Systems.CreatureNeedsSystem(jobs: new Systems.CreatureJobSystem())]).Run(4);
        Assert.Equal(450, creature.Anger.Treatment);
    }

    [Fact]
    public void BusyActionStillTurnsAndDecrementsTheTimer()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.StateEnteredTick = -10;
        creature.SulkCountdownTicks = 16;
        creature.SulkTargetHeading = 100;
        creature.IdleAction = IdleActionId.First;
        new GameSimulation(database, world, 1, [new Probe(context =>
        {
            Assert.True(SulkRules.Turn(context, creature));
            Assert.Equal(15, creature.SulkCountdownTicks);
            Assert.Equal(IdleActionId.First, creature.IdleAction);
            Assert.NotEqual(0, creature.Heading);
        })]).Tick();
    }

    [Theory]
    [InlineData(4)]
    [InlineData(4294967298L)]
    public void DurationClockHoldsThroughFourAndEndsAtFiveEvenWithoutArt(long deadline)
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.Possessed = true;
        creature.IdleAction = IdleActionId.Sulk;
        creature.ActionUntilTick = deadline;
        var simulation = new GameSimulation(database, world, 1, [new Systems.CreatureJobSystem()]);
        for (int tick = 0; tick <= 4; tick++)
        {
            simulation.Tick();
            if (deadline > uint.MaxValue && tick >= 3)
            {
                Assert.Equal(IdleActionId.None, creature.IdleAction);
            }
            else
            {
                Assert.Equal(IdleActionId.Sulk, creature.IdleAction);
            }
        }
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }
    [Fact]
    public void ZeroTimerEndsActionAndRoutesAroundThePersonalBed()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        creature.StateEnteredTick = -10;
        creature.SulkCountdownTicks = 0;
        creature.IdleAction = IdleActionId.Sulk;
        new GameSimulation(database, world, 1, [new Probe(context =>
        {
            var expected = SimRandom.Restore(context.Rng.SaveState());
            expected.NextInt(512);
            int angle = expected.NextInt(2048);
            ObjectState bed = LairRules.BedOf(world, database, creature)!;
            FpPosition3 position = ThingSoundRules.PointOf(context, bed);
            int x = position.X.Raw + (int)(((long)TrapRules.Cosine(angle) * 1638) >> 16);
            int y = position.Y.Raw + (int)(((long)TrapRules.Sine(angle) * 1638) >> 16);
            Assert.True(SulkRules.Turn(context, creature));
            Assert.Equal(expected.SaveState(), context.Rng.SaveState());
            Assert.Equal(IdleActionId.None, creature.IdleAction);
            Assert.Equal(85, creature.UtilityNewState);
            Assert.Equal(Navigation.MoveOptions.Spot, creature.RouteOptions);
            Assert.Equal(new TilePos(x / Fp32.One, y / Fp32.One), creature.Destination);
            Assert.Equal(x << 4, creature.Body.PathTargetPos.X);
            Assert.Equal(y << 4, creature.Body.PathTargetPos.Y);

        })]).Tick();
    }

    [Fact]
    public void SulkStateSurvivesCopySnapshotAndChangesTheHashIndependently()
    {
        (GameDatabase database, WorldState world, CreatureState creature) = Setup();
        var simulation = new GameSimulation(database, world, 1, []);
        ulong before = simulation.StateHash();
        creature.SulkCountdownTicks = 27;
        Assert.NotEqual(before, simulation.StateHash());
        before = simulation.StateHash();
        creature.SulkTargetHeading = 123;
        Assert.NotEqual(before, simulation.StateHash());
        CreatureState copy = WorldState.CopyOf(world).Creatures[0];
        Assert.Equal(27, copy.SulkCountdownTicks);
        Assert.Equal(123, copy.StateTargetX);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, []);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
        Assert.Equal(27, restored.World.Creatures[0].SulkCountdownTicks);
        Assert.Equal(123, restored.World.Creatures[0].SulkTargetHeading);
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _run;

        public Probe(Action<SimulationContext> run)
        {
            _run = run;
        }

        public string Name { get { return "sulk_test"; } }

        public void Execute(SimulationContext context)
        {
            _run(context);
        }
    }
}
