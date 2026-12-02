// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class GetUpActionTests
{
    private const IdleActionId GetUpAction = IdleActionId.GetUp;
    private const byte GetUpArt = 27;
    /// <summary>The late chooser's standing slot (LateArtChooser).</summary>
    private const byte StandingArt = 39;

    [Theory]
    [InlineData(DropLandingRules.StunnedState)]
    [InlineData(BoulderRules.StunnedState)]
    public void ExpiryStartsCountedArtBeforeTheNextActionPoll(int state)
    {
        (GameSimulation sim, CreatureState creature) = Start(state);
        sim.Tick();
        Assert.Equal(DropLandingRules.GettingUpState, creature.Dk2StateId);
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.Equal(GetUpArt, creature.ActionArtSlot);
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(0, creature.ActionUntilTick);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        Assert.Equal(PrisonRules.NoPrison, creature.PrisonOwnerPlayerId);
        sim.Tick();
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.Equal(2048, creature.ActionAnimationPhase);
    }

    [Fact]
    public void CompletionIsConsumedByTheFollowingPollAndTheChooserStandsTheCreature()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState);
        sim.Run(4);
        Assert.Equal(DropLandingRules.GettingUpState, creature.Dk2StateId);
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
        sim.Tick();
        Assert.Equal(GetUpAction, creature.IdleAction);
        sim.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(DropLandingRules.StandingState, creature.Dk2StateId);
        // With no action the chooser (0x0048BE50, 0x0048C369) installs standing art that turn.
        Assert.Equal(StandingArt, creature.ActionArtSlot);
    }

    [Fact]
    public void MissingOrdinaryArtStopsTheChooserBeforeTheActiveGetUpAdvances()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState, standingArt: false);
        sim.Run(6);
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.Equal(GetUpArt, creature.ActionArtSlot);
        Assert.Equal(0, creature.ActionAnimationPhase);
    }


    [Fact]
    public void MissingArtStillStartsAndEndsAtItsFirstPoll()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState, missingArt: true);
        sim.Tick();
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.Equal(DropLandingRules.GettingUpState, creature.Dk2StateId);
        sim.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(DropLandingRules.StandingState, creature.Dk2StateId);
    }

    [Fact]
    public void State257WaitsForAnotherActionOwnerEvenWithoutADeadline()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.GettingUpState);
        creature.SwingInProgress = true;
        sim.Tick();
        Assert.Equal(DropLandingRules.GettingUpState, creature.Dk2StateId);
        creature.SwingInProgress = false;
        sim.Tick();
        Assert.Equal(DropLandingRules.StandingState, creature.Dk2StateId);
    }

    [Fact]
    public void ReplacementEndsTheOldOwnerButKeepsAMatchingUnfinishedClip()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState);
        creature.SwingInProgress = true;
        creature.ActionArtSlot = GetUpArt;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop;
        sim.Tick();
        Assert.False(creature.SwingInProgress);
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.Equal(800, creature.ActionAnimationPhase);
        Assert.Equal(700, creature.ActionAnimationPreviousPhase);
        Assert.Equal(2, creature.ActionCount);
    }

    [Fact]
    public void SaveAndCopyPreserveTheActiveActionAndCompletionBoundary()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState);
        sim.Run(2);
        Assert.Equal(GetUpAction, creature.IdleAction);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database,
            [new CreatureStatusSystem()]);
        var copy = new CreatureState();
        copy.CopyFrom(creature);
        Assert.Equal(GetUpAction, copy.IdleAction);
        Assert.Equal(creature.ActionAnimationPhase, copy.ActionAnimationPhase);
        for (int i = 0; i < 8; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    [Fact]
    public void TremorState263WaitsForAnotherActionOwner()
    {
        (GameSimulation sim, CreatureState creature) = Start(TremorRules.WaitingState, tremor: true);
        creature.SwingInProgress = true;
        creature.ShouldDelayGetUp = true;
        sim.Tick();
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
        Assert.True(creature.ShouldDelayGetUp);
        creature.SwingInProgress = false;
        sim.Tick();
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
        Assert.False(creature.ShouldDelayGetUp);
        sim.Tick();
        Assert.Equal(TremorRules.GettingUpState, creature.Dk2StateId);
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.Equal(1024, creature.ActionAnimationPhase);
    }

    [Fact]
    public void TremorState264WaitsForAnyActionBeforeReturningIdle()
    {
        (GameSimulation sim, CreatureState creature) = Start(TremorRules.GettingUpState, tremor: true);
        creature.SwingInProgress = true;
        sim.Tick();
        Assert.Equal(TremorRules.GettingUpState, creature.Dk2StateId);
        creature.SwingInProgress = false;
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    public void SlapBeforeTheSweepStartsOnlyCompletedStunArtAndUsesThatTurnsPoll(bool completed, bool missingArt, bool wrapped)
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState,
            missingArt: missingArt, hand: true);
        creature.StunTicks = 100;
        // 0x004813C0 tests [creature+0xF1] against 6: completed or wrapped.
        completed |= wrapped;
        creature.ActionAnimationFlags = wrapped ? ActionAnimationFlags.Wrapped
            : completed ? ActionAnimationFlags.Complete : ActionAnimationFlags.None;
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        Assert.Equal(completed ? missingArt ? DropLandingRules.StandingState : DropLandingRules.GettingUpState
            : DropLandingRules.StunnedState, creature.Dk2StateId);
        Assert.Equal(completed && !missingArt ? GetUpAction : IdleActionId.None, creature.IdleAction);
        if (completed && !missingArt)
        {
            Assert.Equal(1024, creature.ActionAnimationPhase);
            Assert.True(creature.ActionHandlerDone);
        }
    }

    /// <summary>Only raw state 255 wakes (0x004813C0 tests [+0x25E] == 0xFF): the boulder's 256 keeps its stun.</summary>
    [Fact]
    public void SlapWakesNoStunButState255()
    {
        (GameSimulation sim, CreatureState creature) = Start(BoulderRules.StunnedState, hand: true);
        creature.StunTicks = 100;
        creature.ActionAnimationFlags = ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped;
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        Assert.NotEqual(GetUpAction, creature.IdleAction);
        Assert.NotEqual(DropLandingRules.GettingUpState, creature.Dk2StateId);
    }

    [Fact]
    public void AStunnedSlapWakesAndStillCountsTheSlap()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState, hand: true);
        creature.StunTicks = 100;
        creature.ActionAnimationFlags = ActionAnimationFlags.Complete;
        int before = sim.World.Player(PlayerIds.FirstKeeper).SlapCount;
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        Assert.Equal(DropLandingRules.GettingUpState, creature.Dk2StateId);
        Assert.Equal(before + 1, sim.World.Player(PlayerIds.FirstKeeper).SlapCount);
    }

    [Fact]
    public void DefaultRuntimeStartsOnceAndCombatInterruptsBeforeRecovery()
    {
        (GameSimulation sim, CreatureState creature) = Start(DropLandingRules.StunnedState, fullRuntime: true);
        creature.PrisonOwnerPlayerId = PrisonRules.NoPrison;
        sim.Tick();
        Assert.Equal(DropLandingRules.GettingUpState, creature.Dk2StateId);
        Assert.Equal(GetUpAction, creature.IdleAction);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        sim.World.Tile(new TilePos(4, 3)).TerrainId = Dk2TerrainFixture.ClaimedPath;
        CreatureState enemy = sim.World.SpawnCreature(sim.Database, creature.CreatureTypeId,
            new PlayerId(PlayerIds.FirstKeeper + 1), new TilePos(4, 3));
        StatePlacement.Place(enemy, CreatureStateMachine.Idle);
        Dk2TerrainFixture.SetKnownIdentities(sim.World);
        sim.World.RefreshAttackability();
        Assert.True(CombatRules.MayLookForAFight(sim.World, sim.Database, creature, force: false));
        creature.LastFightScanTileIndex = -1;
        sim.Tick();
        Assert.NotEqual(DropLandingRules.GettingUpState, creature.Dk2StateId);
        Assert.NotEqual(GetUpAction, creature.IdleAction);
        Assert.Equal(FightTargetKind.Creature, creature.FightTargetKind);
        Assert.Equal(enemy.Id, creature.FightTargetId);
    }

    private static (GameSimulation Sim, CreatureState Creature) Start(int state, bool missingArt = false,
        bool tremor = false, bool hand = false, bool fullRuntime = false, bool standingArt = true)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (standingArt)
        {
            slots[StandingArt] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        if (!missingArt)
        {
            slots[GetUpArt] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with
        {
            CreatureId = 60, ArtSlots = slots, GetUpFrames = 200, GetUpFramesPerSecond = 1,
        };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper, (byte)(PlayerIds.FirstKeeper + 1)]);
        world.Tile(new TilePos(3, 3)).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(new TilePos(3, 3)).OwnerPlayerId = PlayerIds.FirstKeeper;
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        StatePlacement.Place(creature, state);
        creature.StateEnteredTick = -1;
        creature.StunTicks = 1;
        creature.PrisonOwnerPlayerId = PlayerIds.FirstKeeper;
        ISimulationSystem[] systems = fullRuntime ? SimulationSystems.Default() : tremor ? [new TremorCreatureSystem()]
            : hand ? [new HandSystem(), new CreatureStatusSystem()] : [new CreatureStatusSystem()];
        return (new GameSimulation(database, world, 42, systems), creature);
    }
}
