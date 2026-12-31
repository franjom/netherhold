// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Steering;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public partial class TorturerTests
{
    [Theory]
    [InlineData(0, ActionAnimationFlags.Wrapped, 2, true, 1, ActionAnimationFlags.Wrapped)]
    [InlineData(0, ActionAnimationFlags.Wrapped, 1, true, 1, ActionAnimationFlags.Wrapped)]
    [InlineData(100, ActionAnimationFlags.Wrapped, 0, true, 0, ActionAnimationFlags.Wrapped)]
    [InlineData(100, ActionAnimationFlags.Wrapped, 1, false, 1, ActionAnimationFlags.Wrapped)]
    [InlineData(100, ActionAnimationFlags.Wrapped | ActionAnimationFlags.Loop, 2, false, 1, ActionAnimationFlags.Wrapped)]
    [InlineData(100, ActionAnimationFlags.Wrapped | ActionAnimationFlags.Loop, 3, false, 2, ActionAnimationFlags.Loop)]
    public void Mode3ProcessesWrappedCycleCountsEvenWhenZeroRateCompletesTheAnimation(
        int rate, ActionAnimationFlags flags, byte count, bool expectedDone, byte expectedCount, ActionAnimationFlags expectedFlags)
    {
        (GameSimulation sim, CreatureState creature, CreatureState _, ListEventSink _) = WhipScenario();
        sim.Tick();
        creature.ActionAnimationRate = rate;
        creature.ActionAnimationFlags = flags;
        creature.ActionCount = count;
        sim.Tick();

        Assert.Equal(expectedDone, creature.WhipAnimationDone);
        Assert.Equal(expectedCount, creature.ActionCount);
        Assert.Equal(expectedFlags, creature.ActionAnimationFlags);
    }

    [Fact]
    public void WhipWaitsForFacingBeforeBeginningTheCountedAction()
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink sink) = WhipScenario();
        actor.Heading = (Bearing.Of(victim.PosX - actor.PosX, victim.PosY - actor.PosY) + Bearing.Turn / 2) & Bearing.Mask;
        sim.Tick();
        Assert.Equal(TortureRules.TorturerFacingState, actor.Dk2StateId);
        Assert.Equal(0, CreatureCurrentAction.IndexOf(actor, sim.Database.CreatureById(actor.CreatureTypeId), sim.CurrentTick));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "whip_started");
        for (int i = 0; i < 32 && actor.Dk2StateId != TortureRules.TorturerWhippingState; i++) { sim.Tick(); }
        Assert.Equal(63, CreatureCurrentAction.IndexOf(actor, sim.Database.CreatureById(actor.CreatureTypeId), sim.CurrentTick));
        Assert.Equal(32, actor.ActionArtSlot);
        Assert.Equal(2, actor.ActionCount);
    }

    [Fact]
    public void WhipRequestsOneRealEffectAtSixTurnsAndKeepsItsLongAnimation()
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        int health = victim.Health;
        sim.Run(5);
        Assert.Empty(WhipEffects(sink));
        sim.Tick();
        ViewEffectRequest effect = Assert.Single(WhipEffects(sink));
        Assert.Equal(new PlayerId(Keeper), effect.Owner);
        Assert.Equal(new FpPosition3(new Fp32(victim.PosX), new Fp32(victim.PosY), new Fp32(victim.PosZ + Fp32.One)), effect.Position);
        Assert.Equal(0, effect.AttachedCreatureId);
        Assert.Equal(health, victim.Health);
        Assert.Equal(TortureRules.TorturerWhippingState, actor.Dk2StateId);
        Assert.Equal(63, CreatureCurrentAction.IndexOf(actor, sim.Database.CreatureById(actor.CreatureTypeId), sim.CurrentTick));
        sim.Run(5);
        Assert.Single(WhipEffects(sink));
    }

    [Fact]
    public void WhipMissingArtStillWaitsForTheCallback()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink sink) = WhipScenario(missingArt: true);
        sim.Tick();
        sim.Run(5);
        Assert.Equal(TortureRules.TorturerWhippingState, actor.Dk2StateId);
        Assert.Equal(1, actor.ActionCount);
        Assert.Empty(WhipEffects(sink));
        sim.Tick();
        Assert.Single(WhipEffects(sink));
        Assert.Equal(TortureRules.TorturerFacingState, actor.Dk2StateId);
    }

    [Fact]
    public void WhipShortAnimationLatchesCompletionUntilTheSixthTurnCallback()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink sink) = WhipScenario(shortArt: true);
        sim.Run(6);
        Assert.True(actor.WhipAnimationDone);
        Assert.Equal(byte.MaxValue, actor.ActionCount);
        Assert.False(actor.ActionHandlerDone);
        Assert.Equal(IdleActionId.Whip, actor.IdleAction);
        Assert.Empty(WhipEffects(sink));
        sim.Tick();
        Assert.Single(WhipEffects(sink));
        Assert.Equal(IdleActionId.None, actor.IdleAction);
    }

    [Fact]
    public void WhipMissingArtUsesResourceOneWithoutChangingTheRequestedSlot()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink sink) = WhipScenario(missingArt: true, fallbackArt: true);
        sim.Tick();
        Assert.Equal(32, actor.ActionArtSlot);
        Assert.True(actor.ActionAnimationRate > 0);
        Assert.Equal(1, AnimationTimingRules.ResolveArtSlot(sim.Database.CreatureById(actor.CreatureTypeId), actor.ActionArtSlot));
        sim.Run(6);
        Assert.Single(WhipEffects(sink));
    }

    [Fact]
    public void WhipEffectFollowsItsOriginalVictimEvenWhenTheTileOccupantChanges()
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        victim.Possessed = true;
        victim.PosX = CreatureState.CentreOf(9);
        CreatureState replacement = ReplacementVictim(sim);
        sim.Run(6);
        ViewEffectRequest effect = Assert.Single(WhipEffects(sink));
        Assert.Equal(new Fp32(victim.PosX), effect.Position.X);
        Assert.NotEqual(new Fp32(replacement.PosX), effect.Position.X);
        Assert.Equal(TortureRules.TorturerWhippingState, actor.Dk2StateId);
    }

    [Fact]
    public void WhipSuppressesTheEffectWhenItsBoundVictimIsOffMap()
    {
        (GameSimulation sim, CreatureState _, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        victim.CarriedByCreatureId = 999;
        ReplacementVictim(sim);
        sim.Run(8);
        Assert.Empty(WhipEffects(sink));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhipRemovedTargetUsesTheNativeLiveSlotAndFollowsItsGenuineReuse(bool reuseSlot)
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        actor.Possessed = true;
        int originalId = victim.Id;
        ushort originalTag = victim.NativeSlotTag;
        Assert.True(sim.World.RemoveCreature(originalId));
        if (reuseSlot)
        {
            CreatureState replacement = ReplacementVictim(sim);
            Assert.NotEqual(originalId, replacement.Id);
            Assert.Equal(originalTag, replacement.NativeSlotTag);
        }
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, SimulationSystems.Default());
        var restoredEvents = new ListEventSink();
        restored.ObserveWith(restoredEvents);
        for (int i = 0; i < 6; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
        Assert.Equal(WhipEffects(sink), WhipEffects(restoredEvents));
        if (reuseSlot) { Assert.Single(WhipEffects(sink)); }
        else { Assert.Empty(WhipEffects(sink)); }
    }

    [Fact]
    public void WhipReleasedCorpseSlotDoesNotRemainALiveCallbackTarget()
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        actor.Possessed = true;
        CreatureDeathRules.BecomeCorpse(sim.World, sim.Database, victim);
        Assert.Equal(0, victim.NativeSlotTag);
        Assert.NotNull(sim.World.CreatureById(victim.Id));
        sim.Run(6);
        Assert.Empty(WhipEffects(sink));
    }

    [Fact]
    public void WhipCallbackUsesTheTorturersCurrentOwner()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink sink) = WhipScenario();
        sim.Tick();
        sim.World.ChangeCreatureOwner(sim.Database, actor, Rival);
        actor.Possessed = true;
        sim.Run(6);
        Assert.Equal(new PlayerId(Rival), Assert.Single(WhipEffects(sink)).Owner);
    }

    [Fact]
    public void WhipUnsignedDeadlineWrapCanMakeTheCallbackDueBeforeSixElapsedTurns()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario();
        sim.World.Player(actor.OwnerPlayerId).NextPaydayTick = default; // the jumped clock is not a payday
        byte[] snapshot = WorldSnapshot.ToBytes(sim);
        const int snapshotClockOffset = 8; // magic and format version precede the signed 64-bit world clock.
        BitConverter.GetBytes((long)uint.MaxValue - 3).CopyTo(snapshot, snapshotClockOffset);
        GameSimulation resumed = WorldSnapshot.FromBytes(snapshot, sim.Database, SimulationSystems.Default());
        var sink = new ListEventSink();
        resumed.ObserveWith(sink);
        resumed.Tick();
        CreatureState restoredActor = resumed.World.CreatureById(actor.Id)!;
        Assert.Equal(IdleActionId.Whip, restoredActor.IdleAction);
        Assert.Empty(WhipEffects(sink));
        resumed.Tick();
        Assert.Single(WhipEffects(sink));
    }

    [Fact]
    public void WhipMovementCancelsTheActionBeforeItsEffectIsDue()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink sink) = WhipScenario();
        sim.Run(2);
        actor.PosX += Fp32.One / 16;
        sim.Tick();
        Assert.Equal(TortureRules.TorturerFacingState, actor.Dk2StateId);
        Assert.Equal(0, CreatureCurrentAction.IndexOf(actor, sim.Database.CreatureById(actor.CreatureTypeId), sim.CurrentTick));
        actor.CurrentJob = JobType.None;
        StatePlacement.Place(actor, CreatureStateMachine.Idle);
        sim.Run(6);
        Assert.Empty(WhipEffects(sink));
    }

    private static CreatureState ReplacementVictim(GameSimulation sim)
    {
        CreatureState victim = sim.World.SpawnCreature(sim.Database, GoblinId, Rival, Wheel);
        StatePlacement.Place(victim, TortureRules.TorturedState);
        victim.Possessed = true;
        return victim;
    }

    [Fact]
    public void WhipFirstWaitSeedsStaleScratchAndSecondWaitObservesBothAxes()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario();
        actor.WaitPosX = -123;
        actor.WaitPosY = -456;
        sim.Run(2);
        Assert.Equal(63, CreatureCurrentAction.IndexOf(actor, sim.Database.CreatureById(actor.CreatureTypeId), sim.CurrentTick));
        Assert.Equal(actor.PosX, actor.WaitPosX);
        Assert.Equal(actor.PosY, actor.WaitPosY);
        actor.PosY += Fp32.One / 16;
        sim.Tick();
        Assert.Equal(TortureRules.TorturerFacingState, actor.Dk2StateId);
    }

    [Fact]
    public void WhipStateWaitsForAnyActionAndFacesTheCurrentTileOccupant()
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink _) = WhipScenario();
        StatePlacement.Place(actor, TortureRules.TorturerWhippingState);
        actor.SwingInProgress = true;
        actor.Heading = Bearing.Turn / 2;
        sim.Tick();
        Assert.Equal(TortureRules.TorturerWhippingState, actor.Dk2StateId);
        Assert.NotEqual(Bearing.Turn / 2, actor.Heading);
        Assert.True(actor.SwingInProgress);
    }

    [Fact]
    public void WhipCallbackContinuesAfterItsStateHasLostTheTileOccupant()
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        victim.Possessed = true;
        victim.PosX = CreatureState.CentreOf(9);
        sim.Tick();
        Assert.Equal(TortureRules.TorturerFacingState, actor.Dk2StateId);
        Assert.Equal(63, CreatureCurrentAction.IndexOf(actor, sim.Database.CreatureById(actor.CreatureTypeId), sim.CurrentTick));
        actor.Possessed = true;
        sim.Run(5);
        Assert.Single(WhipEffects(sink));
    }

    [Fact]
    public void WhipReentryKeepsItsUnfinishedClipAndSuppressesAnotherBeginSound()
    {
        (GameSimulation sim, CreatureState actor, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        GameTick originalStart = actor.WhipActionStartedTick;
        victim.Possessed = true;
        victim.PosX = CreatureState.CentreOf(9);
        sim.Tick();
        Assert.Equal(TortureRules.TorturerFacingState, actor.Dk2StateId);
        int retainedPhase = actor.ActionAnimationPhase;
        int rate = actor.ActionAnimationRate;
        victim.PosX = CreatureState.CentreOf(Wheel.X);
        sim.Tick();
        Assert.Equal(IdleActionId.Whip, actor.IdleAction);
        Assert.Equal(retainedPhase + rate, actor.ActionAnimationPhase);
        Assert.Equal(2, actor.ActionCount);
        Assert.True(actor.WhipActionStartedTick > originalStart);
        Assert.Equal(victim.NativeSlotTag, actor.WhipActionTargetTag);
        Assert.Single(sink.Events, e => e.ThingSound is { } sound && (ushort)sound.Event == 207);
        Assert.Empty(WhipEffects(sink));
    }

    [Fact]
    public void WhipCallbackChecksLiveSlotAndMapLayerWithoutAHealthOrStateGuard()
    {
        (GameSimulation sim, CreatureState _, CreatureState victim, ListEventSink sink) = WhipScenario();
        sim.Tick();
        sim.Run(5);
        victim.Possessed = true;
        victim.Health = 0;
        victim.Dk2StateId = CreatureStateMachine.Idle;
        ReplacementVictim(sim);
        sim.Tick();
        Assert.Single(WhipEffects(sink));
    }

    [Fact]
    public void WhipInterruptedByPickupCannotEmitItsDeferredEffect()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink sink) = WhipScenario();
        sim.Tick();
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, actor.Id)));
        sim.Run(8);
        Assert.Empty(WhipEffects(sink));
        Assert.Equal(0, actor.WhipActionTargetTag);
        Assert.Equal(GameTick.Zero, actor.WhipActionStartedTick);
    }

    [Fact]
    public void WhipPersistentFieldsIndependentlyAffectTheStateHash()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario(missingArt: true);
        sim.Run(3);
        ulong originalHash = sim.StateHash();
        ushort target = actor.WhipActionTargetTag;
        actor.WhipActionTargetTag = 0;
        Assert.NotEqual(originalHash, sim.StateHash());
        actor.WhipActionTargetTag = target;
        Assert.Equal(originalHash, sim.StateHash());

        GameTick started = actor.WhipActionStartedTick;
        actor.WhipActionStartedTick = new GameTick(started.Value + 1);
        Assert.NotEqual(originalHash, sim.StateHash());
        actor.WhipActionStartedTick = started;
        Assert.Equal(originalHash, sim.StateHash());

        actor.WhipAnimationDone = !actor.WhipAnimationDone;
        Assert.NotEqual(originalHash, sim.StateHash());
    }

    [Fact]
    public void WhipSnapshotAndClonePreserveTheBoundTargetClockAndCompletionLatch()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario(missingArt: true);
        sim.Run(3);
        Assert.True(actor.WhipAnimationDone);
        var copy = new CreatureState();
        copy.CopyFrom(actor);
        Assert.Equal(actor.WhipActionTargetTag, copy.WhipActionTargetTag);
        Assert.Equal(actor.WhipActionStartedTick, copy.WhipActionStartedTick);
        Assert.True(copy.WhipAnimationDone);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, SimulationSystems.Default());
        var originalEvents = new ListEventSink();
        var restoredEvents = new ListEventSink();
        sim.ObserveWith(originalEvents);
        restored.ObserveWith(restoredEvents);
        for (int i = 0; i < 10; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
        Assert.Equal(WhipEffects(originalEvents), WhipEffects(restoredEvents));
    }

    [Fact]
    public void WhipCompletionImmediatelyReplacesItsArtWithTheOrdinaryStandingSelection()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario();
        sim.Tick();
        for (int i = 0; i < 32 && actor.IdleAction != IdleActionId.None; i++) { sim.Tick(); }
        Assert.Equal(IdleActionId.None, actor.IdleAction);
        Assert.Equal(39, actor.ActionArtSlot);
    }

    /// <summary>With no standing art (and no walk art to fall back to) the chooser returns before a running action's
    /// art overrides it (0x0048C349): the whip clip neither advances nor ends.</summary>
    [Fact]
    public void WithoutOrdinaryArtTheRunningWhipClipFreezes()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario(movementArt: false);
        sim.Tick();
        int phase = actor.ActionAnimationPhase;
        sim.Run(32);
        Assert.Equal(IdleActionId.Whip, actor.IdleAction);
        const int whipArt = 32; // WhipActionRules.WhipArtSlot
        Assert.Equal(whipArt, actor.ActionArtSlot);
        Assert.Equal(phase, actor.ActionAnimationPhase);
    }

    [Theory]
    [InlineData(CreatureSpeedMode.Run, false, false, 2)]
    [InlineData(CreatureSpeedMode.Run, true, false, 34)]
    [InlineData(CreatureSpeedMode.Shuffle, true, false, 34)]
    [InlineData(CreatureSpeedMode.Walk, true, true, 40)]
    public void WhipLateChooserAppliesDrunkenMovementAndEnemyFloorOverridesInNativeOrder(
        CreatureSpeedMode mode, bool drunk, bool foreignFloor, int expectedSlot)
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario(enemyFloorArt: true);
        sim.Tick();
        actor.ActionHandlerDone = true;
        actor.WhipAnimationDone = true;
        if (foreignFloor) { sim.World.Tile(actor.Tile).OwnerPlayerId = Rival; }
        var velocity = new SetLateMovement(actor.Id, mode, drunk, foreignFloor);
        ISimulationSystem[] systems = [.. SimulationSystems.Default().Select(system => system is CreatureUpdateSystem update
            ? new CreatureUpdateSystem([.. update.Steps, velocity]) : system)];
        var resumed = GameSimulation.Resume(sim.Database, sim.World, sim.Rng, systems);
        resumed.Tick();
        Assert.Equal(expectedSlot, actor.ActionArtSlot);
    }

    /// <summary>The chooser runs every turn, not once: standing art left by the whip gives way to running art when
    /// she moves off (0x0048BE50), so the view does not draw a moving torturer in her standing pose.</summary>
    [Fact]
    public void StandingArtLeftByTheWhipIsReplacedOnceSheMoves()
    {
        (GameSimulation sim, CreatureState actor, CreatureState _, ListEventSink _) = WhipScenario();
        sim.Tick();
        for (int i = 0; i < 32 && actor.IdleAction != IdleActionId.None; i++) { sim.Tick(); }
        Assert.Equal(39, actor.ActionArtSlot);
        actor.TortureTargetTile = -1; // no victim left: she whips no more
        var velocity = new SetLateMovement(actor.Id, CreatureSpeedMode.Run, false, false);
        ISimulationSystem[] systems = [.. SimulationSystems.Default().Select(system => system is CreatureUpdateSystem update
            ? new CreatureUpdateSystem([.. update.Steps, velocity]) : system)];
        var resumed = GameSimulation.Resume(sim.Database, sim.World, sim.Rng, systems);
        resumed.Tick();
        Assert.Equal(2, actor.ActionArtSlot);
    }

    private sealed class SetLateMovement : ICreatureUpdateStep
    {
        private readonly int _creatureId;
        private readonly CreatureSpeedMode _mode;
        private readonly bool _drunk;
        private readonly bool _foreignFloor;

        public SetLateMovement(int creatureId, CreatureSpeedMode mode, bool drunk, bool foreignFloor)
        {
            _creatureId = creatureId;
            _mode = mode;
            _drunk = drunk;
            _foreignFloor = foreignFloor;
        }

        public string Name
        {
            get { return "late movement test input"; }
        }

        public void Execute(SimulationContext context) { }

        public void Update(SimulationContext context, CreatureState creature)
        {
            if (creature.Id != _creatureId) { return; }
            // One entity velocity unit: DK2 reads velocity >> 4, so anything below 16 is standing (0x004D5AF0).
            creature.Body.Vel = new Fixed16Vector(16, 0);
            creature.SpeedMode = _mode;
            creature.DrunkTicks = _drunk ? 1 : 0;
            if (_foreignFloor) { context.World.Tile(creature.Tile).OwnerPlayerId = Rival; }
        }
    }

    private static ViewEffectRequest[] WhipEffects(ListEventSink sink)
    {
        return [.. sink.Events.Where(e => e.EffectRequest is { EffectId.Value: 237 }).Select(e => e.EffectRequest!.Value)];
    }

    private static (GameSimulation Sim, CreatureState Actor, CreatureState Victim, ListEventSink Sink) WhipScenario(
        bool missingArt = false, bool shortArt = false, bool fallbackArt = false, bool enemyFloorArt = false, bool movementArt = true)
    {
        GameDatabase source = Db;
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values.Select(c => c with
        {
            ArtSlots = Enumerable.Range(0, CreatureDef.ArtSlotCount).Select(slot => slot == 32
                ? missingArt ? default : shortArt
                    ? new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 }
                    : new CreatureAnimationTiming { ResourceType = 6, Flags = CreatureAnimationFlags.Present, FrameCount = 100, FramesPerSecond = 30 }
                : slot == 1 && fallbackArt ? new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 }
                : slot == 40 && enemyFloorArt ? new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 }
                // The late chooser's standing, running, shuffling and drunken slots; walk (1) stays the fixture's.
                : slot is 2 or 34 or 38 or 39 && movementArt ? new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 }
                : c.ArtSlot(slot)).ToArray(),
        }), source.Variables, objects: source.Objects.Values, keeperSpells: source.KeeperSpells.Values, shots: source.Shots.Values, doors: source.Doors.Values, traps: source.Traps.Values, creatureSpells: source.CreatureSpells.Values, effects: source.Effects.Values, effectElements: source.EffectElements.Values);
        WorldState world = World(db);
        CreatureState victim = Victim(db, world);
        victim.HookCountdown = 100;
        CreatureState actor = world.SpawnCreature(db, MistressId, Keeper, new TilePos(8, 4));
        actor.CurrentJob = JobType.Torture;
        actor.TortureTargetTile = Index(world, Wheel);
        actor.JobTileIndex = Index(world, actor.Tile);
        StatePlacement.Place(actor, TortureRules.TorturerFacingState);
        actor.Heading = Bearing.Of(victim.PosX - actor.PosX, victim.PosY - actor.PosY);
        Dk2TerrainFixture.SetKnownIdentities(world);
        var sim = new GameSimulation(db, world, seed: 42, SimulationSystems.Default());
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, actor, victim, sink);
    }
}
