// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.Simulation.Steering;

namespace DK2.Simulation.Tests;

public sealed class KnockdownActionTests
{
    private const byte KnockdownAction = 64;
    private const byte KnockdownArt = 24;
    private const byte GetUpArt = 27;
    private const byte StandingArt = 39;
    private const CreatureAnimationFlags RandomInstallFlag = (CreatureAnimationFlags)0x800;

    [Fact]
    public void State210StartsCountedArtAndAdvancesAfterTheStateHandler()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
        Assert.Equal(KnockdownArt, creature.ActionArtSlot);
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(0, creature.ActionUntilTick);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        simulation.Run(3);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(1, creature.ActionCount);
        simulation.Tick();
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
        Assert.Equal(TremorRules.GettingUpState, creature.Dk2StateId);
        Assert.Equal(GetUpArt, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        simulation.Run(5);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(StandingArt, creature.ActionArtSlot);
    }

    [Theory]
    [InlineData(ActionAnimationFlags.None, 800)]
    [InlineData(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, 800)]
    [InlineData(ActionAnimationFlags.Complete, 1024)]
    [InlineData(ActionAnimationFlags.Wrapped, 1024)]
    public void StarterRetainsALiveMatchingClipAndRestartsAFinishedNonloopingClip(ActionAnimationFlags flags, int phase)
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        creature.ActionArtSlot = KnockdownArt;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = flags;
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(phase, creature.ActionAnimationPhase);
        Assert.Equal(2, creature.ActionCount);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
    }

    [Theory]
    [InlineData(ActionAnimationFlags.Complete, 0, true, 0)]
    [InlineData(ActionAnimationFlags.Wrapped, 1, false, 1)]
    [InlineData(ActionAnimationFlags.Complete, 1, false, byte.MaxValue)]
    [InlineData(ActionAnimationFlags.Wrapped, 2, false, 1)]
    [InlineData(ActionAnimationFlags.Wrapped, 4, false, 3)]
    [InlineData(ActionAnimationFlags.None, 2, false, 2)]
    public void Mode3ProcessesTheCountBeforeWaitingOrHandingArtToGetUp(ActionAnimationFlags flags, byte count, bool ended, byte remaining)
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        creature.ActionAnimationFlags = flags;
        creature.ActionCount = count;
        simulation.Tick();
        Assert.Equal(ended ? IdleActionId.GetUp : (IdleActionId)KnockdownAction, creature.IdleAction);
        Assert.Equal(ended ? 2 : remaining, creature.ActionCount);
        if (!ended && flags == ActionAnimationFlags.Wrapped && count == 4)
        {
            Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Wrapped));
        }
    }

    [Fact]
    public void ZeroRateMode3StillConsumesItsCycleBeforeTheDelayCall()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        creature.ActionAnimationRate = 0;
        creature.ActionAnimationFlags = ActionAnimationFlags.Wrapped;
        creature.ActionCount = 4;
        creature.ShouldDelayGetUp = true;
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
        Assert.False(creature.ShouldDelayGetUp);
        Assert.Equal(StandingArt, creature.ActionArtSlot);
        simulation.Tick();
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MissingAndStaticArtEndAtTheNextPoll(bool missing, bool staticArt)
    {
        (GameSimulation simulation, CreatureState creature) = Start(missing: missing, staticArt: staticArt);
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(0, creature.ActionAnimationRate);
        simulation.Tick();
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
        Assert.Equal(TremorRules.GettingUpState, creature.Dk2StateId);
    }

    [Fact]
    public void AnotherActionIsEndedBeforeKnockdownAndTheWaitingStateWaitsForAnyOwner()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        creature.SwingInProgress = true;
        simulation.Tick();
        Assert.False(creature.SwingInProgress);
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        creature.IdleAction = IdleActionId.None;
        creature.SwingInProgress = true;
        creature.ShouldDelayGetUp = true;
        simulation.Tick();
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
        Assert.True(creature.ShouldDelayGetUp);
    }

    [Fact]
    public void SnapshotCopyAndHashPreserveTheLiveClipAcrossBothActionBoundaries()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Run(2);
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), simulation.Database,
            [new TremorCreatureSystem()]);
        var copy = new CreatureState();
        copy.CopyFrom(creature);
        Assert.Equal(creature.IdleAction, copy.IdleAction);
        Assert.Equal(creature.ActionAnimationPhase, copy.ActionAnimationPhase);
        CreatureState restoredCreature = Assert.Single(restored.World.Creatures);
        restoredCreature.ActionAnimationPhase++;
        Assert.NotEqual(simulation.StateHash(), restored.StateHash());
        restoredCreature.ActionAnimationPhase--;
        for (int i = 0; i < 13; i++)
        {
            Assert.Equal(simulation.StateHash(), restored.StateHash());
            simulation.Tick();
            restored.Tick();
        }
    }

    [Fact]
    public void PickupInterruptsTheCountedActionBeforeTheHeldStateRuns()
    {
        (GameSimulation simulation, CreatureState creature) = Start(hand: true);
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        simulation.Tick(InputFrame.Of(new PickUpCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        Assert.NotEqual(KnockdownAction, (byte)creature.IdleAction);
        simulation.Run(2);
        Assert.True(creature.InHand);
        Assert.NotEqual(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(HandRules.HeldState, creature.Dk2StateId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrdinaryArtFreezesTheActiveRecoveryClipWithoutInstallingAnotherClip(bool getUp)
    {
        (GameSimulation simulation, CreatureState creature) = Start(ordinaryArt: false);
        if (getUp) { creature.Dk2StateId = TremorRules.WaitingState; }
        simulation.Tick();
        Assert.Equal(getUp ? (byte)IdleActionId.GetUp : KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(getUp ? GetUpArt : KnockdownArt, creature.ActionArtSlot);
        Assert.Equal(0, creature.ActionAnimationPhase);
        simulation.Run(8);
        Assert.Equal(getUp ? TremorRules.GettingUpState : TremorRules.WaitingState, creature.Dk2StateId);
        Assert.Equal(0, creature.ActionAnimationPhase);
    }

    [Fact]
    public void PossessionSkipsTheRecoveryHandlerButStillPollsAndAdvancesItsAction()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        creature.Possessed = true;
        simulation.Tick();
        Assert.Equal(2048, creature.ActionAnimationPhase);
        simulation.Run(6);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
        creature.Possessed = false;
        simulation.Tick();
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
    }

    [Fact]
    public void Reentering210RestartsTheCountButKeepsItsUnfinishedKnockdownClip()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        creature.ActionCount = 1;
        creature.Dk2StateId = TremorRules.KnockdownState;
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(2048, creature.ActionAnimationPhase);
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
    }

    [Fact]
    public void StartingWithoutARunningActionClearsAnExpiredLegacyDeadline()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        creature.ActionUntilTick = -10;
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(0, creature.ActionUntilTick);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(false, 4)]
    [InlineData(true, 2)]
    [InlineData(true, 4)]
    public void ZeroRateMode3ProcessesFlagsEvenWhenTheOrdinaryResourceIsAbsent(bool getUp, byte count)
    {
        (GameSimulation simulation, CreatureState creature) = Start(ordinaryArt: false);
        if (getUp) { creature.Dk2StateId = TremorRules.WaitingState; }
        simulation.Tick();
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped;
        creature.ActionAnimationRate = 0;
        creature.ActionCount = count;
        creature.ShouldDelayGetUp = true;
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(count == 4, creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        Assert.Equal(count == 2, creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Wrapped));
    }

    [Theory]
    [InlineData(CreatureSpeedMode.Walk)]
    [InlineData(CreatureSpeedMode.Run)]
    [InlineData(CreatureSpeedMode.Shuffle)]
    public void AStandingResourceDoesNotBypassTheMissingMovementResourceGate(CreatureSpeedMode speed)
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        creature.Body.Vel = new Fixed16Vector(100, 0);
        creature.SpeedMode = speed;
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(0, creature.ActionAnimationPhase);
    }

    [Fact]
    public void SlapDoesNotRunTheState255WakeTailForTheKnockdownAction()
    {
        (GameSimulation simulation, CreatureState creature) = Start(hand: true);
        simulation.Tick();
        simulation.Tick(InputFrame.Of(new SlapCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.NotEqual(TremorRules.GettingUpState, creature.Dk2StateId);
    }

    [Fact]
    public void AResolvedFallbackKeepsTheRequestedArtSlotAndRunsItsOwnFrames()
    {
        (GameSimulation simulation, CreatureState creature) = Start(missing: true, fallback: true);
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        Assert.Equal(KnockdownArt, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        simulation.Run(5);
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
    }

    [Fact]
    public void HandoverToGetUpDoesNotInstallTheRandomizedOrdinaryClipBetweenActions()
    {
        (GameSimulation simulation, CreatureState creature) = Start(randomStanding: true);
        var expected = SimRandom.Restore(simulation.Rng.SaveState());
        simulation.Run(6);
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
        Assert.Equal(GetUpArt, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(expected.NextInt(int.MaxValue), simulation.Rng.NextInt(int.MaxValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RandomInstallationDrawOccursOnlyWhenTheKnockdownClipIsInstalled(bool retained)
    {
        (GameSimulation simulation, CreatureState creature) = Start(randomKnockdown: true);
        var expected = SimRandom.Restore(simulation.Rng.SaveState());
        if (retained)
        {
            creature.ActionArtSlot = KnockdownArt;
            creature.ActionAnimationPhase = 700;
            creature.ActionAnimationPreviousPhase = 600;
            creature.ActionAnimationRate = 100;
        }
        simulation.Tick();
        Assert.Equal(KnockdownAction, (byte)creature.IdleAction);
        if (!retained) { expected.NextInt(2); }
        Assert.Equal(expected.NextInt(int.MaxValue), simulation.Rng.NextInt(int.MaxValue));
    }

    private static (GameSimulation Simulation, CreatureState Creature) Start(bool missing = false,
        bool staticArt = false, bool hand = false, bool ordinaryArt = true, bool fallback = false,
        bool randomStanding = false, bool randomKnockdown = false)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        var animated = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        slots[KnockdownArt] = missing ? default : staticArt ? new CreatureAnimationTiming { ResourceType = 5 } : animated;
        if (randomKnockdown) { slots[KnockdownArt] = slots[KnockdownArt] with { Flags = RandomInstallFlag }; }
        if (fallback) { slots[4] = animated; }
        slots[GetUpArt] = animated;
        if (ordinaryArt) { slots[StandingArt] = animated; }
        if (randomStanding) { slots[StandingArt] = animated with { Flags = RandomInstallFlag }; }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = 60, ArtSlots = slots };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var tile = new TilePos(3, 3);
        world.Tile(tile).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(tile).OwnerPlayerId = PlayerIds.FirstKeeper;
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, tile);
        StatePlacement.Place(creature, TremorRules.KnockdownState);
        creature.StateEnteredTick = -1;
        ISimulationSystem[] systems = hand ? [new HandSystem(), new TremorCreatureSystem()] : [new TremorCreatureSystem()];
        return (new GameSimulation(database, world, 42, systems), creature);
    }
}
