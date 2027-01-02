// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A captive on a torture device (ADR-0193): strapped on through 120, 130 and 131, hurt
/// every fifth turn by the category 15 hook, and turned to its jailer's side once it has served
/// its level-scaled <c>TortureTimeToConvert</c>.</summary>
public class TortureTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte GoblinId = 7;

    private static readonly TilePos Cell = new TilePos(3, 3);
    private static readonly TilePos Wheel = new TilePos(8, 3);
    private static readonly TilePos ChamberFloor = new TilePos(7, 2);

    private static GameDatabase Db
    {
        get
        {
            GameDatabase source = Dk2TerrainFixture.Database();
            return new GameDatabase(source.Terrain.Values, source.Rooms.Values,
                source.Creatures.Values.Select(c => c with
                {
                    ArtSlots = Enumerable.Range(0, CreatureDef.ArtSlotCount).Select(slot => slot == 17
                        ? new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 }
                        : c.ArtSlot(slot)).ToArray(),
                }), source.Variables, objects: source.Objects.Values.Select(o => o.ObjectId is TortureRules.WheelObjectId or TortureRules.ElectricChairObjectId
                    or TortureRules.CoalsTroughObjectId or TortureRules.WaterTroughObjectId ? o with { SoundCategory = "OBJECT_TORTURE" } : o),
                keeperSpells: source.KeeperSpells.Values, shots: source.Shots.Values,
                doors: source.Doors.Values, traps: source.Traps.Values, creatureSpells: source.CreatureSpells.Values,
                effects: source.Effects.Values, effectElements: source.EffectElements.Values);
        }
    }

    /// <summary>A 3x3 prison at (2..4, 2..4) and a 3x3 Torture Chamber at (7..9, 2..4) with a
    /// wheel in its middle, on paved ground the keeper owns.</summary>
    private static WorldState World(GameDatabase db, params byte[] more)
    {
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper, .. more]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
        {
            ref TileState tile = ref world.Tile(x, y);
            tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
            tile.OwnerPlayerId = Keeper;
        }
        }

        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 4; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), Keeper);
            }

            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.TortureChamber), Keeper);
            }
        }

        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, Wheel)).AutoPlaced = true;
        return world;
    }

    private static GameSimulation Simulation(
        GameDatabase db, WorldState world, ListEventSink? sink = null, TriggerTree? triggers = null)
    {
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, seed: 42,
        [
            new HandSystem(),
            new CreatureMovementSystem(),
            new PrisonSystem(),
            new TortureSystem(),
        ], triggers);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    private static int Index(WorldState world, TilePos at)
    {
        return (at.Y * world.Width) + at.X;
    }

    private static CreatureState Captive(GameDatabase db, WorldState world)
    {
        CreatureState captive = world.SpawnCreature(db, GoblinId, Rival, Cell);
        // Freshly knocked out, as an imp's prisoner is (Q726).
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), captive));
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, Index(world, Cell)));
        return captive;
    }

    private static void Carry(GameSimulation sim, CreatureState creature, TilePos to)
    {
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, creature.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, to)));
        sim.Tick();
        sim.Tick();
    }

    private static GameDatabase ChairDatabase(bool canBeElectrocuted, bool hasStrapArt)
    {
        GameDatabase source = Db;
        return new GameDatabase(source.Terrain.Values, source.Rooms.Values,
            source.Creatures.Values.Select(c => c.CreatureId == GoblinId ? c with
            {
                Flags = canBeElectrocuted ? c.Flags | CreatureFlags.CanBeElectrocuted : c.Flags & ~CreatureFlags.CanBeElectrocuted,
                ArtSlots = Enumerable.Range(0, CreatureDef.ArtSlotCount)
                    .Select(slot => slot == 17 && !hasStrapArt ? new CreatureAnimationTiming() : c.ArtSlot(slot)).ToArray(),
            } : c), source.Variables, objects: source.Objects.Values, keeperSpells: source.KeeperSpells.Values,
            shots: source.Shots.Values, doors: source.Doors.Values, traps: source.Traps.Values,
            creatureSpells: source.CreatureSpells.Values, effects: source.Effects.Values, effectElements: source.EffectElements.Values);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AFloorChairRunsItsArmOnTheOneThirtyHandlerTurn(bool canBeElectrocuted, bool hasStrapArt)
    {
        GameDatabase db = ChairDatabase(canBeElectrocuted, hasStrapArt);
        WorldState world = World(db);
        world.RemoveObject(world.Objects.Single(o => o.TileIndex == Index(world, Wheel)).Id);
        world.SpawnObject(db, TortureRules.ElectricChairObjectId, Keeper, Index(world, Wheel)).AutoPlaced = true;
        CreatureState victim = Captive(db, world);
        victim.TriggerId = EventCounterTree.Root;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, EventCounterTree.For(CreatureTriggerEvent.Tortured));

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, victim.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Wheel)));
        sim.Tick();
        Assert.Equal(TortureRules.StrappingState, victim.Dk2StateId);
        int healthBeforeStrap = victim.Health;
        Assert.True(healthBeforeStrap > 0);
        Assert.Equal(0, world.Triggers.Read(EventCounterTree.CountFlag));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "electrocuted_unfit");
        victim.Heading = 700;

        sim.Tick();

        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));
        if (canBeElectrocuted)
        {
            Assert.Equal(TortureRules.TorturedState, victim.Dk2StateId);
            Assert.Equal(healthBeforeStrap, victim.Health);
            Assert.Equal(0, victim.Heading);
            Assert.Equal((CreatureState.CentreOf(Wheel.X), CreatureState.CentreOf(Wheel.Y)), (victim.PosX, victim.PosY));
            Assert.DoesNotContain(sink.Events, e => e.Kind == "electrocuted_unfit");
        }
        else
        {
            Assert.Equal(0, victim.Health);
            Assert.True(CreatureDeathRules.IsCorpse(victim));
            Assert.False(victim.HeldPlace.IsHeld);
            Assert.False(PrisonRules.HasKeeperBinding(victim));
            Assert.Single(sink.Events, e => e.Kind == "electrocuted_unfit");
            sim.Tick();
            Assert.Single(sink.Events, e => e.Kind == "electrocuted_unfit");
        }
    }

    [Theory]
    [InlineData(JobType.None)]
    [InlineData(JobType.Torture)]
    public void AVictimWaitingInOneThirtyIdlesWhenItsDeviceDisappears(JobType job)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState victim = world.SpawnCreature(db, GoblinId, Keeper, Cell);
        victim.TriggerId = EventCounterTree.Root;
        GameSimulation sim = Simulation(db, world, triggers: EventCounterTree.For(CreatureTriggerEvent.Tortured));
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, victim.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Wheel)));
        sim.Tick();
        Assert.Equal(TortureRules.StrappingState, victim.Dk2StateId);
        victim.CurrentJob = job;
        world.RemoveObject(world.Objects.Single(o => o.TileIndex == Index(world, Wheel)).Id);

        sim.Tick();

        Assert.Equal(CreatureStateMachine.Idle, victim.Dk2StateId);
        Assert.Equal(JobType.None, victim.CurrentJob);
        Assert.False(victim.HeldPlace.IsHeld);
        Assert.Equal(0, world.Triggers.Read(EventCounterTree.CountFlag));
        Assert.Equal(IdleActionId.None, victim.IdleAction);
        Assert.True(victim.Health > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADroppedVictimWaitsInOneThirtyUntilTheNextTurn(bool ownCreature)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, RimWheel)).AutoPlaced = true;
        CreatureState victim = ownCreature
            ? world.SpawnCreature(db, GoblinId, Keeper, Cell)
            : Captive(db, world);
        victim.TriggerId = EventCounterTree.Root;
        GameSimulation sim = Simulation(db, world, triggers: EventCounterTree.For(CreatureTriggerEvent.Tortured));

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, victim.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, RimWheel)));
        sim.Tick();

        Assert.Equal(TortureRules.StrappingState, victim.Dk2StateId);
        Assert.Equal(0, world.Triggers.Read(EventCounterTree.CountFlag));
        Assert.Equal(0, victim.TortureRoll);
        Assert.Equal(IdleActionId.None, victim.IdleAction);

        sim.Tick();

        Assert.Equal(TortureRules.TorturedState, victim.Dk2StateId);
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));
        Assert.Equal(0x800 - 6, victim.TortureRoll);
        Assert.Equal(IdleActionId.TortureWheel, victim.IdleAction);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlacedVictimWaitsInOneThirtyUntilTheNextTurn(bool ownCreature)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState victim = world.SpawnCreature(db, GoblinId, ownCreature ? Keeper : Rival, Wheel);
        victim.Flags |= LevelPlacedCreatureRules.PlacedAsDropped;
        victim.Dk2StateId = DropLandingRules.LandingState;
        victim.TriggerId = EventCounterTree.Root;
        var sim = new GameSimulation(db, world, seed: 42,
            [new LevelPlacedCreatureSystem(), new TortureSystem()], EventCounterTree.For(CreatureTriggerEvent.Tortured));

        sim.Tick();

        Assert.Equal(TortureRules.StrappingState, victim.Dk2StateId);
        Assert.Equal(0, world.Triggers.Read(EventCounterTree.CountFlag));

        sim.Tick();

        Assert.Equal(TortureRules.TorturedState, victim.Dk2StateId);
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));
    }

    [Fact]
    public void ARestrappedVictimWaitsInOneThirtyBeforeFiringTorturedAgain()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, RimWheel)).AutoPlaced = true;
        CreatureState victim = Captive(db, world);
        victim.TriggerId = EventCounterTree.Root;
        GameSimulation sim = Simulation(db, world, triggers: EventCounterTree.For(CreatureTriggerEvent.Tortured));
        Carry(sim, victim, Wheel);
        sim.Run(2);
        Assert.Equal(TortureRules.TorturedState, victim.Dk2StateId);
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));

        world.RemoveObject(world.Objects.Single(o => o.TileIndex == Index(world, Wheel)).Id);
        sim.Tick();

        Assert.Equal(TortureRules.StrappingState, victim.Dk2StateId);
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));

        sim.Tick();

        Assert.Equal(TortureRules.TorturedState, victim.Dk2StateId);
        Assert.Equal(2, world.Triggers.Read(EventCounterTree.CountFlag));
    }

    [Fact]
    public void ASavedPendingStrapRunsOnTheNextTurnAfterLoading()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState victim = Captive(db, world);
        GameSimulation original = Simulation(db, world);
        original.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, victim.Id)));
        original.Tick(InputFrame.Of(new DropCommand(Keeper, Wheel)));
        original.Tick();
        Assert.Equal(TortureRules.StrappingState, victim.Dk2StateId);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), db,
            [new HandSystem(), new CreatureMovementSystem(), new PrisonSystem(), new TortureSystem()]);
        CreatureState back = restored.World.CreatureById(victim.Id)!;
        Assert.Equal(TortureRules.StrappingState, back.Dk2StateId);

        for (int tick = 0; tick < 10; tick++)
        {
            original.Tick();
            restored.Tick();
            Assert.Equal(TortureRules.TorturedState, back.Dk2StateId);
            Assert.Equal(original.StateHash(), restored.StateHash());
        }
    }

    [Theory]
    [InlineData(false, 107)]
    [InlineData(true, 100)]
    public void TheRestrapWheelStepUsesTheDevicesFloorSlotAndTheFormerCellsRate(bool floorDevice, int expectedRoll)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, RimWheel)).AutoPlaced = true;
        TilePos deviceTile = floorDevice ? Wheel : RimWheel;
        TilePos stoodTile = floorDevice ? RimWheel : Wheel;
        RoomInstance chamber = RoomIndex.RoomAt(world, db, Index(world, deviceTile))!;
        Assert.Equal(floorDevice, AutoFurnitureRules.IsFloorSlot(world, chamber, Index(world, deviceTile)));
        Assert.Equal(!floorDevice, AutoFurnitureRules.IsFloorSlot(world, chamber, Index(world, stoodTile)));
        CreatureState victim = world.SpawnCreature(db, GoblinId, Rival, stoodTile);
        victim.TortureRoll = 100;

        TortureRules.Restrap(new StateHookContext(world, db), victim, Index(world, deviceTile));

        // A wall device steps from (8,3): x+y=11 gives +7. A floor device adds no step.
        Assert.Equal(expectedRoll, victim.TortureRoll);
        Assert.Equal(TortureRules.StrappingState, victim.Dk2StateId);
        Assert.Equal(deviceTile, victim.Tile);
    }

    [Fact]
    public void ACaptiveDroppedOnTheWheelIsStrappedToItAndStaysItsJailersCaptive()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Carry(sim, captive, Wheel);

        Assert.True(TortureRules.IsBeingTortured(captive));
        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.Equal(Wheel, captive.Tile);
        Assert.Contains(sink.Events, e => e.Kind == "captive_strapped");
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void AHandDroppedCaptiveTakesItsFirstActOnTheThirdTurnAfterTheStrap()
    {
        // Control for Q2063's admission change, unchanged in this isolated host: the default
        // HandSystem lands the captive into 130 before the category sweep, so the entry turn
        // already counts the seed down and the first act is three turns after the strap (four
        // from entry) - a 130 without the Torture job that 130 already admits.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, captive.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Wheel)));

        int entered130 = -1, strapped = -1;
        for (int t = 0; t < 40 * SimulationTiming.TicksPerSecond && strapped < 0; t++)
        {
            int before = captive.Dk2StateId;
            sim.Tick();
            if (entered130 < 0 && before != TortureRules.StrappingState && captive.Dk2StateId == TortureRules.StrappingState)
            {
                entered130 = (int)sim.CurrentTick.Value - 1;
            }
            if (before == TortureRules.StrappingState && captive.Dk2StateId == TortureRules.TorturedState)
            {
                strapped = (int)sim.CurrentTick.Value - 1;
            }
        }

        Assert.True(entered130 >= 0 && strapped == entered130 + 1);
        for (int t = 0; t < 30 && !sink.Events.Any(e => e.Kind == "tortured"); t++)
        {
            sim.Tick();
        }

        // Three turns after the strap (the entry turn and the 130 turn each counted the seed
        // down), the act fires when the hook reads zero.
        SimEvent act = Assert.Single(sink.Events, e => e.Kind == "tortured");
        Assert.Equal(strapped + CreatureStateMachine.HookCountdownSeed - 1, act.Tick.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void LiftingACaptiveOffTheWheelKeepsItCaptiveUntilReturnedToPrison(int phase)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        Carry(sim, captive, Wheel);
        while (sim.CurrentTick.Value % SimulationTiming.TicksPerSecond != phase)
        {
            sim.Tick();
        }

        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, captive.Id)));
        sim.Tick();
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        Assert.False(CarryRules.IsCarryable(captive));
        sim.Tick();
        Assert.True(captive.InHand);
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Cell)));
        sim.Tick();

        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.True(PrisonRules.IsImprisoned(captive));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "prisoner_freed");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AVoluntarilyStrappedMistressKeepsHerNeedsAndMoodChoosersOffTheDevice(int mood)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureDef definition = db.CreatureById(Dk2TerrainFixture.MistressCreatureId);
        CreatureState mistress = world.SpawnCreature(db, definition.CreatureId, Keeper, Wheel);
        Assert.True(TortureRules.TryStrapAtCurrentDevice(new StateHookContext(world, db), mistress));
        Assert.Equal(Keeper, mistress.PrisonOwnerPlayerId);   // 0x004842C3, own creatures too
        mistress.HungerNeed = EatingRules.HungerFill(db, definition, mistress.Level);
        mistress.WageOwed = 100;
        mistress.Anger.Lair = mood switch
        {
            1 => CreatureAngerRules.UnhappyAt(definition),
            2 => CreatureAngerRules.Ceiling + 1,
            _ => 0,
        };
        CreatureAnger before = mistress.Anger;
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Room, (int)RoomTypeId.Hatchery, RoomNeedRules.Available));
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Room, (int)RoomTypeId.Lair, RoomNeedRules.Available));
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, 42,
            [new CreatureAngerSystem(), new CreatureJobSystem(), new TortureSystem()]);
        sim.ObserveWith(sink);

        sim.Run(100);

        Assert.Equal(before, mistress.Anger);
        Assert.Equal((0L, 0L, 0L),
            (mistress.LastHappyChoiceTick, mistress.LastUnhappyChoiceTick, mistress.LastAngryChoiceTick));
        Assert.Equal((Keeper, TortureRules.TorturedState), (mistress.OwnerPlayerId, mistress.Dk2StateId));
        Assert.DoesNotContain(sink.Events, e => e.Kind is "creature_angry" or "creature_rebelling" or "job_chosen");
    }

    [Fact]
    public void AnImpLeavesALivingCaptiveOnTheWheel()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 1000;
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, ChamberFloor);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 42,
        [new CreatureMovementSystem(), new ImpTaskSystem(), new PrisonSystem(), new TortureSystem()]);
        sim.ObserveWith(sink);

        sim.Run(20);

        Assert.True(captive.Health > 0);
        Assert.True(TortureRules.IsBeingTortured(captive));
        Assert.Equal(Wheel, captive.Tile);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        Assert.Equal(-1, captive.CarriedByCreatureId);
        Assert.Equal(-1, imp.CarriedCreatureId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "body_claimed");
    }

    [Fact]
    public void ADeathOnTheWheelLeavesACorpseRatherThanACasualtyForPrison()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 10;
        var sim = new GameSimulation(db, world, seed: 42,
        [new TortureSystem(), new CollapseSystem(), new CreatureHealthSystem()]);

        sim.Run(4);
        Assert.True(TortureRules.IsBeingTortured(captive));
        sim.Tick();

        Assert.True(CreatureDeathRules.IsCorpse(captive));
        Assert.False(CreatureDeathRules.IsDying(captive));
        Assert.False(PrisonRules.IsImprisoned(captive));
        Assert.True(CarryRules.IsCarryable(captive));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void ATorturedVampireReincarnatesWhenEligibleOtherwiseLeavesNoBody(int level, bool graveyard)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        if (graveyard)
        {
            for (int y = 6; y <= 8; y++)
            {
                for (int x = 7; x <= 9; x++)
                {
                    RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Graveyard), Rival);
                }
            }
        }

        CreatureState vampire = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Rival, Wheel);
        vampire.Level = level;
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), vampire, Keeper, Wheel));
        vampire.Health = 10;
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 42, [new TortureSystem(), new CollapseSystem()]);
        sim.ObserveWith(sink);

        sim.Run(5);

        if (level > 1 && graveyard)
        {
            Assert.Same(vampire, world.CreatureById(vampire.Id));
            Assert.True(vampire.Health > 0);
            Assert.Equal(level - 1, vampire.Level);
            Assert.DoesNotContain(sink.Events, e => e.Kind is "information" or "tortured_to_death");
        }
        else
        {
            Assert.Null(world.CreatureById(vampire.Id));
            Assert.Contains(sink.Events, e => e.Kind == "tortured_to_death");
        }
    }

    [Fact]
    public void ACaptiveDroppedOnTheChamberFloorOffTheDeviceGoesFree()
    {
        // 130 wants the device on the creature's own tile; elsewhere it fails to idle.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        GameSimulation sim = Simulation(db, world);

        Carry(sim, captive, ChamberFloor);

        Assert.False(TortureRules.IsBeingTortured(captive));
        // Stunned with the jailer's word kept; 255's end clears it (0x004811E5, ADR-0616).
        Assert.Equal(255, captive.Dk2StateId);
        Assert.True(PrisonRules.IsImprisoned(captive));
        var status = new GameSimulation(db, world, 1, [new CreatureStatusSystem()]);
        while (captive.Dk2StateId == 255)
        {
            status.Tick();
        }

        Assert.False(PrisonRules.IsImprisoned(captive));
    }

    [Fact]
    public void TheWheelHurtsItsCaptiveTenEveryFifthTurnAndItsMoodIsLeftAlone()
    {
        // TortureHpChange -10 through the health routine, on turns 4, 9, 14 ... from the strap
        // (Q424). The mood applies only to a creature in its own keeper's chamber.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 1000;
        GameSimulation sim = Simulation(db, world);

        sim.Run(4);
        Assert.Equal(1000, captive.Health);
        sim.Run(1);
        Assert.Equal(990, captive.Health);
        Assert.Equal(TortureRules.DurationPerAct, captive.TorturedDuration);
        sim.Run(10);
        Assert.Equal(970, captive.Health);
        Assert.Equal(0, captive.Anger.Treatment);
    }

    // A wheel over a coals trough on the chamber's rim: (7, 3) is not a floor slot, so a wall wheel.
    // x + y = 10 is even, so the victim turns back 6 a turn.
    private static readonly TilePos RimWheel = new TilePos(7, 3);

    private static ViewEffectRequest[] TroughEffects(ListEventSink sink)
    {
        return [.. sink.Events.Where(e => e.EffectRequest is { } r && r.EffectId.Value is TortureRules.CoalsEffectId or TortureRules.WaterEffectId).Select(e => e.EffectRequest!.Value)];
    }

    private static (GameDatabase Db, WorldState World, CreatureState Captive) OnTheRimWheel(byte? trough)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        if (trough is byte type)
        {
            world.SpawnObject(db, type, Keeper, Index(world, RimWheel)).AutoPlaced = true;
        }
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, RimWheel)).AutoPlaced = true;
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, RimWheel));
        captive.Health = 1500;
        return (db, world, captive);
    }

    [Fact]
    public void TheStrapTurnsAWallWheelsVictimOneStep_AndEachTurnAnother_PhaseInferred()
    {
        (GameDatabase db, WorldState world, CreatureState captive) = OnTheRimWheel(TortureRules.CoalsTroughObjectId);
        Assert.Equal(0x800 - 6, captive.TortureRoll);
        GameSimulation sim = Simulation(db, world);

        sim.Run(3);

        Assert.Equal(0x800 - 24, captive.TortureRoll);
    }

    /// <summary><c>0x00499300</c>: in the roll band, once a game second, the coals raise 274 at the
    /// trough's point, owned by the victim's own keeper, with its heading.</summary>
    [Fact]
    public void TheCoalsUnderAWallWheelGlowOnceASecondWhileTheVictimIsInTheBand()
    {
        (GameDatabase db, WorldState world, CreatureState captive) = OnTheRimWheel(TortureRules.CoalsTroughObjectId);
        captive.TortureRoll = TortureRules.TroughEffectEndRoll - 1;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // 0x45F down to 0x3A0 at 6 a turn is 33 turns in the band: 8 or 9 whole seconds.
        sim.Run(40);

        ViewEffectRequest[] effects = TroughEffects(sink);
        Assert.InRange(effects.Length, 8, 9);
        RoomInstance room = RoomIndex.RoomAt(world, db, Index(world, RimWheel))!;
        ObjectState coals = world.Objects.Single(o => o.ObjectTypeId == TortureRules.CoalsTroughObjectId);
        (int x, int y) = AutoFurnitureRules.FurniturePosition(world, db, room, coals);
        Assert.All(effects, e =>
        {
            Assert.Equal(TortureRules.CoalsEffectId, e.EffectId.Value);
            Assert.Equal(Rival, e.Owner.Value);
            Assert.Equal((x, y), (e.Position.X.Raw, e.Position.Y.Raw));
            Assert.Equal((ushort)captive.Heading, e.Heading.Value);
        });
        Assert.All(sink.Events.Where(e => e.EffectRequest?.EffectId.Value == TortureRules.CoalsEffectId),
            e => Assert.Equal(0, (e.Tick.Value + 1) % SimulationTiming.OriginalTicksPerGameSecond));
    }

    [Fact]
    public void AWaterTroughRaisesTheWaterEffect_AndOutsideTheBandNothing()
    {
        (GameDatabase db, WorldState world, CreatureState captive) = OnTheRimWheel(TortureRules.WaterTroughObjectId);
        captive.TortureRoll = TortureRules.TroughEffectFirstRoll - 1;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(40);
        Assert.Empty(TroughEffects(sink));

        captive.TortureRoll = TortureRules.TroughEffectFirstRoll + 30;
        sim.Run(8);
        Assert.NotEmpty(TroughEffects(sink));
        Assert.All(TroughEffects(sink), e => Assert.Equal(TortureRules.WaterEffectId, e.EffectId.Value));
    }

    /// <summary><c>0x00499300</c>'s wall-wheel sounds while <c>0x00759ADC == 1</c>: the device's 0xFB over water or
    /// none, 0x31B over coals; with no trough the victim's 0xCF follows the device's each poll (0x00499564, 0x00499593);
    /// over a trough the victim's 0x31C (water) or 0x31B (coals) comes only with the trough's effect.</summary>
    [Theory]
    [InlineData(null, ThingSoundEvent.TortureDevice, ThingSoundEvent.TorturePain)]
    [InlineData(TortureRules.CoalsTroughObjectId, ThingSoundEvent.TortureCoals, ThingSoundEvent.TortureCoals)]
    [InlineData(TortureRules.WaterTroughObjectId, ThingSoundEvent.TortureDevice, ThingSoundEvent.TortureWaterPain)]
    public void AWallWheelsSoundsFollowItsTrough(byte? trough, ThingSoundEvent deviceSound, ThingSoundEvent victimSound)
    {
        (GameDatabase db, WorldState world, CreatureState captive) = OnTheRimWheel(trough);
        world.TortureDetails = 1;
        captive.TortureRoll = TortureRules.TroughEffectFirstRoll + 30;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(8);

        ThingSoundRequest[] sounds = [.. sink.Events.Where(e => e.ThingSound is not null).Select(e => e.ThingSound!.Value)];
        ThingSoundRequest[] device = [.. sounds.Where(s => s.Source.Kind == SoundSourceKind.Object)];
        ThingSoundRequest[] victim = [.. sounds.Where(s => s.Source == new SoundSourceId(SoundSourceKind.Creature, captive.Id) && s.Event == victimSound)];
        Assert.NotEmpty(device);
        Assert.All(device, s => Assert.Equal(deviceSound, s.Event));
        Assert.NotEmpty(victim);
        if (trough is null)
        {
            Assert.Equal(device.Length, victim.Length);
            int firstDevice = Array.FindIndex(sounds, s => s.Source.Kind == SoundSourceKind.Object);
            Assert.True(firstDevice >= 0 && sounds[firstDevice + 1].Event == ThingSoundEvent.TorturePain);
        }
        else
        {
            Assert.Equal(TroughEffects(sink).Length, victim.Length);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(TortureRules.CoalsTroughObjectId)]
    [InlineData(TortureRules.WaterTroughObjectId)]
    public void AWallWheelIsSilentWhileTheGateIsClear(byte? trough)
    {
        (GameDatabase db, WorldState world, CreatureState captive) = OnTheRimWheel(trough);
        world.TortureDetails = 0;
        captive.TortureRoll = TortureRules.TroughEffectFirstRoll + 30;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(8);

        Assert.DoesNotContain(sink.Events, e => e.ThingSound?.Event is ThingSoundEvent.TortureDevice or ThingSoundEvent.TorturePain
            or ThingSoundEvent.TortureCoals or ThingSoundEvent.TortureWaterPain);
    }

    [Fact]
    public void WithBothTroughsUnderTheWheelTheWaterIsFound()
    {
        (GameDatabase db, WorldState world, CreatureState captive) = OnTheRimWheel(TortureRules.CoalsTroughObjectId);
        world.SpawnObject(db, TortureRules.WaterTroughObjectId, Keeper, Index(world, RimWheel)).AutoPlaced = true;
        captive.TortureRoll = TortureRules.TroughEffectFirstRoll + 30;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(8);

        Assert.NotEmpty(TroughEffects(sink));
        Assert.All(TroughEffects(sink), e => Assert.Equal(TortureRules.WaterEffectId, e.EffectId.Value));
    }

    /// <summary>The roll, and reward 11's tag, are creature state: hashed, saved and copied.</summary>
    /// <summary>A victim strapped to the wheel survives a save: the device's occupancy is derived
    /// from the creature's state, and the torture fields (duration, target tile, roll) are saved
    /// (OpenKeeper #1042; audit 1000-1110 item 17), so the restored run tortures on exactly as the
    /// original does, hurt for hurt.</summary>
    [Fact]
    public void AStrappedVictimSurvivesASaveAndTheTortureGoesOnIdentically()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        GameSimulation original = Simulation(db, world);
        Carry(original, captive, Wheel);
        original.Run(7);
        Assert.True(TortureRules.IsBeingTortured(captive));

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), db,
            [new HandSystem(), new CreatureMovementSystem(), new PrisonSystem(), new TortureSystem()]);
        CreatureState back = restored.World.CreatureById(captive.Id)!;
        Assert.True(TortureRules.IsBeingTortured(back));
        Assert.Equal((captive.TorturedDuration, captive.TortureTargetTile, captive.TortureRoll, captive.PrisonOwnerPlayerId),
            (back.TorturedDuration, back.TortureTargetTile, back.TortureRoll, back.PrisonOwnerPlayerId));

        int durationAtSave = captive.TorturedDuration;
        for (int t = 0; t < 200; t++)
        {
            original.Tick();
            restored.Tick();
            Assert.True(original.StateHash() == restored.StateHash(), $"restored torture diverged {t} ticks after loading");
        }
        Assert.Equal(captive.Health, back.Health);
        Assert.True(back.TorturedDuration > durationAtSave);   // the device went on working after the load
    }

    [Fact]
    public void TheRollAndTheSightTagAreHashedSavedAndCopied()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Rival, Cell);
        var sim = new GameSimulation(db, world, 1, []);
        ulong before = sim.StateHash();
        goblin.TortureRoll = 0x3A5;
        ulong rolled = sim.StateHash();
        Assert.NotEqual(before, rolled);
        goblin.TortureSightPasses = 9;
        ulong passes = sim.StateHash();
        Assert.NotEqual(rolled, passes);
        goblin.TortureSightPlayerId = Keeper;
        ulong player = sim.StateHash();
        Assert.NotEqual(passes, player);
        goblin.TortureSightTileIndex = 77;
        Assert.NotEqual(player, sim.StateHash());

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db);
        CreatureState back = restored.World.CreatureById(goblin.Id)!;
        Assert.Equal((0x3A5, 9, Keeper, 77), (back.TortureRoll, back.TortureSightPasses, back.TortureSightPlayerId, back.TortureSightTileIndex));
        Assert.Equal(sim.StateHash(), restored.StateHash());

        WorldState copy = World(db);
        copy.SpawnCreature(db, GoblinId, Rival, Cell);
        copy.CopyFrom(world);
        CreatureState copied = copy.CreatureById(goblin.Id)!;
        Assert.Equal((0x3A5, 9, Keeper, 77), (copied.TortureRoll, copied.TortureSightPasses, copied.TortureSightPlayerId, copied.TortureSightTileIndex));
    }

    [Fact]
    public void AWheelOnAFloorSlotRaisesNoTroughEffect()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnObject(db, TortureRules.CoalsTroughObjectId, Keeper, Index(world, Wheel)).AutoPlaced = true;
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 1500;
        captive.TortureRoll = 0x400;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(20);

        Assert.Empty(TroughEffects(sink));
        Assert.Equal(0x400, captive.TortureRoll);
    }

    /// <summary><c>0x004F2800</c>: message 57 to the old owner, the owner change, every grievance wiped,
    /// message 58 to the new owner, then creature event 9 on the convert.</summary>
    [Fact]
    public void AConversionTellsBothKeepers_WipesItsGrievances_AndFiresConverted()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 1500;
        captive.Anger.Hunger = 9000;
        captive.Anger.Treatment = 4000;
        captive.TriggerId = EventCounterTree.Root;
        GameSimulation sim = Simulation(db, world, triggers: EventCounterTree.For(CreatureTriggerEvent.Converted));

        sim.Run(404);
        Assert.DoesNotContain(world.Messages.Entries, m => m.Kind is PlayerMessageKind.CreatureConvertedAway or PlayerMessageKind.CreatureConverted);
        Assert.Equal(0, world.Triggers.Read(EventCounterTree.CountFlag));
        sim.Run(1);

        Assert.Equal(Keeper, captive.OwnerPlayerId);
        Assert.Equal(
            new[] { (new PlayerId(Rival), PlayerMessageKind.CreatureConvertedAway), (new PlayerId(Keeper), PlayerMessageKind.CreatureConverted) },
            world.Messages.Entries
                .Where(m => m.Kind is PlayerMessageKind.CreatureConvertedAway or PlayerMessageKind.CreatureConverted)
                .Select(m => (m.PlayerId, m.Kind)));
        Assert.All(world.Messages.Entries.Where(m => m.Kind is PlayerMessageKind.CreatureConvertedAway or PlayerMessageKind.CreatureConverted),
            m => Assert.Equal(captive.Id, m.Data1));
        Assert.True(captive.Anger.IsCalm);
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));
    }

    [Fact]
    public void AConvertedMessageRepeatsForEachCreature_TheLostOneDoesNot()
    {
        GameDatabase db = Db;
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]);
        world.Messages.Post(world, Keeper, PlayerMessageKind.CreatureConverted, 10, 0);
        world.Messages.Post(world, Keeper, PlayerMessageKind.CreatureConverted, 11, 0);
        world.Messages.Post(world, Rival, PlayerMessageKind.CreatureConvertedAway, 10, 0);
        world.Messages.Post(world, Rival, PlayerMessageKind.CreatureConvertedAway, 11, 0);

        Assert.Equal(2, world.Messages.Entries.Count(m => m.Kind == PlayerMessageKind.CreatureConverted));
        Assert.Single(world.Messages.Entries, m => m.Kind == PlayerMessageKind.CreatureConvertedAway);
        Assert.Equal((uint)SimulationTiming.TicksFromSeconds(30),
            world.Messages.Entries.First(m => m.Kind == PlayerMessageKind.CreatureConverted).Timeout);
        Assert.Equal((uint)SimulationTiming.TicksFromSeconds(240),
            world.Messages.Entries.Single(m => m.Kind == PlayerMessageKind.CreatureConvertedAway).Timeout);
    }

    [Fact]
    public void AGoblinConvertsOnTheEightyFirstActAndJoinsItsJailer()
    {
        // 80 seconds is 320 turns of duration at level 1; four an act, so the 81st act passes
        // it, on turn 4 + 5 x 80 = 404. A full-health Goblin has lost 810 by then.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 1500;
        captive.RescuePriorityMask = 0x8044;
        CreatureState resident = world.SpawnCreature(db, GoblinId, Keeper, Cell);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(404);
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.Equal((ushort)0x8044, captive.RescuePriorityMask);
        sim.Run(1);

        Assert.Equal(Keeper, captive.OwnerPlayerId);
        Assert.Equal(1500 - 810, captive.Health);
        Assert.Equal((ushort)0x8040, captive.RescuePriorityMask);
        Assert.Equal(new[] { captive.Id, resident.Id }, world.OwnedCreatures(Keeper).Select(c => c.Id));
        Assert.DoesNotContain(captive, world.OwnedCreatures(Rival));
        Assert.Equal(0, captive.TorturedDuration);
        Assert.False(PrisonRules.IsImprisoned(captive));
        Assert.False(TortureRules.IsBeingTortured(captive));
        Assert.Contains(sink.Events, e => e.Kind == "converted" && e.Detail.Contains($"to={Keeper}"));
    }

    [Fact]
    public void AFreshCaptiveDiesOnTheWheelBeforeItCanConvert()
    {
        // A prisoner wakes at 390 of 1500 (240 + 150, Q726): 39 acts of 10, well short of the 81 a conversion needs.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.Equal(390, captive.Health);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(4 + (5 * 38));
        Assert.Equal(10, captive.Health);
        sim.Run(1);

        Assert.Equal(0, captive.Health);
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.False(TortureRules.IsBeingTortured(captive));
        Assert.Contains(sink.Events, e => e.Kind == "tortured_to_death");

        // An enemy's death tells the keeper something (0x004F2370, ADR-0230): 3–10 are kept.
        string told = Assert.Single(sink.Events, e => e.Kind == "information").Detail;
        int reward = int.Parse(told[(told.IndexOf("reward=", StringComparison.Ordinal) + 7)..].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(reward, TortureInformationRules.Candidates(World(db), db.CreatureById(captive.CreatureTypeId), Rival, Keeper));   // before any was given
        Assert.Equal(reward != TortureInformationRules.Reveal, TortureInformationRules.Given(world, reward, Keeper, Rival));
    }

    /// <summary>DK2 kicks a captured chamber's holders to 136 (<c>0x004F1FB0</c>), which straps them again
    /// with no owner test and binds them to the room's owner (<c>0x00484CE0</c>, Q1753).</summary>
    [Fact]
    public void ACapturedChambersVictimStaysOnTheWheelAsTheNewOwnersCaptive()
    {
        const byte captor = PlayerIds.FirstKeeper + 1;
        GameDatabase db = Db;
        WorldState world = World(db, captor);
        CreatureState captive = Captive(db, world);
        GameSimulation sim = Simulation(db, world);
        Carry(sim, captive, Wheel);
        int served = captive.TorturedDuration;

        Capture(db, world, captor);
        sim.Tick();

        Assert.Equal(TortureRules.StrappingState, captive.Dk2StateId);
        sim.Tick();
        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
        Assert.Equal(captor, captive.PrisonOwnerPlayerId);
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.Equal(Wheel, captive.Tile);
        Assert.True(captive.HeldPlace.IsHeld);
        Assert.True(captive.TorturedDuration >= served);

        captive.TorturedDuration = ushort.MaxValue - TortureRules.DurationPerAct;
        captive.Health = 100_000;
        sim.Run(5);
        Assert.Equal(captor, captive.OwnerPlayerId);
        Assert.False(TortureRules.IsBeingTortured(captive));
    }

    [Fact]
    public void AVictimWhoseOwnKeeperTakesTheChamberStaysOnTheWheelBoundToIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        GameSimulation sim = Simulation(db, world);
        Carry(sim, captive, Wheel);

        Capture(db, world, Rival);
        sim.Run(6);

        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
        Assert.Equal(Rival, captive.PrisonOwnerPlayerId);   // 136 and 130 write the room's owner (Q990)
        Assert.Equal(Rival, captive.OwnerPlayerId);
    }

    [Fact]
    public void AKeepersOwnCreatureOnTheWheelIsTheCaptorsCaptiveAfterACapture()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState own = Captive(db, world);
        GameSimulation sim = Simulation(db, world);
        Carry(sim, own, Wheel);
        own.OwnerPlayerId = Keeper;
        own.PrisonOwnerPlayerId = PrisonRules.NoPrison;

        Capture(db, world, Rival);
        sim.Tick();

        Assert.Equal(TortureRules.StrappingState, own.Dk2StateId);
        sim.Tick();
        Assert.Equal(TortureRules.TorturedState, own.Dk2StateId);
        Assert.Equal(Rival, own.PrisonOwnerPlayerId);
        Assert.Equal(Keeper, own.OwnerPlayerId);
    }

    /// <summary>The kick is at once in DK2, so the category hook cannot act for the old captor on the
    /// capture's turn, whatever its countdown.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TheOldCaptorGetsNoLastActOnTheTurnOfTheCapture(int phase)
    {
        const byte captor = PlayerIds.FirstKeeper + 1;
        GameDatabase db = Db;
        WorldState world = World(db, captor);
        CreatureState captive = Captive(db, world);
        GameSimulation sim = Simulation(db, world);
        Carry(sim, captive, Wheel);
        sim.Run(phase);
        captive.TorturedDuration = ushort.MaxValue - TortureRules.DurationPerAct;
        captive.Health = 100_000;

        Capture(db, world, captor);
        sim.Tick();

        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.Equal(captor, captive.PrisonOwnerPlayerId);
    }

    /// <summary>An enemy Stone Knight or Jack has no art 17; 136 has no art gate.</summary>
    [Fact]
    public void AVictimWithoutTheStrapArtChangesHandsToo()
    {
        const byte captor = PlayerIds.FirstKeeper + 1;
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db, captor);
        CreatureState captive = Captive(db, world);
        Assert.False(AnimationTimingRules.ResolvesPresent(
            db.CreatureById(captive.CreatureTypeId), 17));
        GameSimulation sim = Simulation(db, world);
        Carry(sim, captive, Wheel);

        Capture(db, world, captor);
        sim.Run(3);

        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
        Assert.Equal(captor, captive.PrisonOwnerPlayerId);
    }

    /// <summary>A defeated keeper's rooms go to the neutral player and kick their holders the same way.</summary>
    [Fact]
    public void AChamberThatTurnsNeutralKeepsItsVictimAsANeutralCaptive()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        GameSimulation sim = Simulation(db, world);
        Carry(sim, captive, Wheel);

        foreach (int tile in RoomIndex.RoomAt(world, db, Index(world, Wheel))!.TileIndices)
        {
            world.TileAtIndex(tile).OwnerPlayerId = PlayerIds.Neutral;
            world.TileAtIndex(tile).RoomKickedTick = world.CurrentTick.Value;
        }
        // As DefeatRules.OnDeathTurn does: capacity counts the owner's devices.
        world.Objects.Single(o => o.ObjectTypeId == TortureRules.WheelObjectId).OwnerPlayerId = PlayerIds.Neutral;
        sim.Run(11);

        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
        Assert.Equal(PlayerIds.Neutral, captive.PrisonOwnerPlayerId);
        Assert.Equal(Rival, captive.OwnerPlayerId);
    }

    /// <summary>136 tests the cell it stands on first (<c>0x00484D16</c>), so a free device on the next
    /// tile does not save a victim whose own tile is no longer the chamber's.</summary>
    [Fact]
    public void AVictimWhoseTileIsNoLongerTheChambersGoesFreeBesideAFreeWheel()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        GameSimulation sim = Simulation(db, world);
        Carry(sim, captive, Wheel);
        var beside = new TilePos(Wheel.X, Wheel.Y - 1);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, beside)).AutoPlaced = true;

        world.Tile(Wheel).TerrainId = Dk2TerrainFixture.ClaimedPath;
        sim.Tick();

        Assert.False(TortureRules.IsBeingTortured(captive));
        Assert.False(PrisonRules.HasKeeperBinding(captive));
    }

    private static void Capture(GameDatabase db, WorldState world, byte captor)
    {
        RoomInstance chamber = RoomIndex.RoomAt(world, db, Index(world, Wheel))!;
        Assert.Equal(RoomHealthOutcome.TookOver,
            RoomHealthRules.Apply(world, db, chamber, int.MinValue / 2, captor));
    }

    [Fact]
    public void TheTimeServedCarriesOverFromOneStrappingToTheNext()
    {
        // TorturedDuration (creature+0x4F6) is zeroed only by a conversion.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 1500;
        GameSimulation sim = Simulation(db, world);
        sim.Run(10);
        Assert.Equal(2 * TortureRules.DurationPerAct, captive.TorturedDuration);

        Carry(sim, captive, Cell);
        Assert.Equal(PrisonRules.AdmittedState, captive.Dk2StateId);
        Carry(sim, captive, Wheel);
        Assert.Equal(2 * TortureRules.DurationPerAct, captive.TorturedDuration);
        Assert.True(TortureRules.IsBeingTortured(captive));
    }

    [Fact]
    public void AWheelWithSomeoneOnItTakesNobodyElse()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState first = Captive(db, world);
        CreatureState second = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), first, Keeper, Wheel));

        Assert.False(TortureTestSetup.Strap(new StateHookContext(world, db), second, Keeper, Wheel));
        Assert.Null(TortureRules.FreeDeviceAt(world, db, Index(world, Wheel), second.Id));
    }

    /// <summary>0x004F2180 (0x004F2220) takes a device off the choice only for another creature in 131
    /// or 136 on its tile: a strapping 130, an unentered 132 and a freed 133 do not occupy it (Q991).</summary>
    [Theory]
    [InlineData(TortureRules.StrappingState, true)]    // 130: waiting for its handler, not on it yet
    [InlineData(TortureRules.TorturedState, false)]    // 131: on it
    [InlineData(132, true)]                            // 132: no built entry; the state itself
    [InlineData(RescueRules.FreedState, true)]         // 133: a rescued victim
    [InlineData(TortureRules.ReleasedState, false)]    // 136: taken off a device that went away
    public void TheFreeDeviceChoiceCountsOnlyTorturedOrReleasedCreaturesAsOccupants(int otherState, bool free)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState occupant = world.SpawnCreature(db, GoblinId, Rival, Wheel);
        occupant.Dk2StateId = otherState;
        CreatureState captive = Captive(db, world);

        ObjectState? device = TortureRules.FreeDeviceAt(world, db, Index(world, Wheel), captive.Id);

        Assert.Equal(free, device is not null);
    }

    [Fact]
    public void AWheelThatIsNotTheRoomsFurnitureGivesNoPlaceSoTheStrapIsRefused()
    {
        // The chamber's places are its auto-placed devices (0x004E3ED0); a loose wheel is none,
        // so 130's claim is refused and the captive is left in 1 (ADR-0309).
        GameDatabase db = Db;
        WorldState world = World(db);
        world.Objects.Single(o => o.ObjectTypeId == TortureRules.WheelObjectId).AutoPlaced = false;
        CreatureState captive = Captive(db, world);

        Assert.False(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        Assert.Equal(CreatureStateMachine.Idle, captive.Dk2StateId);
        Assert.False(captive.HeldPlace.IsHeld);
    }

    [Fact]
    public void AVictimWhoseWheelIsGoneIsLetGo()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        GameSimulation sim = Simulation(db, world);

        world.RemoveObject(world.Objects.Single(o => o.ObjectTypeId == TortureRules.WheelObjectId).Id);
        sim.Run(1);

        Assert.False(TortureRules.IsBeingTortured(captive));
        Assert.False(PrisonRules.IsImprisoned(captive));
        Assert.Equal(CreatureStateMachine.Idle, captive.Dk2StateId);
    }

    [Fact]
    public void AVictimOutOfTheTortureStatesIsNotHurt()
    {
        // The hurt is the category 15 hook: it reads the state, not the device the victim is on.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.Health = 1000;
        StatePlacement.Place(captive, CreatureStateMachine.Idle);

        Simulation(db, world).Run(20);

        Assert.Equal(1000, captive.Health);
    }

    /// <summary>State 130 fires creature event 8, Tortured, after it moves to 131 (<c>0x004842BE</c>):
    /// once per strapping, then not again while the victim stays on.</summary>
    [Fact]
    public void ACaptiveStrappedOnTheWheelFiresTorturedOnce()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        captive.TriggerId = EventCounterTree.Root;
        GameSimulation sim = Simulation(db, world, triggers: EventCounterTree.For(CreatureTriggerEvent.Tortured));

        Carry(sim, captive, Wheel);
        Assert.True(TortureRules.IsBeingTortured(captive));
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));

        sim.Run(5 * SimulationTiming.TicksPerSecond);
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));
    }

    [Fact]
    public void AnOwnGoblinStrappedOnTheWheelFiresTorturedToo()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, ChamberFloor);
        goblin.TriggerId = EventCounterTree.Root;
        GameSimulation sim = Simulation(db, world, triggers: EventCounterTree.For(CreatureTriggerEvent.Tortured));

        Carry(sim, goblin, Wheel);

        Assert.True(TortureRules.IsBeingTortured(goblin));
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));
    }

    [Fact]
    public void ACaptiveDroppedOffTheDeviceFiresNoTortured()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        captive.TriggerId = EventCounterTree.Root;
        GameSimulation sim = Simulation(db, world, triggers: EventCounterTree.For(CreatureTriggerEvent.Tortured));

        Carry(sim, captive, ChamberFloor);

        Assert.False(TortureRules.IsBeingTortured(captive));
        Assert.Equal(0, world.Triggers.Read(EventCounterTree.CountFlag));
    }

    [Fact]
    public void AnOwnGoblinDroppedOnTheWheelIsStrappedStaysItsOwnAndTakesTheMood()
    {
        // 77 goes to 130 in a Torture Chamber for any creature (0x0046F1F0); in its own keeper's
        // chamber the hook also applies TortureMoodChange, 1092 for a Goblin.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, ChamberFloor);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Carry(sim, goblin, Wheel);
        Assert.True(TortureRules.IsBeingTortured(goblin));
        Assert.Equal(TortureRules.TorturedState, goblin.Dk2StateId);
        Assert.Equal(Keeper, goblin.PrisonOwnerPlayerId);
        Assert.Contains(sink.Events, e => e.Kind == "own_strapped");
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");

        int health = goblin.Health;
        sim.Run(5);
        Assert.Equal(health - 10, goblin.Health);
        Assert.NotEqual(0, goblin.Anger.Treatment);
        Assert.Equal(Keeper, goblin.OwnerPlayerId);
    }

    [Fact]
    public void AnOwnImpDroppedOnTheWheelIsNotStrapped()
    {
        // 76's keeper-worker switch, Torture Chamber case 0x0046F034: no 130 for type id 1.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState imp = world.SpawnCreature(db, db.CreatureByName("Imp")!.CreatureId, Keeper, ChamberFloor);

        Assert.False(TortureRules.TryStrapOwn(new StateHookContext(world, db), imp, Index(world, Wheel)));
        Assert.False(TortureRules.IsBeingTortured(imp));
    }

    [Fact]
    public void AWillingTortureeAnswersACallToArmsThroughState135_LeavingTheWheel()
    {
        // 0x004BDDA0: TortureVoluntary (+0x3EA bit 14) lifts the recruit's refusals and kicks it to 135
        // first (0x004BDF0E), whose leave from category 15 frees the device, then 190 (ADR-0400).
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, ChamberFloor);
        Carry(Simulation(db, world), goblin, Wheel);
        Assert.Equal(TortureRules.TorturedState, goblin.Dk2StateId);
        goblin.TortureVoluntary = true;
        world.Player(Keeper).Mana = 20000;
        world.SetAvailability(Keeper, AvailabilityKind.Spell, CallToArmsRules.SpellId, 3);
        var cta = new GameSimulation(db, world, 1,
            [new KeeperSpellSystem(), new CreatureMovementSystem(), new ShotSystem(), new CallToArmsSystem()]);

        cta.Tick(InputFrame.Of(new CastSpellAtPlaceCommand(Keeper, CallToArmsRules.SpellId, CreatureState.CentreOf(11), CreatureState.CentreOf(7))));

        Assert.True(goblin.HeedingCallToArms);
        Assert.False(TortureRules.IsBeingTortured(goblin));
    }

    /// <summary>0x0045A8B0 asks for the Prison states and for an unwilling torturee, never for the keeper binding.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyAWillingTortureeBoundToItsOwnKeeperCanBeAttacked(bool willing)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState mistress = world.SpawnCreature(db, Dk2TerrainFixture.MistressCreatureId, Keeper, Wheel);
        Assert.True(TortureRules.TryStrapAtCurrentDevice(new StateHookContext(world, db), mistress));
        Assert.Equal(Keeper, mistress.PrisonOwnerPlayerId);
        mistress.TortureVoluntary = willing;

        Assert.Equal(willing, Combat.CombatRules.ComputeAttackable(mistress));
    }

    /// <summary>The damage call collapses whoever it empties (0x004B2FB5); only a Prison's inmate is left to the Prison.</summary>
    [Fact]
    public void AnOwnCreatureStruckDownOnTheWheelCollapsesInsideTheBlow()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, ChamberFloor);
        Carry(Simulation(db, world), goblin, Wheel);
        Assert.Equal(Keeper, goblin.PrisonOwnerPlayerId);
        (goblin.Health, goblin.CollapseDue) = (0, true);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, [new CollapseSystem()]);
        sim.ObserveWith(sink);

        sim.Tick();

        Assert.False(goblin.CollapseDue);
        Assert.True(CreatureDeathRules.IsCorpse(goblin) || world.CreatureById(goblin.Id) is null);
    }

    /// <summary>Bound to its own keeper it is still no captive, so getting off ends the job it had there.</summary>
    [Fact]
    public void AnOwnGoblinTakenOffTheWheelHasNoJobLeft()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, ChamberFloor);
        Carry(Simulation(db, world), goblin, Wheel);
        Assert.Equal(Keeper, goblin.PrisonOwnerPlayerId);
        (goblin.CurrentJob, goblin.JobTileIndex) = (JobType.Torture, world.TileIndex(Wheel));

        TortureRules.Unstrap(new StateHookContext(world, db), goblin);

        Assert.Equal((JobType.None, -1), (goblin.CurrentJob, goblin.JobTileIndex));
    }

    [Fact]
    public void AnOwnGoblinWhoseWheelIsGoneGetsOffIdle()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, ChamberFloor);
        GameSimulation sim = Simulation(db, world);
        Carry(sim, goblin, Wheel);
        Assert.Equal(TortureRules.TorturedState, goblin.Dk2StateId);

        world.RemoveObject(world.Objects.Single(o => o.ObjectTypeId == TortureRules.WheelObjectId).Id);
        sim.Run(1);

        Assert.False(TortureRules.IsBeingTortured(goblin));
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
    }

    [Fact]
    public void AnOwnHornedReaperDroppedOnTheWheelIsNotStrapped()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = 60, Name = "Horny", Flags = Dk2TerrainFixture.Goblin().Flags | CreatureFlags.IsHorny,
        });
        WorldState world = World(db);
        CreatureState reaper = world.SpawnCreature(db, 60, Keeper, ChamberFloor);
        GameSimulation sim = Simulation(db, world);

        Carry(sim, reaper, Wheel);

        Assert.False(TortureRules.IsBeingTortured(reaper));
    }

    [Fact]
    public void AVictimWhoseWheelIsGoneGetsOntoAFreeOneBesideItThroughOneThirtySix()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var beside = new TilePos(Wheel.X, Wheel.Y - 1);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, beside)).AutoPlaced = true;
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        captive.TriggerId = EventCounterTree.Root;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, EventCounterTree.For(CreatureTriggerEvent.Tortured));

        world.RemoveObject(world.Objects.Single(o => o.TileIndex == Index(world, Wheel)).Id);
        sim.Run(1);

        Assert.Equal(TortureRules.StrappingState, captive.Dk2StateId);
        Assert.Equal(0, world.Triggers.Read(EventCounterTree.CountFlag));
        sim.Tick();
        // 130's next-turn handler straps it and fires Tortured (0x004842BE).
        Assert.Equal(1, world.Triggers.Read(EventCounterTree.CountFlag));
        Assert.True(TortureRules.IsBeingTortured(captive));
        Assert.Equal(beside, captive.Tile);
        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        Assert.Contains(sink.Events, e => e.Kind == "restrapped");
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void ANeighbouringTilesChangeTakesTheVictimOffAndBackOnItsWheelOnce()
    {
        // 0x004E44E0's Torture Chamber arm: the creature stopped and kicked to 136, which gets back
        // onto the free wheel under it (ADR-0406). Its claim is renewed, so it does not repeat.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Run(1);

        ref TileState east = ref world.Tile(10, 3);
        (byte before, PlayerId owner) = (east.TerrainId, east.OwnerPlayerId);
        east.TerrainId = Dk2TerrainFixture.ReinforcedWall;
        SlabChain.Changed(world, db, Index(world, new TilePos(10, 3)), before, owner);
        sim.Run(6);

        Assert.Single(sink.Events, e => e.Kind == "restrapped");
        Assert.True(TortureRules.IsBeingTortured(captive));
        Assert.Equal(Wheel, captive.Tile);
        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
    }

    [Fact]
    public void ANeighbouringTilesChangeLeavesThePrisonsCaptivesAlone()
    {
        // The Prison has SpecialWalls and no arm in 0x004E44E0's table.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = Captive(db, world);
        long stamp = captive.HeldPlaceStamp;

        ref TileState west = ref world.Tile(1, 3);
        (byte before, PlayerId owner) = (west.TerrainId, west.OwnerPlayerId);
        west.TerrainId = Dk2TerrainFixture.ReinforcedWall;
        SlabChain.Changed(world, db, Index(world, new TilePos(1, 3)), before, owner);

        Assert.True(captive.HeldPlace.IsHeld);
        Assert.Equal(stamp, captive.HeldPlaceStamp);
    }

    /// <summary>One neighbour, one kick: 0x004E44E0 steps through the kicked holder's own zeroed link,
    /// so only the room's head, its latest claimant, goes (0x004E5E00).</summary>
    [Fact]
    public void ANeighbouringTilesChangeKicksOnlyTheLatestClaimant()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(11, 7), db.Room(RoomTypeId.Library), Keeper);
        int at = Index(world, new TilePos(11, 7));
        CreatureState first = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(11, 7));
        CreatureState second = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(11, 7));
        (first.HeldPlace, first.HeldPlaceSerial) = (new RoomPlace(at, RoomCapacityRules.Units), 1);
        (second.HeldPlace, second.HeldPlaceSerial) = (new RoomPlace(at, RoomCapacityRules.Units), 2);

        ref TileState east = ref world.Tile(12, 7);
        (byte before, PlayerId owner) = (east.TerrainId, east.OwnerPlayerId);
        east.TerrainId = Dk2TerrainFixture.ReinforcedWall;
        SlabChain.Changed(world, db, Index(world, new TilePos(12, 7)), before, owner);

        Assert.Equal(SlabChain.KickedMark, second.HeldPlaceStamp);
        Assert.NotEqual(SlabChain.KickedMark, first.HeldPlaceStamp);
    }

    [Theory]
    [InlineData(RoomTypeId.Library, true)]
    [InlineData(RoomTypeId.TrainingRoom, true)]
    [InlineData(RoomTypeId.Workshop, true)]
    [InlineData(RoomTypeId.TortureChamber, true)]
    [InlineData(RoomTypeId.Casino, true)]
    [InlineData(RoomTypeId.Prison, false)]     // SpecialWalls, no arm
    [InlineData(RoomTypeId.Temple, false)]
    [InlineData(RoomTypeId.Treasury, false)]
    public void ANeighbouringTilesChangeKicksOnlyTheFiveArmsOf0x004E44E0(RoomTypeId type, bool kicked)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(11, 7), db.Room(type), Keeper);
        CreatureState holder = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(11, 7));
        holder.HeldPlace = new RoomPlace(Index(world, new TilePos(11, 7)), RoomCapacityRules.Units);

        ref TileState east = ref world.Tile(12, 7);
        (byte before, PlayerId owner) = (east.TerrainId, east.OwnerPlayerId);
        east.TerrainId = Dk2TerrainFixture.ReinforcedWall;
        SlabChain.Changed(world, db, Index(world, new TilePos(12, 7)), before, owner);

        Assert.Equal(kicked, holder.HeldPlaceStamp == SlabChain.KickedMark);
    }

    [Fact]
    public void ARoomTakenByARivalKicksItsHolders()
    {
        // Room_TransferOwnership 0x004E5650 runs the type's slot +0x0D (ADR-0406); a Treasury, whose
        // fixture terrain is Attackable, stands in for any room.
        GameDatabase db = Db;
        WorldState world = World(db);
        RoomRules.Place(db, ref world.Tile(11, 7), db.Room(RoomTypeId.Treasury), Keeper);
        Simulation(db, world).Run(50);
        int tile = Index(world, new TilePos(11, 7));
        for (int i = 0; i < 5000 && world.TileAtIndex(tile).OwnerPlayerId == Keeper; i++)
        {
            RoomHealthRules.Convert(world, db, new TilePos(11, 7), Rival);
        }

        RoomInstance taken = RoomIndex.RoomAt(world, db, tile)!;

        Assert.Equal(Rival, taken.OwnerPlayerId);
        Assert.Equal(world.CurrentTick.Value, SlabChain.HoldersStamp(world, taken));
        Assert.NotEqual(0, world.CurrentTick.Value);
    }

    [Fact]
    public void AFreeWheelOnlyDiagonallyBesideIsOutOfOneThirtySixsReach()
    {
        // 0x1800 against the squared distance: a side neighbour is 1, a diagonal 2.
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, Index(world, new TilePos(Wheel.X + 1, Wheel.Y - 1))).AutoPlaced = true;
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        GameSimulation sim = Simulation(db, world);

        world.RemoveObject(world.Objects.Single(o => o.TileIndex == Index(world, Wheel)).Id);
        sim.Run(1);

        Assert.False(TortureRules.IsBeingTortured(captive));
    }

    /// <summary>The owner's Level 6b drop (2026-12-03): a captive let go over an Electric Chair. 130 and 131 seat it
    /// at the tile's centre facing heading 0 (<c>0x004844FA</c>, <c>0x00484868</c>), 131 begins action 37 on art 25,
    /// and the first pulse asks for the chair's 0xFB and then the victim's 0x156 with nothing set by the host,
    /// because "Torture Details" is 1 unless the install ships <c>Data\TFile.tld</c> (<c>0x00563CAD</c>).</summary>
    [Fact]
    public void ACaptiveDroppedOnAnElectricChairIsSeatedFacingZeroAndItsFirstPulseIsHeard()
    {
        GameDatabase source = Db;
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values,
            source.Creatures.Values.Select(c => c with
            {
                Flags = c.Flags | CreatureFlags.CanBeElectrocuted,
                ArtSlots = Enumerable.Range(0, CreatureDef.ArtSlotCount).Select(slot => slot == 25 ? c.ArtSlot(17) : c.ArtSlot(slot)).ToArray(),
            }), source.Variables, objects: source.Objects.Values, keeperSpells: source.KeeperSpells.Values, shots: source.Shots.Values,
            doors: source.Doors.Values, traps: source.Traps.Values, creatureSpells: source.CreatureSpells.Values,
            effects: source.Effects.Values, effectElements: source.EffectElements.Values);
        WorldState world = World(db);
        ObjectState chair = world.Objects.Single(o => o.TileIndex == Index(world, Wheel));
        world.RemoveObject(chair.Id);
        chair = world.SpawnObject(db, TortureRules.ElectricChairObjectId, Keeper, Index(world, Wheel));
        chair.AutoPlaced = true;
        CreatureState captive = Captive(db, world);
        captive.Heading = 700;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Carry(sim, captive, Wheel);
        sim.Run(2);

        Assert.Equal(TortureRules.TorturedState, captive.Dk2StateId);
        Assert.Equal(IdleActionId.TortureChair, captive.IdleAction);
        Assert.Equal(25, captive.ActionArtSlot);
        Assert.Equal(0, captive.Heading);
        Assert.Equal((CreatureState.CentreOf(Wheel.X), CreatureState.CentreOf(Wheel.Y)), (captive.PosX, captive.PosY));
        Assert.True(chair.TortureChairPulse);
        ThingSoundEvent[] heard = [.. sink.Events.Where(e => e.ThingSound is not null).Select(e => e.ThingSound!.Value.Event)
            .Where(e => e is ThingSoundEvent.TortureDevice or ThingSoundEvent.TortureChairPain)];
        Assert.Equal([ThingSoundEvent.TortureDevice, ThingSoundEvent.TortureChairPain], heard);
    }

    /// <summary>The chair seats its victim on every 131 turn, so a heading something else wrote is zero again a turn later.</summary>
    [Fact]
    public void AChairVictimIsTurnedBackToHeadingZeroEachTurn()
    {
        GameDatabase source = Db;
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values,
            source.Creatures.Values.Select(c => c with { Flags = c.Flags | CreatureFlags.CanBeElectrocuted }), source.Variables,
            objects: source.Objects.Values, keeperSpells: source.KeeperSpells.Values, shots: source.Shots.Values,
            doors: source.Doors.Values, traps: source.Traps.Values, creatureSpells: source.CreatureSpells.Values,
            effects: source.Effects.Values, effectElements: source.EffectElements.Values);
        WorldState world = World(db);
        world.RemoveObject(world.Objects.Single(o => o.TileIndex == Index(world, Wheel)).Id);
        world.SpawnObject(db, TortureRules.ElectricChairObjectId, Keeper, Index(world, Wheel)).AutoPlaced = true;
        CreatureState captive = Captive(db, world);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, Keeper, Wheel));
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        captive.Heading = 1300;

        sim.Run(1);

        Assert.Equal(0, captive.Heading);
    }
}
