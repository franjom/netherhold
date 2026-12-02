// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class CasinoActionClockTests
{
    private const CreatureAnimationFlags RandomInstallFlag = (CreatureAnimationFlags)0x800;
    [Theory]
    [InlineData(3U, false, 65, 14)]
    [InlineData(1U, false, 66, 8)]
    [InlineData(1U, true, 67, 9)]
    [InlineData(2U, false, 68, 20)]
    public void TheTableInstallsTheSelectedActionOnTheProductionActor(uint seed, bool stingy, byte action, byte slot)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState,
            tableArts: true, stingy: stingy, seed: seed);
        simulation.Tick();
        Assert.Equal(action, (byte)creature.IdleAction);
        Assert.Equal(slot, creature.ActionArtSlot);
        Assert.Equal(4, creature.ActionCount);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(CasinoStep.PlayingState, creature.Dk2StateId);
    }

    [Theory]
    [InlineData(CasinoStep.OnTheFloorState, 68, 20, 2)]
    [InlineData(CasinoStep.AtTheTableState, 68, 20, 4)]
    public void TheCasinoStartsItsCountedClipBeforeTheLateAdvance(int state, byte action, byte slot, byte count)
    {
        (GameSimulation simulation, CreatureState creature) = Start(state);
        simulation.Tick();
        Assert.Equal(action, (byte)creature.IdleAction);
        Assert.Equal(slot, creature.ActionArtSlot);
        Assert.Equal(count, creature.ActionCount);
        Assert.Equal(1024, creature.ActionAnimationPhase);
        Assert.Equal(0, creature.ActionUntilTick);
        Assert.False(creature.LateChooserOwnsArt);
    }

    [Fact]
    public void AOnePlayFloorActionFinishesThroughModeZeroBeforeTheStateWait()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState);
        simulation.Run(4);
        Assert.Equal(CasinoStep.StandingState, creature.Dk2StateId);
        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
        simulation.Tick();
        Assert.Equal(1, creature.ActionCount);
        Assert.Equal(CasinoStep.StandingState, creature.Dk2StateId);
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(CasinoStep.ChoosingState, creature.Dk2StateId);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.Equal(1024, creature.ActionAnimationPhase);
    }

    [Theory]
    [InlineData(ActionAnimationFlags.Complete, 0, true, 0)]
    [InlineData(ActionAnimationFlags.Wrapped, 1, false, 1)]
    [InlineData(ActionAnimationFlags.Complete, 1, false, 255)]
    [InlineData(ActionAnimationFlags.Wrapped, 2, false, 1)]
    [InlineData(ActionAnimationFlags.Wrapped | ActionAnimationFlags.Loop, 4, false, 3)]
    [InlineData(ActionAnimationFlags.Complete | ActionAnimationFlags.Loop, 4, false, 3)]
    [InlineData(ActionAnimationFlags.None, 2, false, 2)]
    public void ModeZeroProcessesEveryCountBranchBeforeTheCasinoWait(ActionAnimationFlags flags, byte count,
        bool ended, byte remaining)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState);
        simulation.Tick();
        creature.ActionAnimationFlags = flags;
        creature.ActionCount = count;
        simulation.Tick();
        Assert.Equal(ended ? IdleActionId.None : IdleActionId.CasinoStand, creature.IdleAction);
        Assert.Equal(remaining, creature.ActionCount);
        Assert.Equal(ended ? CasinoStep.ChoosingState : CasinoStep.StandingState, creature.Dk2StateId);
        if (!ended && count == 2) { Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop)); }
    }

    [Fact]
    public void ZeroRateEndsBeforeConsumingCycleFlagsAndCount()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState, ordinaryArt: false);
        simulation.Tick();
        creature.ActionAnimationRate = 0;
        creature.ActionCount = 4;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped;
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(CasinoStep.ChoosingState, creature.Dk2StateId);
        Assert.Equal(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, creature.ActionAnimationFlags);
    }

    [Theory]
    [InlineData(ActionAnimationFlags.None, 800)]
    [InlineData(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, 800)]
    [InlineData(ActionAnimationFlags.Complete, 1024)]
    [InlineData(ActionAnimationFlags.Wrapped, 1024)]
    public void MatchingClipRetentionUsesTheNativeTerminalAndLoopTest(ActionAnimationFlags flags, int phase)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState);
        creature.ActionArtSlot = 20;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = flags;
        creature.LateChooserOwnsArt = true;
        simulation.Tick();
        Assert.Equal(phase, creature.ActionAnimationPhase);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        Assert.False(creature.LateChooserOwnsArt);
    }

    [Fact]
    public void ThreeRequestedPlaysDoNotAddLoopToARetainedNonloopingClip()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState);
        creature.ActionArtSlot = 20;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationPreviousPhase = 600;
        creature.ActionAnimationRate = 100;
        simulation.Tick();
        Assert.Equal(4, creature.ActionCount);
        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        Assert.Equal(800, creature.ActionAnimationPhase);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MissingRequestedArtUsesOnlyItsOneHopFallbackAndOtherwiseEndsNextPoll(bool fallback, bool staticArt)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState,
            missing: true, fallback: fallback, staticArt: staticArt);
        simulation.Tick();
        Assert.Equal(68, (byte)creature.IdleAction);
        Assert.Equal(20, creature.ActionArtSlot);
        Assert.Equal(fallback ? 1024 : 0, creature.ActionAnimationPhase);
        simulation.Tick();
        Assert.Equal(fallback ? CasinoStep.StandingState : CasinoStep.ChoosingState, creature.Dk2StateId);
    }

    [Fact]
    public void MissingOrdinaryArtStopsTheLateAdvanceWithoutStoppingTheAction()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState, ordinaryArt: false);
        simulation.Run(3);
        Assert.Equal(68, (byte)creature.IdleAction);
        Assert.Equal(0, creature.ActionAnimationPhase);
        Assert.Equal(2, creature.ActionCount);
    }

    [Fact]
    public void MissingTableArtStartsActionZeroAndReplacesThePreviousActionWithoutInstallingArt()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState, missing: true);
        creature.IdleAction = IdleActionId.CasinoStand;
        creature.ActionArtSlot = 20;
        creature.ActionAnimationPhase = 700;
        creature.ActionAnimationRate = 100;
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(4, creature.ActionCount);
        Assert.Equal(CasinoStep.PlayingState, creature.Dk2StateId);
        Assert.Equal(39, creature.ActionArtSlot);
    }

    [Fact]
    public void MovementAfterTheFirstWaitTurnEndsTheActionBeforePeriodicRequests()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState);
        simulation.Run(2);
        creature.PosX++;
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(CasinoStep.ChoosingState, creature.Dk2StateId);
        Assert.True(creature.HeldPlace.IsHeld);
        Assert.Equal(1000, creature.GoldHeld);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InstallationConsumesOneDrawAndRetainingTheClipConsumesNone(bool retained)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState, randomAction: true);
        uint initial = ((Dk2Lcg)simulation.Rng.Algorithm).Seed;
        if (retained)
        {
            creature.ActionArtSlot = 20;
            creature.ActionAnimationRate = 100;
            creature.ActionAnimationPhase = 700;
            creature.ActionAnimationPreviousPhase = 600;
        }
        simulation.Tick();
        Assert.Equal(retained ? initial : Dk2Lcg.Step(initial), ((Dk2Lcg)simulation.Rng.Algorithm).Seed);
    }

    [Fact]
    public void CompletionChoosesOrdinaryArtBeforeTheFollowingTurnsCasinoSelection()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState, randomStanding: true);
        uint initial = ((Dk2Lcg)simulation.Rng.Algorithm).Seed;
        simulation.Run(6);
        Assert.Equal(CasinoStep.ChoosingState, creature.Dk2StateId);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.Equal(Dk2Lcg.Step(initial), ((Dk2Lcg)simulation.Rng.Algorithm).Seed);
    }

    [Theory]
    [InlineData(15, 1024)]
    [InlineData(16, 0)]
    [InlineData(-1, 0)]
    public void TheCasinoUsesTheOrdinaryResourceGateAfterNativeVelocityQuantization(int velocity, int phase)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState);
        creature.Body.Vel = new Fixed16Vector(velocity, 0);
        simulation.Tick();
        Assert.Equal(68, (byte)creature.IdleAction);
        Assert.Equal(phase, creature.ActionAnimationPhase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovementOnAPeriodicBoundaryStopsBeforeBothRouletteDrawAndSound(bool moved)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.OnTheFloorState);
        simulation.Run(2);
        StatePlacement.Place(creature, CasinoStep.PlayingState);
        creature.StateEnteredTick = simulation.CurrentTick.Value - 32;
        creature.ActionAnimationRate = 100;
        ObjectState table = simulation.World.SpawnObject(simulation.Database, CasinoStep.RouletteTableObjectId,
            creature.OwnerPlayerId, simulation.World.TileIndex(creature.Tile));
        creature.CasinoObjectId = table.Id;
        if (moved) { creature.PosX++; }
        uint initial = ((Dk2Lcg)simulation.Rng.Algorithm).Seed;
        var sink = new BeginSoundSink(creature, (Dk2Lcg)simulation.Rng.Algorithm);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(moved ? CasinoStep.ChoosingState : CasinoStep.PlayingState, creature.Dk2StateId);
        Assert.Equal(moved ? initial : Dk2Lcg.Step(initial), ((Dk2Lcg)simulation.Rng.Algorithm).Seed);
        Assert.Equal(moved ? 0 : 1, sink.Requests);
        if (!moved)
        {
            Assert.Equal((ushort)ThingSoundEvent.Gambled, sink.Sound);
            Assert.Equal(Dk2Lcg.Step(initial), sink.SeedAtSound);
        }
    }

    [Theory]
    [InlineData(3U, false, 0xD1)]
    [InlineData(1U, false, 0xCA)]
    [InlineData(1U, true, 0xDE)]
    public void FreshTableBeginSoundsBeforeStoringTheNewActionAndCount(uint seed, bool stingy, ushort sound)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState,
            tableArts: true, stingy: stingy, seed: seed);
        var sink = new BeginSoundSink(creature);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(sound, sink.Sound);
        Assert.Equal(IdleActionId.None, sink.ActionAtSound);
        Assert.Equal(0, sink.CountAtSound);
        Assert.Equal(0, sink.PhaseAtSound);
        Assert.Equal(4, creature.ActionCount);
    }

    [Fact]
    public void AnEmptyActionRetainsItsPriorCountUntilTheNextBeginSound()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState,
            tableArts: true, seed: 1);
        creature.ActionCount = 4;
        var sink = new BeginSoundSink(creature);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(1, sink.Requests);
        Assert.Equal(4, sink.CountAtSound);
        Assert.Equal(IdleActionId.None, sink.ActionAtSound);
        Assert.Equal(4, creature.ActionCount);
    }

    [Fact]
    public void SnapshotResumeAndCreatureCopyKeepTheLiveCasinoClipAndItsCounter()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState);
        simulation.Run(2);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), simulation.Database,
            [new CreatureJobSystem()]);
        var copy = new CreatureState();
        copy.CopyFrom(creature);
        Assert.Equal(creature.IdleAction, copy.IdleAction);
        Assert.Equal(creature.ActionAnimationPhase, copy.ActionAnimationPhase);
        Assert.Equal(creature.ActionCount, copy.ActionCount);
        for (int i = 0; i < 20; i++)
        {
            Assert.Equal(simulation.StateHash(), restored.StateHash());
            simulation.Tick();
            restored.Tick();
        }
    }

    [Fact]
    public void PickupInterruptsTheCasinoActionBeforeTheHeldStateRuns()
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState, hand: true);
        simulation.Tick();
        Assert.Equal(IdleActionId.CasinoStand, creature.IdleAction);
        simulation.Tick(InputFrame.Of(new PickUpCreatureCommand(PlayerIds.FirstKeeper, creature.Id)));
        simulation.Run(2);
        Assert.True(creature.InHand);
        Assert.NotEqual(IdleActionId.CasinoStand, creature.IdleAction);
        Assert.False(creature.HeldPlace.IsHeld);
        Assert.Equal(HandRules.HeldState, creature.Dk2StateId);
    }

    [Theory]
    [InlineData(CasinoStep.AtTheTableState)]
    [InlineData(CasinoStep.OnTheFloorState)]
    public void ThePoorPurseHookReleasesTheRoomBeforeTheLiveActionContinuesItsLateAdvance(int state)
    {
        (GameSimulation simulation, CreatureState creature) = Start(state);
        simulation.Tick();
        creature.GoldHeld = CasinoRules.Stake(simulation.Database);
        creature.HookCountdown = 0;
        uint initial = ((Dk2Lcg)simulation.Rng.Algorithm).Seed;
        var sink = new ListEventSink();
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(JobType.None, creature.CurrentJob);
        Assert.False(creature.HeldPlace.IsHeld);
        Assert.Equal(IdleActionId.CasinoStand, creature.IdleAction);
        Assert.Equal(2048, creature.ActionAnimationPhase);
        Assert.Equal(CasinoRules.Stake(simulation.Database), creature.GoldHeld);
        Assert.Equal(initial, ((Dk2Lcg)simulation.Rng.Algorithm).Seed);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "gambled");
    }

    [Theory]
    [InlineData(600, 700, 0)]
    [InlineData(700, 700, 1)]
    [InlineData(700, 0, 1)]
    public void AKeptTableClipOnlySoundsWhenItsPhaseGuardAllows(int previousPhase, int phase, int requests)
    {
        (GameSimulation simulation, CreatureState creature) = Start(CasinoStep.AtTheTableState,
            tableArts: true, seed: 1);
        creature.ActionArtSlot = 8;
        creature.ActionAnimationPhase = phase;
        creature.ActionAnimationPreviousPhase = previousPhase;
        creature.ActionAnimationRate = 100;
        var sink = new BeginSoundSink(creature);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(requests, sink.Requests);
        if (requests != 0)
        {
            Assert.Equal((ushort)ThingSoundEvent.GoldReceived, sink.Sound);
            Assert.Equal(IdleActionId.None, sink.ActionAtSound);
            Assert.Equal(0, sink.CountAtSound);
            Assert.Equal(phase, sink.PhaseAtSound);
        }
        Assert.Equal(4, creature.ActionCount);
        Assert.Equal(phase + 100, creature.ActionAnimationPhase);
    }

    private sealed class BeginSoundSink : ISimulationEventSink
    {
        private readonly CreatureState _creature;
        private readonly Dk2Lcg? _rng;
        public BeginSoundSink(CreatureState creature, Dk2Lcg? rng = null)
        {
            _creature = creature;
            _rng = rng;
        }
        public ushort Sound { get; private set; }
        public uint SeedAtSound { get; private set; }
        public int Requests { get; private set; }
        public IdleActionId ActionAtSound { get; private set; }
        public byte CountAtSound { get; private set; }
        public int PhaseAtSound { get; private set; }
        public void Emit(in SimEvent simEvent)
        {
            if (simEvent.ThingSound is not { } sound) { return; }
            Sound = (ushort)sound.Event;
            Requests++;
            SeedAtSound = _rng?.Seed ?? 0;
            ActionAtSound = _creature.IdleAction;
            CountAtSound = _creature.ActionCount;
            PhaseAtSound = _creature.ActionAnimationPhase;
        }
    }

    private static (GameSimulation Simulation, CreatureState Creature) Start(int state, bool tableArts = false,
        bool stingy = false, uint seed = 42, bool ordinaryArt = true, bool missing = false, bool fallback = false,
        bool staticArt = false, bool randomAction = false, bool randomStanding = false, bool hand = false)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        var clip = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        slots[20] = missing ? default : clip;
        if (fallback) { slots[1] = clip; }
        if (staticArt) { slots[20] = new CreatureAnimationTiming { ResourceType = 5 }; }
        if (ordinaryArt) { slots[39] = clip; }
        if (tableArts) { slots[8] = clip; slots[9] = clip; slots[14] = clip; }
        if (randomAction) { slots[20] = clip with { Flags = RandomInstallFlag }; }
        if (randomStanding) { slots[39] = clip with { Flags = RandomInstallFlag }; }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = 60, ArtSlots = slots };
        GameDatabase database = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var tile = new TilePos(3, 3);
        RoomRules.Place(database, ref world.Tile(tile), database.Room(RoomTypeId.Casino), PlayerIds.FirstKeeper);
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, tile);
        creature.CurrentJob = JobType.Drink;
        StatePlacement.As(creature, CreatureActivity.AtWork);
        StatePlacement.Place(creature, state);
        creature.StateEnteredTick = -1;
        creature.HeldPlace = new RoomPlace(tile.Y * world.Width + tile.X, RoomCapacityRules.Units);
        creature.GoldHeld = 1000;
        creature.HookCountdown = 1000;
        ObjectState lever = world.SpawnObject(database, AutoFurnitureRules.CasinoLeverObjectId, PlayerIds.FirstKeeper,
            tile.Y * world.Width + tile.X);
        lever.Setting = stingy ? CasinoRules.Stingy : CasinoRules.Generous;
        var rng = new Dk2Lcg(seed);
        ISimulationSystem[] systems = hand ? [new HandSystem(), new CreatureJobSystem()] : [new CreatureJobSystem()];
        var simulation = new GameSimulation(database, world, new SimRandom(rng), systems);
        rng.Reseed(seed);
        return (simulation, creature);
    }
}
