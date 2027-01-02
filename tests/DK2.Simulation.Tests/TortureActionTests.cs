// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class TortureActionTests
{
    private static (GameDatabase Database, WorldState World, CreatureState Creature, ObjectState Device) Setup(
        byte deviceType, bool art = true, bool alternateNamed = false)
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[17] = new CreatureAnimationTiming { ResourceType = art ? (byte)6 : (byte)0, Flags = CreatureAnimationFlags.Present,
            FrameCount = 2, FramesPerSecond = 20 };
        slots[25] = slots[17];
        // Walk art, which every shipped creature has: the chooser's ordinary-art gate passes (0x0048C349).
        slots[1] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        var database = new GameDatabase(source.Terrain.Values, source.Rooms.Values,
            source.Creatures.Values.Select(c => c with { ArtSlots = slots, Flags = c.Flags | CreatureFlags.CanBeElectrocuted,
                TortureChairAlternateArtName = alternateNamed ? "test-chair" : "" }),
            source.Variables, objects: source.Objects.Values.Select(o => o.ObjectId is TortureRules.WheelObjectId or TortureRules.ElectricChairObjectId
                    or TortureRules.CoalsTroughObjectId or TortureRules.WaterTroughObjectId ? o with { SoundCategory = "OBJECT_TORTURE" } : o), keeperSpells: source.KeeperSpells.Values,
            shots: source.Shots.Values, doors: source.Doors.Values, traps: source.Traps.Values,
            creatureSpells: source.CreatureSpells.Values, effects: source.Effects.Values, effectElements: source.EffectElements.Values);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [(byte)3, (byte)4]);
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 4; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.TortureChamber), 3);
            }
        }
        ObjectState device = world.SpawnObject(database, deviceType, 3, (3 * world.Width) + 3);
        device.AutoPlaced = true;
        CreatureState creature = world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId, 4, new TilePos(3, 3));
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, database), creature, new PlayerId(3), world.TilePosition(device.TileIndex)));
        return (database, world, creature, device);
    }

    [Theory]
    [InlineData(8, 36, 17)]
    [InlineData(61, 37, 25)]
    public void DeviceStateStartsAndRetainsItsCallbackActionAfterTheClipEnds(byte deviceType, int action, byte slot)
    {
        (GameDatabase database, WorldState world, CreatureState creature, _) = Setup(deviceType);
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new TortureSystem()]);
        simulation.Tick();
        Assert.Equal(action, CreatureCurrentAction.IndexOf(creature, database.CreatureById(creature.CreatureTypeId), simulation.CurrentTick));
        Assert.Equal(slot, creature.ActionArtSlot);
        simulation.Run(8);
        Assert.Equal(action, CreatureCurrentAction.IndexOf(creature, database.CreatureById(creature.CreatureTypeId), simulation.CurrentTick));
        Assert.Equal(0, creature.ActionCount);
    }

    [Theory]
    [InlineData(36)]
    [InlineData(37)]
    public void CallbackRunsInTheCommonDispatcherAfterLeavingTheTortureState(byte action)
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(8);
        creature.Dk2StateId = 1;
        creature.IdleAction = (IdleActionId)action;
        creature.ActionAnimationFlags = ActionAnimationFlags.Complete;
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.Tick();
        Assert.Equal((IdleActionId)action, creature.IdleAction);
        Assert.Equal(30, device.ProcessState);
        world.RemoveObject(device.Id);
        simulation.Tick();
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(ActionAnimationFlags.Complete, creature.ActionAnimationFlags);
    }

    [Fact]
    public void ChairPulseDrawsOnceAtAgeZeroAndResetsHalfwayThroughTheCycle()
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(61);
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new TortureSystem()]);
        simulation.Tick();
        var expectedRandom = SimRandom.Restore(simulation.Rng.SaveState());
        byte expectedVariant = (byte)expectedRandom.NextInt(6);
        simulation.Tick();
        Assert.True(device.TortureChairPulse);
        Assert.Equal(expectedVariant, creature.TortureVisualVariant);
        Assert.Equal(expectedRandom.SaveState(), simulation.Rng.SaveState());
        simulation.Run(11);
        Assert.True(device.TortureChairPulse);
        Assert.Equal(expectedRandom.SaveState(), simulation.Rng.SaveState());
        simulation.Tick();
        Assert.False(device.TortureChairPulse);
        Assert.Equal(byte.MaxValue, creature.TortureVisualVariant);
        simulation.Run(11);
        Assert.False(device.TortureChairPulse);
        simulation.Tick();
        Assert.True(device.TortureChairPulse);
        expectedRandom.NextInt(6);
        Assert.Equal(expectedRandom.SaveState(), simulation.Rng.SaveState());
    }

    [Fact]
    public void MissingArtSkipsDeviceMaintenanceButStillTakesTheCategoryDamage()
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(8, art: false);
        creature.HookCountdown = 0;
        int health = creature.Health;
        world.RemoveObject(device.Id);
        var simulation = new GameSimulation(database, world, 1, [new TortureSystem()]);
        simulation.Tick();
        Assert.True(creature.Health < health);
        Assert.True(TortureRules.IsBeingTortured(creature));
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    [Fact]
    public void DefaultHostAdvancesTheDeviceActionOnTheBeginTurn()
    {
        (GameDatabase database, WorldState world, CreatureState creature, _) = Setup(8);
        var simulation = new GameSimulation(database, world, 1, SimulationSystems.Default());
        simulation.Tick();
        Assert.Equal(IdleActionId.TortureWheel, creature.IdleAction);
        Assert.True(creature.ActionAnimationPhase > 0);
    }

    [Theory]
    [InlineData(0, 6, false)]
    [InlineData(1, 1, true)]
    [InlineData(2, 1, false)]
    public void ChairSoundUsesExactOneWhileNamedVariantSelectionUsesAnyNonzeroGate(uint gate, int bound, bool sound)
    {
        (GameDatabase database, WorldState world, CreatureState creature, _) = Setup(61, alternateNamed: true);
        world.TortureDetails = gate;
        var sink = new ListEventSink();
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 2, [new TortureSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        var expectedRandom = SimRandom.Restore(simulation.Rng.SaveState());
        Assert.NotEqual(0, SimRandom.Restore(simulation.Rng.SaveState()).NextInt(6));
        byte variant = (byte)expectedRandom.NextInt(bound);
        simulation.Tick();
        Assert.Equal(variant, creature.TortureVisualVariant);
        Assert.Equal(expectedRandom.SaveState(), simulation.Rng.SaveState());
        Assert.Equal(sound ? 1 : 0, sink.Events.Count(e => e.ThingSound?.Event == ThingSoundEvent.TortureChairPain));
        Assert.Equal(sound ? 1 : 0, sink.Events.Count(e => e.ThingSound?.Event == ThingSoundEvent.TortureDevice));
        if (sound)
        {
            // 0x00499634 the device's 0xFB, then 0x0049965D the victim's 0x156.
            List<SimEvent> events = [.. sink.Events];
            Assert.True(events.FindIndex(e => e.ThingSound?.Event == ThingSoundEvent.TortureDevice)
                < events.FindIndex(e => e.ThingSound?.Event == ThingSoundEvent.TortureChairPain));
        }
    }

    [Theory]
    [InlineData(0u, 0)]
    [InlineData(1u, 1)]
    public void AFloorWheelReArmsItsSpinAndCriesOnlyWithTheGateAtOne(uint gate, int cries)
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(8);
        world.TortureDetails = gate;
        creature.Dk2StateId = 1;
        creature.IdleAction = IdleActionId.TortureWheel;
        var sink = new ListEventSink();
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        Assert.Equal(30, device.ProcessState);
        Assert.Equal(0, device.ProcessAgeTicks);
        Assert.Equal(cries, sink.Events.Count(e => e.ThingSound?.Event == ThingSoundEvent.TorturePain));
    }

    /// <summary>The message goes to the victim's keeper only while it stands on another keeper's tile (0x00499384).</summary>
    [Fact]
    public void AVictimOnItsOwnKeepersTilePostsNoTortureMessage()
    {
        (GameDatabase database, WorldState world, CreatureState creature, _) = Setup(8);
        world.Tile(creature.Tile).OwnerPlayerId = creature.OwnerPlayerId;
        creature.Dk2StateId = 1;
        creature.IdleAction = IdleActionId.TortureWheel;
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.Run(3);
        Assert.Equal(IdleActionId.TortureWheel, creature.IdleAction);
        Assert.DoesNotContain(world.Messages.Entries, message => message.Kind == PlayerMessageKind.CreatureBeingTorturedAway);
    }

    [Fact]
    public void AnActiveChairResumesItsPulseAcrossSaveAndWorldCopy()
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(61);
        world.TortureDetails = 2;
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new TortureSystem()]);
        simulation.Run(7);
        ulong hash = simulation.StateHash();
        creature.TortureActionStartedTick = new GameTick(1);
        Assert.NotEqual(hash, simulation.StateHash());
        creature.TortureActionStartedTick = GameTick.Zero;
        hash = simulation.StateHash();
        creature.TortureVisualVariant = 5;
        Assert.NotEqual(hash, simulation.StateHash());
        hash = simulation.StateHash();
        device.TortureChairPulse = false;
        Assert.NotEqual(hash, simulation.StateHash());
        device.TortureChairPulse = true;
        hash = simulation.StateHash();
        world.TortureDetails = 1;
        Assert.NotEqual(hash, simulation.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, [new TortureSystem()]);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
        var copied = WorldState.CopyOf(world);
        Assert.Equal((creature.TortureActionStartedTick, creature.TortureVisualVariant, device.TortureChairPulse, world.TortureDetails),
            (copied.CreatureById(creature.Id)!.TortureActionStartedTick, copied.CreatureById(creature.Id)!.TortureVisualVariant,
                copied.ObjectById(device.Id)!.TortureChairPulse, copied.TortureDetails));
        for (int i = 0; i < 125; i++)
        {
            simulation.Tick();
            restored.Tick();
            Assert.Equal(simulation.StateHash(), restored.StateHash());
        }
    }

    [Fact]
    public void RestrappingKeepsTheIndependentLoopingArtAndRestartsOnlyTheActionAge()
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(8);
        var simulation = new GameSimulation(database, world, 1, [new TortureSystem(), new RestrappingSystem(creature)]);
        simulation.Tick();
        creature.ActionAnimationPhase = 500;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped;
        simulation.Tick();
        Assert.Equal(IdleActionId.TortureWheel, creature.IdleAction);
        Assert.Equal(new GameTick(1), creature.TortureActionStartedTick);
        Assert.Equal(600, creature.ActionAnimationPhase);
        Assert.Equal(ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped, creature.ActionAnimationFlags);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExistingCallbackRunsBeforeLethalCategoryDamage(bool defaultHost)
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(61);
        device.AutoPlaced = false;
        world.TortureDetails = 1;
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 1,
            defaultHost ? SimulationSystems.Default() : [new TortureSystem()]);
        simulation.ObserveWith(sink);
        simulation.Tick();
        creature.Health = 1;
        creature.HookCountdown = 0;
        simulation.Tick();
        int sound = sink.Events.ToList().FindIndex(e => e.ThingSound?.Event == ThingSoundEvent.TortureChairPain);
        int death = sink.Events.ToList().FindIndex(e => e.Kind == "tortured_to_death");
        Assert.True(sound >= 0 && death > sound);
    }

    [Fact]
    public void LeavingTheChairClearsItsPulseButRetainsTheLastVisualVariantAndAction()
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(61);
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new TortureSystem()]);
        simulation.Run(2);
        byte variant = creature.TortureVisualVariant;
        Assert.True(device.TortureChairPulse);
        TortureRules.Unstrap(new StateHookContext(world, database), creature);
        Assert.False(device.TortureChairPulse);
        Assert.Equal(variant, creature.TortureVisualVariant);
        Assert.Equal(IdleActionId.TortureChair, creature.IdleAction);
    }

    [Fact]
    public void LethalCategoryDamageDoesNotBeginANewDeviceAction()
    {
        (GameDatabase database, WorldState world, CreatureState creature, _) = Setup(61);
        creature.Health = 1;
        creature.HookCountdown = 0;
        var simulation = new GameSimulation(database, world, 1, [new TortureSystem()]);
        simulation.Tick();
        Assert.Equal(0, creature.ActionArtSlot);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    [Fact]
    public void ExecutionHookBeginBeforeTheCreatureSweepDoesNotRunItsCallbackUntilTheNextTurn()
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(8);
        device.TileIndex++;
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1,
            [new BeginBeforeCreatureSweepSystem(creature, device), new CreatureExperienceSystem()]);
        simulation.Tick();
        Assert.Equal(IdleActionId.TortureWheel, creature.IdleAction);
        Assert.DoesNotContain(world.Messages.Entries, message => message.Kind == PlayerMessageKind.CreatureBeingTorturedAway);
        simulation.Tick();
        Assert.Single(world.Messages.Entries, message => message.Kind == PlayerMessageKind.CreatureBeingTorturedAway);
    }

    /// <summary>A device found in the room but on another tile than the victim's still posts the message, then takes
    /// the stop tail (0x00499391 <c>CMP EBP,EDI</c>). Out of the torture state, nothing begins the action again.</summary>
    [Fact]
    public void ADeviceOnAnotherTileStopsTheActionAfterTheMessage()
    {
        (GameDatabase database, WorldState world, CreatureState creature, ObjectState device) = Setup(8);
        device.TileIndex++;
        creature.Dk2StateId = 1;
        creature.IdleAction = IdleActionId.TortureWheel;
        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(database, world, 1, [new CreatureExperienceSystem()]);
        simulation.Tick();
        Assert.Single(world.Messages.Entries, message => message.Kind == PlayerMessageKind.CreatureBeingTorturedAway);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
    }

    private sealed class BeginBeforeCreatureSweepSystem : ISimulationSystem
    {
        private readonly CreatureState _creature;
        private readonly ObjectState _device;

        public BeginBeforeCreatureSweepSystem(CreatureState creature, ObjectState device)
        {
            _creature = creature;
            _device = device;
        }

        public string Name
        {
            get
            {
                return nameof(BeginBeforeCreatureSweepSystem);
            }
        }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value == 0)
            {
                Assert.True(TortureTestSetup.Strap(context.Hooks, _creature, new PlayerId(3),
                    context.World.TilePosition(_device.TileIndex)));
            }
        }
    }

    private sealed class RestrappingSystem : ISimulationSystem
    {
        private readonly CreatureState _creature;
        public RestrappingSystem(CreatureState creature)
        {
            _creature = creature;
        }

        public string Name
        {
            get
            {
                return nameof(RestrappingSystem);
            }
        }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value == 1)
            {
                int tileIndex = (_creature.Tile.Y * context.World.Width) + _creature.Tile.X;
                TortureRules.Restrap(context.Hooks, _creature, tileIndex);
            }
        }
    }
}
