// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class CollapseActionTests
{
    [Fact]
    public void EntryBeforeTheSweepPollsAndAdvancesTheCountedActionImmediately()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Tick();
        Assert.Equal(IdleActionId.Collapse, creature.IdleAction);
        Assert.Equal(2, creature.ActionCount);
        Assert.True(creature.ActionHandlerDone);
        Assert.Equal(7, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(0, creature.ActionUntilTick);
        Assert.Equal(216, creature.Dk2StateId);
    }

    [Fact]
    public void CompletionIsConsumedBeforeTheStateHandlerOnTheFollowingSweep()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Run(4);
        Assert.Equal(216, creature.Dk2StateId);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
        sim.Tick();
        Assert.Equal(216, creature.Dk2StateId);
        Assert.Equal(1, creature.ActionCount);
        sim.Tick();
        Assert.Equal(217, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(sim.CurrentTick.Value - 1 + 10, creature.PitTransportAfter.Value);
    }

    [Fact]
    public void MissingArtBeginsThenCompletesAtItsFirstPoll()
    {
        (GameSimulation sim, CreatureState creature) = Start(missingArt: true);
        sim.Tick();
        Assert.Equal(217, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(0, creature.ActionUntilTick);
    }

    [Fact]
    public void ReplacementCancelsTheOldOwnerAndKeepsAMatchingUnfinishedClip()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        creature.IdleAction = IdleActionId.First;
        creature.SwingInProgress = true;
        creature.ActionArtSlot = 7;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop;
        sim.Tick();
        Assert.False(creature.SwingInProgress);
        Assert.Equal(IdleActionId.Collapse, creature.IdleAction);
        Assert.Equal(800, creature.ActionAnimationPhase);
        Assert.Equal(700, creature.ActionAnimationPreviousPhase);
        Assert.Equal(2, creature.ActionCount);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
    }

    [Fact]
    public void SaveRestoresTheCountedActionAndItsClock()
    {
        (GameSimulation sim, _) = Start();
        sim.Run(2);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new CreatureStatusSystem()]);
        for (int i = 0; i < 8; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1024)]
    public void EntryAfterThePollWaitsUntilNextTurnToPollButOnlyTheRemainingSweepAdvances(bool withinSweep, int phase)
    {
        (GameSimulation original, CreatureState creature) = Start();
        ISimulationSystem begin = withinSweep ? new BeginStep(creature) : new BeginSystem(creature);
        var sim = new GameSimulation(original.Database, original.World, 42,
            withinSweep ? [new CreatureUpdateSystem(new CreatureExperienceSystem(), (BeginStep)begin)]
                : [new CreatureStatusSystem(), begin]);
        sim.Tick();
        Assert.Equal(IdleActionId.Collapse, creature.IdleAction);
        Assert.Equal(phase, creature.ActionAnimationPhase);
        Assert.False(creature.ActionHandlerDone);
        sim.Tick();
        Assert.True(creature.ActionHandlerDone);
        Assert.Equal(phase + 1024, creature.ActionAnimationPhase);
    }

    /// <summary>The same-turn lying art rests on 0x0048BE50's dying arm, a HYPOTHESIS record; its deferred queue and
    /// speed scalar are not modelled (ours installs at 4096).</summary>
    [Fact]
    public void ZeroRateCompletesBeforeState216AndChoosesLyingArtInTheSameTurn_ChooserHypothesis()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Tick();
        creature.ActionAnimationRate = 0;
        creature.ActionAnimationFlags |= ActionAnimationFlags.Complete;
        sim.Tick();
        Assert.Equal(217, creature.Dk2StateId);
        Assert.Equal(41, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.False(creature.ActionHandlerDone);
        Assert.Equal(0, creature.ActionCount);
    }

    [Fact]
    public void State216WaitsForAnyRunningActionEvenAfterItsCollapseClipIsGone()
    {
        (GameSimulation sim, CreatureState creature) = Start();
        sim.Tick();
        creature.IdleAction = IdleActionId.None;
        creature.SwingInProgress = true;
        creature.ActionAnimationRate = 0;
        sim.Tick();
        Assert.Equal(216, creature.Dk2StateId);
        Assert.Equal(7, creature.ActionArtSlot);
        creature.SwingInProgress = false;
        sim.Tick();
        Assert.Equal(217, creature.Dk2StateId);
    }

    [Fact]
    public void ARefusedPickupLeavesTheFallingCreaturesCountedActionRunning()
    {
        (GameSimulation original, CreatureState creature) = Start();
        var sim = new GameSimulation(original.Database, original.World, 42,
            [new HandSystem(), new BeginSystem(creature), new CreatureStatusSystem()]);
        sim.Tick();
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        Assert.False(creature.InHand);
        Assert.Equal(IdleActionId.Collapse, creature.IdleAction);
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(2048, creature.ActionAnimationPhase);
    }

    [Fact]
    public void RepeatedStandaloneSweepsAdvanceTheClockOnlyOncePerTurn()
    {
        (GameSimulation original, CreatureState creature) = Start();
        var sim = new GameSimulation(original.Database, original.World, 42,
            [new BeginSystem(creature), new RepeatSweepSystem()]);
        sim.Tick();
        Assert.Equal(1024, creature.ActionAnimationPhase);
        sim.Tick();
        Assert.Equal(2048, creature.ActionAnimationPhase);
    }

    private static (GameSimulation Sim, CreatureState Creature) Start(bool missingArt = false)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (!missingArt)
        {
            slots[7] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        slots[1] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = 60, ArtSlots = slots };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        return (new GameSimulation(database, world, 42, [new BeginSystem(creature), new CreatureStatusSystem()]), creature);
    }

    private sealed class BeginSystem : ISimulationSystem
    {
        private readonly CreatureState _creature;

        public BeginSystem(CreatureState creature)
        {
            _creature = creature;
        }

        public string Name { get { return nameof(BeginSystem); } }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value == 0)
            {
                _creature.Health = 0;
                _creature.CollapseDue = true;
                CollapseSystem.Now(context, _creature);
            }
        }
    }

    private sealed class BeginStep : ICreatureUpdateStep
    {
        private readonly BeginSystem _begin;

        public BeginStep(CreatureState creature)
        {
            _begin = new BeginSystem(creature);
        }

        public string Name { get { return nameof(BeginStep); } }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            _begin.Execute(context);
        }
    }

    private sealed class RepeatSweepSystem : ISimulationSystem
    {
        public string Name { get { return nameof(RepeatSweepSystem); } }

        public void Execute(SimulationContext context)
        {
            new CreatureStatusSystem().Execute(context);
            new CreatureStatusSystem().Execute(context);
        }
    }
}
