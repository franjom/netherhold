// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Reflection;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A pile of gold put down lies at the very point it was put at (<c>0x004510C0</c>, Q1870), and each store
/// pile holds a thing slot (<c>0x004F3D8C</c>, <c>0x004F41C3</c>, <c>0x004F3946</c>, <c>0x004F3984</c>, Q1385).</summary>
public sealed class GoldPileSlotTests
{
    private const byte Keeper = 3, Rival = 4;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static WorldState World()
    {
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(12, 12), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int x = 4; x <= 6; x++)
        {
            TerrainDef floor = Db.TerrainById(Dk2TerrainFixture.TreasuryTerrain);
            ref TileState tile = ref world.Tile(x, 4);
            (tile.TerrainId, tile.OwnerPlayerId, tile.Health) = (floor.TerrainId, Keeper, floor.StartingHealth);
        }

        return world;
    }

    private static NativeThingSlotPool Slots(WorldState world)
    {
        return (NativeThingSlotPool)typeof(WorldState).GetProperty("ThingSlots", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
    }

    private static RoomInstance Store(WorldState world)
    {
        return RoomIndex.RoomAt(world, Db, world.TileIndex(new TilePos(4, 4)))!;
    }

    [Theory]
    [InlineData(0x3F, 0, true)]
    [InlineData(0, -0x3F, true)]
    [InlineData(0x40, 0, false)]
    [InlineData(0, 0x40, false)]
    public void GoldPutDownJoinsAPileWithinA64thOfATile_ElseLiesAtItsVeryPoint(int dx, int dy, bool joins)
    {
        WorldState world = World();
        const int x = (8 << 12) + 0x123, y = (8 << 12) + 0xABC;
        ObjectState first = FloorGold.PutDown(world, Db, x, y, 100)!;
        first.OwnerPlayerId = Rival;   // no owner is asked
        Assert.Equal((x, y, 0x1000, (byte)6), (first.PosX, first.PosY, first.PosZ, first.Cell));
        Assert.Equal((x, y), FloorGoldLandingRules.PointOf(world, first));

        ObjectState second = FloorGold.PutDown(world, Db, x + dx, y + dy, 50)!;

        Assert.Equal(joins, ReferenceEquals(first, second));
        Assert.Equal(joins ? 150 : 100, first.GoldHeld);
        if (!joins)
        {
            Assert.Equal((x + dx, y + dy, 50, PlayerIds.Neutral), (second.PosX, second.PosY, second.GoldHeld, second.OwnerPlayerId));
        }
    }

    [Fact]
    public void OfTwoPilesInReachTheNewestLinkTakesTheGold()
    {
        WorldState world = World();
        const int x = (8 << 12) + 0x800, y = (8 << 12) + 0x800;
        ObjectState mover = FloorGold.PutDown(world, Db, x - (1 << 12), y, 10)!, other = FloorGold.PutDown(world, Db, x - 0x20, y, 20)!;
        mover.PosX = x + 0x20;
        mover.TileIndex = other.TileIndex;   // the older pile, linked to the tile last

        FloorGold.PutDown(world, Db, x, y, 5);

        Assert.Equal((15, 20), (mover.GoldHeld, other.GoldHeld));
    }

    /// <summary>The miner's overflow lies where the miner stands, not in the middle of its slot's cell.</summary>
    [Fact]
    public void AMinersOverflowLiesAtTheMiner()
    {
        WorldState world = World();
        CreatureState imp = world.SpawnCreature(Db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(8, 8));
        imp.GoldHeld = Db.CreatureById(imp.CreatureTypeId).MaxGoldHeld;
        (imp.PosX, imp.PosY) = ((8 << 12) + 0x199, (8 << 12) + 0x777);
        ref TileState seam = ref world.Tile(8, 7);
        seam.TerrainId = Dk2TerrainFixture.Gold;
        seam.Health = Db.TerrainById(seam.TerrainId).StartingHealth;
        world.QueueWork(new TileWorkOrder(world.TileIndex(new TilePos(8, 7)), TileWorkKind.MineGold, Keeper, WorkerCreatureId: imp.Id));

        new GameSimulation(Db, world, 1, [new TileWorkSystem()]).Tick();

        ObjectState pile = Assert.Single(world.Objects);
        Assert.Equal((imp.PosX, imp.PosY), (pile.PosX, pile.PosY));
        Assert.True(pile.GoldHeld > 0);
    }

    [Fact]
    public void EachStorePileHoldsTheNextThingSlotUntilItsLastGoldGoes()
    {
        WorldState world = World();
        int perTile = Db[VariableTypeId.MaxGoldPerTreasuryTile];
        int before = Slots(world).Occupied.Count();
        NativeThingTag next = Slots(world).Cursor;

        Assert.Equal(0, GoldStore.FillAlongChain(world, Db, Store(world), perTile + 10));

        int[] chain = SlabChain.Order(world, Store(world));
        ref TileState first = ref world.TileAtIndex(chain[0]), second = ref world.TileAtIndex(chain[1]);
        Assert.Equal((next.Value, next.Value + 1), (first.StoreGoldTag.Value, second.StoreGoldTag.Value));
        Assert.Equal(before + 2, Slots(world).Occupied.Count());
        Assert.Equal(next.Value + 2, world.SpawnObject(Db, FloorGold.FloorGoldObjectId, PlayerIds.Neutral, 20).NativeTag.Value);

        GoldStore.FillAlongChainFrom(world, Db, Store(world), chain[1], 5, null);
        Assert.Equal(next.Value + 1, second.StoreGoldTag.Value);   // the same pile
        PaydayRules.TakeFromRoom(world, Store(world), chain[0], perTile);
        Assert.True(first.StoreGoldTag.IsNone);
        Assert.Equal(next.Value + 1, second.StoreGoldTag.Value);
        Assert.Equal(before + 2, Slots(world).Occupied.Count());

        var sim = new GameSimulation(Db, world, 1, [new HandSystem()]);
        GameSimulation copy = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), Db, [new HandSystem()]);
        Assert.Equal(sim.StateHash(), copy.StateHash());
        Assert.Equal(second.StoreGoldTag, copy.World.TileAtIndex(chain[1]).StoreGoldTag);
        int held = Slots(world).Occupied.Count();
        copy.World.TileAtIndex(chain[1]).StoreGoldTag = NativeThingTag.None;
        Assert.NotEqual(sim.StateHash(), copy.StateHash());
        sim.Tick(InputFrame.Of(new PickUpStoreGoldCommand(Keeper, world.TilePosition(chain[1]))));
        Assert.Equal(next.Value + 1, world.ObjectById(Assert.Single(world.Player(Keeper).Hand).Id)!.NativeTag.Value);   // lifted itself
        Assert.True(second.StoreGoldTag.IsNone);
        Assert.Equal(held, Slots(world).Occupied.Count());
    }

    /// <summary>A rebuild turns the store's piles to floor piles and banks them again: each takes two slots, and one is
    /// left held.</summary>
    [Fact]
    public void EmptyingTheStoreToTheFloorTakesASlotForEachFloorPileAndFreesIt()
    {
        WorldState world = World();
        GoldStore.FillAlongChain(world, Db, Store(world), 30);
        int held = Slots(world).Occupied.Count();
        int cursor = Slots(world).Cursor.Value;

        GoldStore.BankFloorGold(world, Db, Store(world).TileIndices, [.. Store(world).TileIndices], null);

        Assert.Equal(held, Slots(world).Occupied.Count());
        Assert.Equal((cursor + 2, cursor + 1),
            (Slots(world).Cursor.Value, world.TileAtIndex(SlabChain.Order(world, Store(world))[0]).StoreGoldTag.Value));
        Assert.Equal(30, GoldStore.Total(world, Keeper));
    }

    /// <summary>A fallen Heart's piles become floor piles, and their own slots are freed (<c>0x004F38C0</c>).</summary>
    [Fact]
    public void AFallenHeartsPileFreesItsSlotAfterTheFloorPileTookOne()
    {
        WorldState world = World();
        for (int y = 6; y <= 10; y++)
        {
            for (int x = 6; x <= 10; x++)
            {
                RoomRules.Place(Db, ref world.Tile(x, y), Db.Room(RoomTypeId.DungeonHeart), Rival);
            }
        }

        RoomInstance heart = RoomIndex.RoomAt(world, Db, world.TileIndex(new TilePos(8, 8)))!;
        GoldStore.FillAlongChain(world, Db, heart, 40);
        int held = 0, cursor = 0;
        new GameSimulation(Db, world, 1, [new Act(context =>
        {
            (held, cursor) = (Slots(world).Occupied.Count(), Slots(world).Cursor.Value);
            DefeatRules.OnDeathTurn(context, Rival);
        })]).Tick();

        ObjectState pile = Assert.Single(world.Objects, o => o.ObjectTypeId == FloorGold.FloorGoldObjectId);
        Assert.Equal((40, cursor), (pile.GoldHeld, pile.NativeTag.Value));
        Assert.Equal(held, Slots(world).Occupied.Count());
    }

    private sealed class Act : ISimulationSystem
    {
        private readonly Action<SimulationContext> _act;

        public Act(Action<SimulationContext> act)
        {
            _act = act;
        }

        public string Name
        {
            get
            {
                return "act";
            }
        }

        public void Execute(SimulationContext context)
        {
            _act(context);
        }
    }

    /// <summary>Every other way a store pile goes frees its slot too.</summary>
    [Theory]
    [InlineData("sold")]
    [InlineData("attacked")]
    [InlineData("spent")]
    public void APileThatGoesAnotherWayFreesItsSlot(string how)
    {
        WorldState world = World();
        int before = Slots(world).Occupied.Count();
        GoldStore.FillAlongChain(world, Db, Store(world), 30);
        int index = SlabChain.Order(world, Store(world))[0];
        ref TileState tile = ref world.TileAtIndex(index);
        Assert.Equal(before + 1, Slots(world).Occupied.Count());
        switch (how)   // the defeat is in the next test
        {
            case "sold": RoomRules.Unmake(world, Db, ref tile); break;
            case "attacked": TileWorkRules.ApplyDelta(world, Db, ref tile, -100000, Rival); break;
            case "spent": GoldStore.Spend(world, Db, Keeper, 30); break;
        }

        Assert.Equal(0, tile.GoldHeld);
        Assert.Equal((before, 0), (Slots(world).Occupied.Count(), tile.StoreGoldLinkOrder));
    }
}
