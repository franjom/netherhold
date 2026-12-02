// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class CombatPitSpectatorClockTests
{
    public enum CheerArt : byte { None = 0, Happy = 8, Standing = 20 }

    [Theory]
    [InlineData(ActionAnimationFlags.None, 800)]
    [InlineData(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, 800)]
    [InlineData(ActionAnimationFlags.Complete, 1024)]
    [InlineData(ActionAnimationFlags.Wrapped, 1024)]
    public void BeginKeepsOrReinstallsTheMatchingClipUsingTerminalAndLoopFlags(ActionAnimationFlags flags, int phase)
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        creature.ActionArtSlot = (byte)CheerArt.Standing;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = flags;
        creature.LateChooserOwnsArt = true;
        simulation.Tick();
        Assert.Equal(CombatPitActionId.SpectatorOtherCheer, creature.CombatPitAction);
        Assert.Equal(phase, creature.ActionAnimationPhase);
        Assert.Equal(2, creature.ActionCount);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        Assert.False(creature.LateChooserOwnsArt);
    }

    [Theory]
    [InlineData(600, 700, 0)]
    [InlineData(700, 700, 1)]
    [InlineData(700, 0, 1)]
    public void BeginSoundUsesRetainedPhaseAndPrecedesTheActionAndCountStores(int previous, int phase, int requests)
    {
        (GameSimulation simulation, CreatureState creature) = Start(seed: 1);
        creature.ActionArtSlot = (byte)CheerArt.Happy;
        creature.ActionAnimationPhase = phase;
        creature.ActionAnimationPreviousPhase = previous;
        creature.ActionAnimationRate = 100;
        var sink = new SoundProbe(creature);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(CombatPitActionId.SpectatorCheer, creature.CombatPitAction);
        Assert.Equal(requests, sink.Requests);
        if (requests > 0)
        {
            Assert.Equal(CombatPitActionId.None, sink.ActionAtSound);
            Assert.Equal(0, sink.CountAtSound);
            Assert.Equal(phase, sink.PhaseAtSound);
        }
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(phase + 100, creature.ActionAnimationPhase);
    }

    [Theory]
    [InlineData(15, 1024)]
    [InlineData(16, 0)]
    [InlineData(-1, 0)]
    public void OrdinaryResourcePresenceUsesSignedQuantizedVelocityBeforeTheCheerOverride(int velocity, int phase)
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        creature.Body.Vel = new Fixed16Vector(velocity, 0);
        simulation.Tick();
        Assert.Equal(CombatPitActionId.SpectatorOtherCheer, creature.CombatPitAction);
        Assert.Equal(phase, creature.ActionAnimationPhase);
    }

    [Fact]
    public void MissingOrdinaryArtStopsAdvancementWithoutEndingTheCheer()
    {
        (GameSimulation simulation, CreatureState creature) = Start(ordinaryArt: false);
        simulation.Run(3);
        Assert.Equal(CombatPitActionId.SpectatorOtherCheer, creature.CombatPitAction);
        Assert.Equal(0, creature.ActionAnimationPhase);
        Assert.Equal(2, creature.ActionCount);
    }

    [Fact]
    public void CompletionInstallsStandingArtOnTheTurnTheStateReturnsToChoosing()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Run(5);
        Assert.Equal(CombatPitSpectatorRules.CheeringState, creature.Dk2StateId);
        Assert.Equal(1, creature.ActionCount);
        Assert.Equal(0, creature.ActionAnimationRate);
        simulation.Tick();
        Assert.Equal(CombatPitActionId.None, creature.CombatPitAction);
        Assert.Equal(CombatPitSpectatorRules.ChoosingState, creature.Dk2StateId);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.True(creature.LateChooserOwnsArt);
    }

    [Fact]
    public void MovementAfterTheFirstWaitTurnEndsTheCheerAndHandsArtToTheLateChooser()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Run(2);
        creature.PosX++;
        simulation.Tick();
        Assert.Equal(CombatPitActionId.None, creature.CombatPitAction);
        Assert.Equal(CombatPitSpectatorRules.ChoosingState, creature.Dk2StateId);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.True(creature.LateChooserOwnsArt);
    }

    [Theory]
    [InlineData(1U, CheerArt.Happy, CombatPitActionId.SpectatorCheer)]
    [InlineData(3U, CheerArt.Standing, CombatPitActionId.SpectatorOtherCheer)]
    public void ThePresenceOrDoesNotPreventSelectionOfTheOtherMissingClip(uint seed, CheerArt missing,
        CombatPitActionId action)
    {
        (GameSimulation simulation, CreatureState creature) = Start(seed: seed, missing: missing);
        simulation.Tick();
        Assert.Equal(action, creature.CombatPitAction);
        Assert.Equal(0, creature.ActionAnimationRate);
        simulation.Tick();
        Assert.Equal(CombatPitActionId.None, creature.CombatPitAction);
        Assert.Equal(CombatPitSpectatorRules.ChoosingState, creature.Dk2StateId);
    }

    [Theory]
    [InlineData(ActionAnimationFlags.Complete, 0, true, 0)]
    [InlineData(ActionAnimationFlags.Wrapped, 1, false, 1)]
    [InlineData(ActionAnimationFlags.Complete, 1, false, 255)]
    [InlineData(ActionAnimationFlags.Wrapped, 2, false, 1)]
    [InlineData(ActionAnimationFlags.Wrapped | ActionAnimationFlags.Loop, 3, false, 2)]
    [InlineData(ActionAnimationFlags.Complete | ActionAnimationFlags.Loop, 3, false, 2)]
    [InlineData(ActionAnimationFlags.None, 2, false, 2)]
    public void TheModeZeroRunnerProcessesCycleFlagsAndCountBeforeTheWait(ActionAnimationFlags flags, byte count,
        bool ended, byte remaining)
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        creature.ActionAnimationFlags = flags;
        creature.ActionCount = count;
        simulation.Tick();
        Assert.Equal(ended ? CombatPitActionId.None : CombatPitActionId.SpectatorOtherCheer, creature.CombatPitAction);
        Assert.Equal(remaining, creature.ActionCount);
        Assert.Equal(ended ? CombatPitSpectatorRules.ChoosingState : CombatPitSpectatorRules.CheeringState, creature.Dk2StateId);
        if (!ended && count == 2) { Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop)); }
    }

    [Fact]
    public void ZeroRateEndsBeforeProcessingThePreviousCycleFlags()
    {
        (GameSimulation simulation, CreatureState creature) = Start(ordinaryArt: false);
        simulation.Tick();
        creature.ActionAnimationRate = 0;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped;
        creature.ActionCount = 3;
        simulation.Tick();
        Assert.Equal(CombatPitActionId.None, creature.CombatPitAction);
        Assert.Equal(0, creature.ActionCount);
        Assert.Equal(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, creature.ActionAnimationFlags);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacingAnActionKeepsItsMatchingClipAndSkipsTheInstallersRandomDraw(bool retained)
    {
        (GameSimulation simulation, CreatureState creature) = Start(randomArt: true);
        uint initial = ((Dk2Lcg)simulation.Rng.Algorithm).Seed;
        if (retained)
        {
            creature.CombatPitAction = CombatPitActionId.SpectatorCheer;
            creature.ActionArtSlot = (byte)CheerArt.Standing;
            creature.ActionAnimationPhase = 700;
            creature.ActionAnimationPreviousPhase = 600;
            creature.ActionAnimationRate = 100;
        }
        simulation.Tick();
        uint selected = Dk2Lcg.Step(initial);
        Assert.Equal(retained ? selected : Dk2Lcg.Step(selected), ((Dk2Lcg)simulation.Rng.Algorithm).Seed);
        Assert.Equal(retained ? 800 : 1024, creature.ActionAnimationPhase);
        Assert.False(creature.LateChooserOwnsArt);
    }

    [Fact]
    public void CompletionConsumesTheStandingInstallerDrawBeforeTheNextTurnsSpotSelection()
    {
        (GameSimulation simulation, CreatureState creature) = Start(randomStanding: true);
        simulation.Tick();
        uint selected = ((Dk2Lcg)simulation.Rng.Algorithm).Seed;
        simulation.Run(5);
        Assert.Equal(CombatPitSpectatorRules.ChoosingState, creature.Dk2StateId);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.Equal(Dk2Lcg.Step(selected), ((Dk2Lcg)simulation.Rng.Algorithm).Seed);
    }

    [Fact]
    public void ReplacingVictoryWithACheerKeepsTheirMatchingArtAndSkipsTheInstallersRandomDraw()
    {
        (GameSimulation simulation, CreatureState creature) = Start(seed: 1, randomArt: true);
        creature.CombatPitAction = CombatPitActionId.Victory;
        creature.ActionArtSlot = (byte)CheerArt.Happy;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        uint initial = ((Dk2Lcg)simulation.Rng.Algorithm).Seed;
        var sink = new SoundProbe(creature);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(CombatPitActionId.SpectatorCheer, creature.CombatPitAction);
        Assert.Equal(800, creature.ActionAnimationPhase);
        Assert.Equal(Dk2Lcg.Step(Dk2Lcg.Step(initial)), ((Dk2Lcg)simulation.Rng.Algorithm).Seed);
        Assert.Equal(0, sink.Requests);
    }

    [Fact]
    public void MissingStandingCheerUsesItsSingleHopWalkingFallback()
    {
        (GameSimulation simulation, CreatureState creature) = Start(missing: CheerArt.Standing, fallback: true);
        simulation.Tick();
        Assert.Equal(CombatPitActionId.SpectatorOtherCheer, creature.CombatPitAction);
        Assert.Equal((byte)CheerArt.Standing, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(2, creature.ActionCount);
    }

    [Fact]
    public void MovementOnTheFirstWaitTurnIsRememberedWithoutCancellingTheCheer()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        creature.PosX++;
        simulation.Tick();
        Assert.Equal(CombatPitActionId.SpectatorOtherCheer, creature.CombatPitAction);
        Assert.Equal(CombatPitSpectatorRules.CheeringState, creature.Dk2StateId);
        Assert.Equal(creature.PosX, creature.SpectatorPosX);
        Assert.Equal(creature.PosY, creature.SpectatorPosY);
    }

    [Fact]
    public void AQuietPitStillWaitsForTheCurrentCheerBeforeLeavingSpectating()
    {
        (GameSimulation simulation, CreatureState creature) = Start();
        simulation.Tick();
        RoomInstance pit = RoomIndex.RoomAt(simulation.World, simulation.Database,
            simulation.World.TileIndex(creature.Tile))!;
        simulation.World.TileAtIndex(pit.TileIndices[0]).PitFightSeenTick = -100;
        simulation.Run(4);
        Assert.Equal(CombatPitSpectatorRules.CheeringState, creature.Dk2StateId);
        Assert.True(creature.HeldPlace.IsHeld);
        simulation.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.False(creature.HeldPlace.IsHeld);
        Assert.Equal(CombatPitActionId.None, creature.CombatPitAction);
        Assert.Equal(39, creature.ActionArtSlot);
    }

    [Theory]
    [InlineData(1U, CombatPitActionId.SpectatorCheer, CheerArt.Happy)]
    [InlineData(3U, CombatPitActionId.SpectatorOtherCheer, CheerArt.Standing)]
    public void LeavingSpectatingReleasesTheRoomWithoutCancellingTheLiveAction(uint seed,
        CombatPitActionId action, CheerArt slot)
    {
        (GameSimulation simulation, CreatureState creature) = Start(seed: seed);
        simulation.Tick();
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(simulation.World, simulation.Database),
            creature, CreatureStateMachine.Idle));
        Assert.False(creature.HeldPlace.IsHeld);
        Assert.Equal(action, creature.CombatPitAction);
        Assert.Equal((byte)slot, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.False(creature.LateChooserOwnsArt);
        simulation.Tick();
        Assert.Equal(action, creature.CombatPitAction);
        Assert.Equal(2048, creature.ActionAnimationPhase);
    }

    private sealed class SoundProbe : ISimulationEventSink
    {
        private readonly CreatureState _creature;
        public SoundProbe(CreatureState creature) { _creature = creature; }
        public int Requests { get; private set; }
        public CombatPitActionId ActionAtSound { get; private set; }
        public byte CountAtSound { get; private set; }
        public int PhaseAtSound { get; private set; }
        public void Emit(in SimEvent simEvent)
        {
            if (simEvent.ThingSound is null) { return; }
            Requests++;
            ActionAtSound = _creature.CombatPitAction;
            CountAtSound = _creature.ActionCount;
            PhaseAtSound = _creature.ActionAnimationPhase;
        }
    }

    private static (GameSimulation Simulation, CreatureState Creature) Start(uint seed = 3, bool ordinaryArt = true,
        CheerArt missing = CheerArt.None, bool randomArt = false, bool randomStanding = false, bool fallback = false)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        var clip = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        slots[(byte)CheerArt.Happy] = slots[(byte)CheerArt.Standing] = clip;
        if (missing != CheerArt.None) { slots[(byte)missing] = default; }
        if (fallback) { slots[1] = clip; }
        if (ordinaryArt) { slots[39] = clip; }
        if (randomArt)
        {
            slots[(byte)CheerArt.Happy] = slots[(byte)CheerArt.Standing] = clip with { Flags = (CreatureAnimationFlags)0x800 };
        }
        if (randomStanding) { slots[39] = clip with { Flags = (CreatureAnimationFlags)0x800 }; }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = 54, ArtSlots = slots };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var tile = new TilePos(4, 4);
        RoomRules.Place(database, ref world.Tile(tile), database.Room(RoomTypeId.CombatPit), PlayerIds.FirstKeeper);
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, tile);
        creature.CurrentJob = JobType.CombatPitSpectate;
        StatePlacement.As(creature, CreatureActivity.AtWork);
        StatePlacement.Place(creature, CombatPitSpectatorRules.FacingState);
        creature.PitStateEnteredTick = -1;
        creature.HeldPlace = new RoomPlace(world.TileIndex(tile), RoomCapacityRules.Units);
        creature.HookCountdown = 1000;
        var rng = new Dk2Lcg(seed);
        var simulation = new GameSimulation(database, world, new SimRandom(rng), [new CreatureJobSystem()]);
        rng.Reseed(seed);
        return (simulation, creature);
    }
}
