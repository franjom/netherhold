// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Selling a placed door (<c>0x004C3670</c>) or trap (<c>0x004C3A20</c>); door-trap-sales.md (Q702).</summary>
public sealed class ThingSaleTests
{
    private const byte Keeper = 4;
    private const byte Rival = 5;
    private const byte WoodenDoor = 1, Barricade = 6, Alarm = 7, HiddenDoor = 9;

    // A corridor at y = 4 between walls at y = 3 and y = 5; a Treasury holds the keeper's gold.
    private static readonly TilePos InTheCorridor = new TilePos(5, 4);
    private static readonly TilePos OpenFloor = new TilePos(5, 7);

    private static (GameDatabase Database, WorldState World) World(int rate = 50)
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        source.Variables.Misc[VariableTypeId.RoomSellValuePercentageOfCost] =
            new MiscVariable(VariableTypeId.RoomSellValuePercentageOfCost, rate, 0, 0);
        source.Variables.Misc[VariableTypeId.DoorSellValuePercentageOfCost] =
            new MiscVariable(VariableTypeId.DoorSellValuePercentageOfCost, 7, 0, 0);
        source.Variables.Misc[VariableTypeId.TrapSellValuePercentageOfCost] =
            new MiscVariable(VariableTypeId.TrapSellValuePercentageOfCost, 9, 0, 0);
        var hidden = new DoorDef { Name = "Secret Door", DoorId = HiddenDoor, Health = 400, GoldCost = 1000, ManufactureRequired = 1000, Flags = DoorFlags.Secret };
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values, source.Variables,
            objects: source.Objects.Values, doors: [.. source.Doors.Values, hidden], traps: source.Traps.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 10; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = y is 3 or 5 ? Dk2TerrainFixture.Rock : Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = y is 3 or 5 ? (byte)0 : Keeper;
            }
        }

        for (int x = 1; x <= 4; x++)
        {
            RoomRules.Place(db, ref world.Tile(x, 8), db.Room(RoomTypeId.Treasury), Keeper);
        }

        world.Tile(1, 8).GoldHeld = 3000;
        world.Tile(2, 8).GoldHeld = 2000;
        return (db, world);
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world, params ISimulationSystem[] between)
    {
        return new GameSimulation(db, world, 1,
            [new ThingSaleSystem(), new DoorSystem(), .. between, new TrapSystem(), new DoorHealthSystem(), new TrapRemovalSystem(), new DoorRemovalSystem()]);
    }

    /// <summary>The refund is the room rate's share of the cost, rounded down, not the door's or the trap's own rate, and health takes
    /// no part; the thing is gone the same turn (health 0, <c>0x004B2AD0</c>), and another keeper's command does nothing.</summary>
    [Theory]
    [InlineData(50)]
    [InlineData(33)]
    public void ABuiltDoorAndTrapAreSoldForTheRoomRateAndGoTheSameTurn(int rate)
    {
        (GameDatabase db, WorldState world) = World(rate);
        BlueprintPlacementRules.PlaceDoor(world, db, InTheCorridor, Keeper, WoodenDoor);
        BlueprintPlacementRules.PlaceTrap(world, db, OpenFloor, Keeper, Alarm);
        world.Doors[0].UnderConstruction = false;
        world.Doors[0].Health = 3;
        world.Traps[0].UnderConstruction = false;
        world.Player(Keeper).ManufacturePoints = 70;
        int orders = world.Player(Keeper).ManufactureQueue.Count;
        int gold = GoldStore.Total(world, Keeper);
        GameSimulation sim = Simulation(db, world);
        var events = new ListEventSink();
        sim.ObserveWith(events);

        sim.Tick(new InputFrame([new SellDoorCommand(Rival, InTheCorridor), new SellTrapCommand(Rival, OpenFloor),
            new SellDoorCommand(Keeper, OpenFloor), new SellTrapCommand(Keeper, InTheCorridor), new SellDoorCommand(Keeper, new TilePos(-1, 400))]));
        Assert.Single(world.Doors);
        Assert.Single(world.Traps);
        Assert.Equal(gold, GoldStore.Total(world, Keeper));

        sim.Tick(new InputFrame([new SellDoorCommand(Keeper, InTheCorridor), new SellTrapCommand(Keeper, OpenFloor)]));

        Assert.Empty(world.Doors);
        Assert.Empty(world.Traps);
        // Each refund floats at its own thing (0x0050FB70).
        Assert.Equal([(InTheCorridor, db.Doors[WoodenDoor].GoldCost * rate / 100), (OpenFloor, db.Traps[Alarm].GoldCost * rate / 100)],
            events.Events.Where(e => e.EffectRequest?.Amount is not null).Select(e => (e.EffectRequest!.Value.Tile, e.EffectRequest.Value.Amount!.Value)));
        Assert.Equal(gold + (db.Doors[WoodenDoor].GoldCost * rate / 100) + (db.Traps[Alarm].GoldCost * rate / 100), GoldStore.Total(world, Keeper));
        // A finished thing's sale leaves the queue and the points alone (0x004C3711, 0x004C3ACA).
        Assert.Equal((orders, 70), (world.Player(Keeper).ManufactureQueue.Count, world.Player(Keeper).ManufacturePoints));
    }

    /// <summary>The refund is a 16-bit word (<c>0x004C36F2</c>, <c>0x004C3A86</c>).</summary>
    [Fact]
    public void TheRefundKeepsItsLowWord()
    {
        (GameDatabase db, _) = World();
        Assert.Equal((65535, 0, 4464), (ThingSaleRules.Refund(db, 131071), ThingSaleRules.Refund(db, 131072), ThingSaleRules.Refund(db, 140000)));
    }

    /// <summary>An unbuilt one pays the same, takes the first order of its type with it, drops the points when that order was being
    /// made, and leaves the keeper's blueprint list.</summary>
    [Fact]
    public void AnUnbuiltThingTakesItsOrderWithItAndThePointsOnlyWhenItWasBeingMade()
    {
        (GameDatabase db, WorldState world) = World();
        BlueprintPlacementRules.PlaceDoor(world, db, InTheCorridor, Keeper, WoodenDoor);
        BlueprintPlacementRules.PlaceTrap(world, db, OpenFloor, Keeper, Alarm);
        BlueprintPlacementRules.PlaceDoor(world, db, new TilePos(8, 7), Keeper, Barricade);
        world.Player(Keeper).ManufacturePoints = 70;
        int gold = GoldStore.Total(world, Keeper);
        GameSimulation sim = Simulation(db, world);

        sim.Tick(InputFrame.Of(new SellTrapCommand(Keeper, OpenFloor)));
        Assert.Equal(gold + (db.Traps[Alarm].GoldCost / 2), GoldStore.Total(world, Keeper));
        Assert.Empty(world.Traps);
        Assert.Equal([WoodenDoor, Barricade], world.Player(Keeper).ManufactureQueue.Select(o => o.TypeId));
        Assert.Equal(2, world.Player(Keeper).Blueprints.Count);
        Assert.Equal(70, world.Player(Keeper).ManufacturePoints);

        sim.Tick(InputFrame.Of(new SellDoorCommand(Keeper, InTheCorridor)));
        Assert.Equal([Barricade], world.Player(Keeper).ManufactureQueue.Select(o => o.TypeId));
        Assert.Equal([new BlueprintRef(CrateRules.DoorKind, Assert.Single(world.Doors).Id)], world.Player(Keeper).Blueprints);
        Assert.Equal(0, world.Player(Keeper).ManufacturePoints);
    }

    /// <summary>The sale does not look at health, so two presses in one turn pay twice (suspected DK2 defect, built).</summary>
    [Fact]
    public void TwoSalesInOneTurnPayTwice()
    {
        (GameDatabase db, WorldState world) = World();
        BlueprintPlacementRules.PlaceDoor(world, db, InTheCorridor, Keeper, WoodenDoor);
        int gold = GoldStore.Total(world, Keeper);

        Simulation(db, world).Tick(new InputFrame([new SellDoorCommand(Keeper, InTheCorridor), new SellDoorCommand(Keeper, InTheCorridor)]));

        Assert.Empty(world.Doors);
        Assert.Equal(gold + (db.Doors[WoodenDoor].GoldCost / 2 * 2), GoldStore.Total(world, Keeper));
    }

    /// <summary>What no store takes lies on the thing's tile, as a room's refund does (<c>0x004BA420</c>, flag 0).</summary>
    [Fact]
    public void ARefundNoStoreTakesLandsOnTheTile()
    {
        (GameDatabase db, WorldState world) = World();
        BlueprintPlacementRules.PlaceTrap(world, db, OpenFloor, Keeper, Alarm);
        for (int x = 1; x <= 4; x++)
        {
            world.Tile(x, 8).GoldHeld = 3000;
        }

        Simulation(db, world).Tick(InputFrame.Of(new SellTrapCommand(Keeper, OpenFloor)));

        Assert.Contains(world.Objects, o => o.TileIndex == world.TileIndex(OpenFloor) && o.GoldHeld == db.Traps[Alarm].GoldCost / 2);
    }

    /// <summary>A sold Secret Door is unhidden and floor to every route at once (<c>0x004C37E9</c>, <c>0x004C37F2</c>), before the
    /// creatures of that turn; another door bars them until it goes.</summary>
    [Theory]
    [InlineData(HiddenDoor, false, false)]
    [InlineData(HiddenDoor, true, false)]
    [InlineData(WoodenDoor, false, true)]
    public void OnlyASoldSecretDoorIsFloorToTheCreaturesOfThatTurn(byte type, bool found, bool bars)
    {
        (GameDatabase db, WorldState world) = World();
        BlueprintPlacementRules.PlaceDoor(world, db, InTheCorridor, Keeper, type);
        world.Doors[0].UnderConstruction = false;
        world.Doors[0].LockMode = 3;
        // One an enemy saw standing open bars its tile until it closes.
        world.Doors[0].Open = found;
        world.Doors[0].SeenWhileOpen = found;
        world.Tile(InTheCorridor).SecretDoor = type == HiddenDoor;
        CreatureState under = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, InTheCorridor);
        under.PosX += 0x300;
        byte seen = 0xFF;
        bool marked = true;
        GameSimulation sim = Simulation(db, world, new Watch(context =>
        {
            context.Navigation.Refresh();
            seen = context.Navigation.NavByte(InTheCorridor.X, InTheCorridor.Y);
            marked = context.World.Tile(InTheCorridor).SecretDoor;
        }));

        sim.Tick(InputFrame.Of(new SellDoorCommand(Keeper, InTheCorridor)));

        Assert.Equal(bars, seen != NavBytes.Floor);
        Assert.False(marked);
        Assert.Empty(world.Doors);
        // A shut one still pushes off what stands in it that turn; the sale does not open it.
        Assert.Equal(!found, under.PhysicalVelocityX != 0);
    }

    /// <summary>A built one goes with its death effect, as one that was destroyed; an unbuilt one without
    /// (<c>0x004A55F0</c>, <c>0x004A84E0</c>).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyABuiltOneGoesWithItsDeathEffect(bool built)
    {
        (GameDatabase source, WorldState world) = World();
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values, source.Variables,
            objects: source.Objects.Values, doors: source.Doors.Values.Select(d => d with { DeathEffectId = 901 }),
            traps: source.Traps.Values.Select(t => t with { DeathEffectId = 902 }));
        BlueprintPlacementRules.PlaceDoor(world, db, InTheCorridor, Keeper, WoodenDoor);
        BlueprintPlacementRules.PlaceTrap(world, db, OpenFloor, Keeper, Alarm);
        world.Doors[0].UnderConstruction = !built;
        world.Traps[0].UnderConstruction = !built;
        GameSimulation sim = Simulation(db, world);
        var events = new ListEventSink();
        sim.ObserveWith(events);

        sim.Tick(new InputFrame([new SellDoorCommand(Keeper, InTheCorridor), new SellTrapCommand(Keeper, OpenFloor)]));

        Assert.Equal(built ? [901, 902] : [],
            events.Events.Where(e => e.EffectRequest?.EffectId.Value is 901 or 902).Select(e => (int)e.EffectRequest!.Value.EffectId.Value).Order());
    }

    /// <summary>The installers ask only whether it is unbuilt (<c>0x004671B0</c>, <c>0x00467460</c>), so an Imp with the crate still
    /// finds a blueprint sold that turn (suspected DK2 defect, built).</summary>
    [Fact]
    public void ABlueprintSoldThisTurnIsStillFoundByItsInstaller()
    {
        (GameDatabase db, WorldState world) = World();
        BlueprintPlacementRules.PlaceDoor(world, db, InTheCorridor, Keeper, WoodenDoor);
        BlueprintPlacementRules.PlaceTrap(world, db, OpenFloor, Keeper, Alarm);
        BlueprintRef door = new BlueprintRef(CrateRules.DoorKind, world.Doors[0].Id), trap = new BlueprintRef(CrateRules.TrapKind, world.Traps[0].Id);
        bool asked = false;

        Simulation(db, world, new Watch(context =>
        {
            Assert.Equal((0, 0), (context.World.Doors[0].Health, context.World.Traps[0].Health));
            asked = CrateRules.IsBlueprint(context.World, door) && CrateRules.IsBlueprint(context.World, trap);
        })).Tick(new InputFrame([new SellDoorCommand(Keeper, InTheCorridor), new SellTrapCommand(Keeper, OpenFloor)]));

        Assert.True(asked);
    }

    /// <summary>Finished in the turn of its sale, a Secret Door bars its tile again until it goes: the installer writes the shut door's
    /// byte over the sale's floor (<c>0x004A66C0</c>).</summary>
    [Fact]
    public void ASecretDoorFinishedInTheTurnOfItsSaleBarsItsTileAgain()
    {
        (GameDatabase db, WorldState world) = World();
        BlueprintPlacementRules.PlaceDoor(world, db, InTheCorridor, Keeper, HiddenDoor);
        var blueprint = new BlueprintRef(CrateRules.DoorKind, world.Doors[0].Id);
        ObjectState crate = world.SpawnObject(db, db.Objects.Values.First().ObjectId, Keeper, world.TileIndex(OpenFloor));
        byte seen = NavBytes.Floor;

        Simulation(db, world, new Watch(context =>
        {
            CrateRules.Build(context.World, db, blueprint, crate);
            context.Navigation.Refresh();
            seen = context.Navigation.NavByte(InTheCorridor.X, InTheCorridor.Y);
        })).Tick(InputFrame.Of(new SellDoorCommand(Keeper, InTheCorridor)));

        Assert.NotEqual(NavBytes.Floor, seen);
        Assert.Empty(world.Doors);
    }

    /// <summary><c>0x005069E0</c> on the ring itself, by its slots.</summary>
    [Fact]
    public void RemovingAnOrderMovesTheRingAsDk2Does()
    {
        (GameDatabase _, WorldState world) = World();
        ref PlayerState keeper = ref world.Player(Keeper);
        foreach (int cost in new[] { 100, 200, 300 })
        {
            ManufactureRules.Enqueue(ref keeper, new ManufactureOrder(CrateRules.DoorKind, (byte)(cost / 100), cost, default));
        }

        Assert.False(ManufactureRules.RemoveFirstOfType(ref keeper, CrateRules.TrapKind, 1));
        // From the middle: the tail moves back, slot 0 is untouched.
        Assert.False(ManufactureRules.RemoveFirstOfType(ref keeper, CrateRules.DoorKind, 2));
        Assert.Equal(((byte)2, 100, 2), (keeper.ManufactureRingTail, keeper.ManufactureSlotZeroCost, keeper.ManufactureQueue.Count));
        // The head: only the head moves on; slot 0 keeps its word.
        Assert.True(ManufactureRules.RemoveFirstOfType(ref keeper, CrateRules.DoorKind, 1));
        Assert.Equal(((byte)2, 100), (keeper.ManufactureRingTail, keeper.ManufactureSlotZeroCost));
        // The last: the ring is cleared.
        Assert.True(ManufactureRules.RemoveFirstOfType(ref keeper, CrateRules.DoorKind, 3));
        Assert.Equal(((byte)0, 0, 0), (keeper.ManufactureRingTail, keeper.ManufactureSlotZeroCost, keeper.ManufactureQueue.Count));

        // Across the wrap: slots 126, 127, 0, 1. Taking 127 out moves 1's order into slot 0.
        keeper.ManufactureRingTail = 126;
        foreach (int cost in new[] { 100, 200, 300, 400 })
        {
            ManufactureRules.Enqueue(ref keeper, new ManufactureOrder(CrateRules.DoorKind, (byte)(cost / 100), cost, default));
        }

        Assert.Equal(300, keeper.ManufactureSlotZeroCost);
        Assert.False(ManufactureRules.RemoveFirstOfType(ref keeper, CrateRules.DoorKind, 2));
        Assert.Equal(((byte)1, 400), (keeper.ManufactureRingTail, keeper.ManufactureSlotZeroCost));
        // Back over it: 126, 127, 0 lose 127, and slot 0's old word stays behind the tail.
        Assert.False(ManufactureRules.RemoveFirstOfType(ref keeper, CrateRules.DoorKind, 3));
        Assert.Equal(((byte)0, 400), (keeper.ManufactureRingTail, keeper.ManufactureSlotZeroCost));

        // A full ring's head is its tail, which the search reads as empty.
        while (keeper.ManufactureQueue.Count < ManufactureRules.QueueCapacity)
        {
            ManufactureRules.Enqueue(ref keeper, new ManufactureOrder(CrateRules.TrapKind, 5, 500, default));
        }

        Assert.False(ManufactureRules.RemoveFirstOfType(ref keeper, CrateRules.DoorKind, 1));
        Assert.Equal(ManufactureRules.QueueCapacity, keeper.ManufactureQueue.Count);
    }

    private sealed class Watch : ISimulationSystem
    {
        public Watch(Action<SimulationContext> look)
        {
            _look = look;
        }

        private readonly Action<SimulationContext> _look;

        public string Name
        {
            get
            {
                return "watch";
            }
        }

        public void Execute(SimulationContext context)
        {
            _look(context);
        }
    }
}
