// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A felled creature's gold (<c>0x0048F930</c>) lies at drawn points of its tile, not at the tile (Q1511).</summary>
public sealed class DroppedGoldPointTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static WorldState Open()
    {
        return WorldState.FromMap(Db, Dk2TerrainFixture.Map(20, 20), [Keeper]);
    }

    private static List<ObjectState> Fell(WorldState world, int gold, SimRandom rng)
    {
        CreatureState goblin = world.SpawnCreature(Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 6));
        goblin.GoldHeld = gold;
        FloorGold.DropFrom(world, Db, goblin, rng);
        return [.. world.Objects.Where(o => o.ObjectTypeId == FloorGold.FloorGoldObjectId).OrderBy(o => o.Id)];
    }

    [Theory]
    [InlineData(999, 1)]
    [InlineData(2500, 2)]
    [InlineData(3000, 3)]
    public void EachPileLiesAtItsOwnDrawnPoint_XThenY(int gold, int count)
    {
        SimRandom used = new SimRandom(0x1511), oracle = new SimRandom(0x1511);
        List<ObjectState> piles = Fell(Open(), gold, used);

        Assert.Equal(count, piles.Count);
        foreach (ObjectState pile in piles)
        {
            int x = oracle.NextInt(0x1000), y = oracle.NextInt(0x1000);
            Assert.Equal(((5 << 12) + x, (6 << 12) + y, 0x3000), (pile.PosX, pile.PosY, pile.PosZ));
            Assert.Equal((Math.Min(y / 0x555, 2) * 3) + Math.Min(x / 0x555, 2), pile.Cell);
            Assert.Equal(new TilePos(5, 6), new TilePos(pile.TileIndex % 20, pile.TileIndex / 20));
        }

        Assert.Equal(oracle.SaveState(), used.SaveState());
    }

    /// <summary>What a possessed creature's strike measures to (<c>0x005162E0</c>, <c>0x00516670</c>).</summary>
    [Fact]
    public void ThePossessedReachMeasuresToThatPoint()
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Possessor());
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int i = 0; i < world.Width * world.Height; i++)
        {
            world.TileAtIndex(i).TerrainId = Dk2TerrainFixture.DirtPath;
        }

        // A drop near the west edge of its tile: in reach from the west at its point, out of reach at the centre.
        ulong seed = 1;
        while (new SimRandom(seed).NextInt(0x1000) > 0x100)
        {
            seed++;
        }

        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 6));
        goblin.GoldHeld = 500;
        FloorGold.DropFrom(world, db, goblin, new SimRandom(seed));
        world.RemoveCreature(goblin.Id);
        ObjectState pile = world.Objects.Single(o => o.ObjectTypeId == FloorGold.FloorGoldObjectId);

        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(4, 6));
        me.Possessed = true;
        me.Heading = 0x200;
        world.Player(Keeper).PossessedCreatureId = me.Id;
        int reach = db.CreatureById(me.CreatureTypeId).FootprintRadius.Raw * 6 / 5, edge = 0;
        while (((long)(edge + 1) * (edge + 1) >> 12) <= reach)
        {
            edge++;
        }

        me.PosX = pile.PosX - edge;
        me.PosY = pile.PosY;
        Assert.True(CreatureState.CentreOf(5) - me.PosX > edge);
        var sim = new GameSimulation(db, world, 1, [new PossessionSystem()]);
        sim.Tick();
        sim.Tick();
        sim.Tick(InputFrame.Of(new ActPossessedCreatureCommand(Keeper, new PossessionAim(
            new FpPosition3(new Fp32(me.PosX), new Fp32(me.PosY), new Fp32(Fp32.One + me.PosZ)), new Dk2Angle(0x200), new Dk2Angle(0x200)),
            true, new PossessedSlot(0))));

        Assert.True(me.GoldHeld > 0);
    }

    /// <summary><c>0x004510C0</c>: gold a miner cannot hold joins a pile less than 0x40 from its point only.</summary>
    [Theory]
    [InlineData(0x3F, 1)]
    [InlineData(0x40, 2)]
    public void AMinersOverflowJoinsAScatteredPileOnlyBesideItsPoint(int away, int piles)
    {
        WorldState world = Open();
        ObjectState pile = Fell(world, 500, new SimRandom(0x1511)).Single();
        pile.Cell = 4;
        pile.PosX = (5 << 12) + 0x7FF + away;
        pile.PosY = (6 << 12) + 0x7FF;

        Dk2TerrainFixture.PutDown(world, Db, pile.TileIndex, 4, 100);

        Assert.Equal(piles, world.Objects.Count(o => o.ObjectTypeId == FloorGold.FloorGoldObjectId));
        Assert.Equal(piles == 1 ? 600 : 500, pile.GoldHeld);
    }
}
