// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>What <see cref="WorldSnapshot.LoadGame"/> does to rooms: DK2's load makes them anew row by row
/// (<c>0x0044F4C0</c>) and runs the level start's furniture walk and trestle sweep again (<c>0x0050B48D</c>).
/// <see cref="WorldSnapshot.FromBytes"/> stays an exact copy.</summary>
public sealed class LoadedRoomsTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = Keeper + 1;
    private const byte Lair = HeroLairRules.HeroLairTerrainId;

    private static GameDatabase Database(RoomTypeId? notBuildable = null)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        return new GameDatabase(
            basis.Terrain.Values.Append(basis.TerrainById(Dk2TerrainFixture.DirtPath) with { TerrainId = Lair, Name = "Hero Lair" }),
            basis.Rooms.Values.Select(r => r.TypeId == notBuildable ? r with { Flags = r.Flags & ~RoomFlags.Buildable } : r),
            basis.Creatures.Values, basis.Variables, objects: basis.Objects.Values.Append(
                basis.ObjectById(Dk2TerrainFixture.GoblinBedObjectId)! with { ObjectId = HeroLairRules.TrestleObjectId, Name = "Hero Armoury Trestle" }));
    }

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(db, Dk2TerrainFixture.Map(30, 30), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
    }

    private static void Build(GameDatabase db, WorldState world, RoomTypeId type, int x, int y, int width = 1, int height = 1, byte owner = Keeper)
    {
        for (int i = 0; i < width * height; i++)
        {
            int tileIndex = ((y + (i / width)) * world.Width) + x + (i % width);
            ref TileState tile = ref world.TileAtIndex(tileIndex);
            (byte terrain, PlayerId before) = (tile.TerrainId, tile.OwnerPlayerId);
            RoomRules.Place(db, ref tile, db.Room(type), owner);
            SlabChain.Changed(world, db, tileIndex, terrain, before);
        }
    }

    private static List<int> Listed(GameDatabase db, WorldState world, byte owner)
    {
        return [.. RoomLists.Of(world, db, new PlayerId(owner)).Select(r => r.TileIndices.Min())];
    }

    private sealed class Order : IRoomTickStep
    {
        public string Name
        {
            get
            {
                return "order";
            }
        }

        public List<int> Seen { get; } = [];

        public bool Applies(SimulationContext context, RoomInstance room)
        {
            return true;
        }

        public void Tick(SimulationContext context, RoomInstance room)
        {
            Seen.Add(room.TileIndices.Min());
        }

        public void Execute(SimulationContext context)
        {
            RoomTickSystem.RunAlone(context, this);
        }
    }

    private static List<int> Ticked(GameDatabase db, WorldState world)
    {
        var order = new Order();
        new GameSimulation(db, world, 1, [new RoomTickSystem(order)]).Tick();
        return order.Seen;
    }

    private static List<ObjectState> Pieces(WorldState world, int type)
    {
        return [.. world.Objects.Where(o => o.AutoPlaced && o.ObjectTypeId == type)];
    }

    /// <summary>Built and captured out of map order. One room is a U whose right arm starts after the room between its
    /// arms: a new map's load would place it by that arm (0x004ED320), a saved game's by its first tile.</summary>
    [Fact]
    public void BothListsRunFromTheLastRoomOnTheMapToTheFirstAfterALoad()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        int At(int x, int y)
        {
            return (y * world.Width) + x;
        }

        Build(db, world, RoomTypeId.Treasury, 20, 20);
        Build(db, world, RoomTypeId.Treasury, 5, 5);
        Build(db, world, RoomTypeId.Treasury, 6, 5);
        Build(db, world, RoomTypeId.Treasury, 7, 5);
        Build(db, world, RoomTypeId.Treasury, 7, 4);
        Build(db, world, RoomTypeId.Treasury, 5, 4);
        Build(db, world, RoomTypeId.Lair, 6, 4);
        Build(db, world, RoomTypeId.Treasury, 12, 12, owner: Rival);
        Build(db, world, RoomTypeId.Treasury, 3, 9);
        Build(db, world, RoomTypeId.Treasury, 20, 2, owner: Rival);
        RoomHealthRules.Apply(world, db, RoomIndex.RoomAt(world, db, At(3, 9))!, -1_000_000, Rival);
        Assert.Equal([At(3, 9), At(20, 2), At(12, 12)], Listed(db, world, Rival));
        Assert.Equal([At(6, 4), At(5, 4), At(20, 20)], Listed(db, world, Keeper));
        byte[] save = WorldSnapshot.ToBytes(new GameSimulation(db, world, 7, []));

        WorldState exact = WorldSnapshot.FromBytes(save, db, []).World, loaded = WorldSnapshot.LoadGame(save, db, []).World;

        Assert.Equal([At(3, 9), At(20, 2), At(12, 12)], Listed(db, exact, Rival));
        Assert.Equal([At(12, 12), At(3, 9), At(20, 2)], Listed(db, loaded, Rival));
        Assert.Equal([At(20, 20), At(6, 4), At(5, 4)], Listed(db, loaded, Keeper));
        Assert.Equal([At(20, 20), At(12, 12), At(3, 9), At(6, 4), At(5, 4), At(20, 2)], Ticked(db, loaded));

        // The next room stands in front of them all.
        Build(db, loaded, RoomTypeId.Treasury, 25, 2);
        Assert.Equal(At(25, 2), Listed(db, loaded, Keeper)[0]);
        Assert.Equal(At(25, 2), Ticked(db, loaded)[0]);
    }

    [Fact]
    public void ACreaturesReturnRoomStillNamesItsRoomAfterALoad()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Build(db, world, RoomTypeId.Treasury, 20, 20);
        Build(db, world, RoomTypeId.Lair, 5, 5);
        Build(db, world, RoomTypeId.Treasury, 10, 10);
        CreatureState bound = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(2, 2));
        bound.ReturnRoom = new RoomReference(world.Tile(20, 20).RoomListPosition, new TilePos(20, 20));
        RoomRules.Place(db, ref world.Tile(25, 25), db.Room(RoomTypeId.Treasury), Keeper);   // a room with no list position yet
        CreatureState free = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(2, 2));

        WorldState loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(new GameSimulation(db, world, 7, [])), db, []).World;

        RoomReference kept = loaded.Creatures.Single(c => c.Id == bound.Id).ReturnRoom;
        Assert.Equal(new RoomReference(loaded.Tile(20, 20).RoomListPosition, new TilePos(20, 20)), kept);
        Assert.NotEqual(bound.ReturnRoom, kept);
        Assert.Equal(RoomReference.None, loaded.Creatures.Single(c => c.Id == free.Id).ReturnRoom);
    }

    /// <summary>The walk goes player by player, down the lists the load has just made; what was not furniture stays.</summary>
    [Fact]
    public void ALoadMakesTheFurnitureAgainDownEachKeepersNewList()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Build(db, world, RoomTypeId.Hatchery, 20, 20, 3, 3, Rival);
        Build(db, world, RoomTypeId.Hatchery, 12, 12, 3, 3);
        Build(db, world, RoomTypeId.Hatchery, 4, 4, 3, 3);
        ObjectState dropped = world.SpawnObject(db, Dk2TerrainFixture.SpellBookObjectId, Keeper, (5 * world.Width) + 5)!;
        var sim = new GameSimulation(db, world, 7, []);
        List<ObjectState> before = Pieces(world, HatcheryRules.CoopObjectId);
        byte[] save = WorldSnapshot.ToBytes(sim);

        GameSimulation exact = WorldSnapshot.FromBytes(save, db, []), loaded = WorldSnapshot.LoadGame(save, db, []);

        Assert.Equal(before.Select(o => o.Id), Pieces(exact.World, HatcheryRules.CoopObjectId).Select(o => o.Id));
        List<ObjectState> made = Pieces(loaded.World, HatcheryRules.CoopObjectId);
        Assert.Equal(before.Count, made.Count);
        Assert.Empty(made.Select(o => o.Id).Intersect(before.Select(o => o.Id)));
        Assert.Equal([20, 12, 4], made.OrderBy(o => o.Id).Select(o => loaded.World.TilePosition(o.TileIndex).Y / 4 * 4).Distinct());
        Assert.Contains(loaded.World.Objects, o => o.Id == dropped.Id && o.TileIndex == dropped.TileIndex);

        // Each coop draws random(4) on the saved stream.
        foreach (ObjectState _ in made)
        {
            exact.Rng.NextInt(4);
        }

        Assert.Equal(exact.Rng.SaveState(), loaded.Rng.SaveState());
    }

    /// <summary>Bodies, stored crates and workers keep to a tile, not to a piece of furniture, and the level start's walk
    /// leaves out the tile-change slot: nothing of them moves while the crypts and machines are made anew.</summary>
    [Fact]
    public void BodiesCratesAndWorkersKeepTheirPlacesWhenTheFurnitureIsMadeAgain()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Build(db, world, RoomTypeId.Graveyard, 4, 4, 5, 5);
        Build(db, world, RoomTypeId.Workshop, 14, 4, 5, 5);
        int crypt = (6 * world.Width) + 6, shelf = (6 * world.Width) + 16;
        CreatureState body = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(6, 6));
        body.GraveyardSlot = crypt;
        body.BodyOwnerPlayerId = new PlayerId(Keeper);
        CreatureState worker = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(15, 5));
        worker.JobTileIndex = shelf;
        ObjectState crate = world.SpawnObject(db, Dk2TerrainFixture.SpellBookObjectId, Keeper, shelf)!;
        crate.StoredRoomAnchorTileIndex = shelf;
        byte[] save = WorldSnapshot.ToBytes(new GameSimulation(db, world, 7, []));
        int[] furniture = [.. world.Objects.Where(o => o.AutoPlaced).Select(o => o.Id)];

        WorldState loaded = WorldSnapshot.LoadGame(save, db, []).World;

        Assert.NotEmpty(furniture);
        Assert.DoesNotContain(loaded.Objects, o => furniture.Contains(o.Id));
        CreatureState kept = loaded.Creatures.Single(c => c.Id == body.Id);
        Assert.Equal((crypt, new PlayerId(Keeper), body.Tile), (kept.GraveyardSlot, kept.BodyOwnerPlayerId, kept.Tile));
        Assert.Equal(shelf, loaded.Creatures.Single(c => c.Id == worker.Id).JobTileIndex);
        ObjectState stored = loaded.Objects.Single(o => o.Id == crate.Id);
        Assert.Equal((shelf, shelf), (stored.TileIndex, stored.StoredRoomAnchorTileIndex));
    }

    [Fact]
    public void ARoomTypeThatCannotBeBuiltKeepsItsPiecesOnALoad()
    {
        GameDatabase db = Database(notBuildable: RoomTypeId.Hatchery);
        WorldState world = World(db);
        Build(db, world, RoomTypeId.Hatchery, 4, 4, 3, 3);
        ObjectState coop = world.SpawnObject(db, HatcheryRules.CoopObjectId, Keeper, (5 * world.Width) + 5)!;
        coop.AutoPlaced = true;
        var sim = new GameSimulation(db, world, 7, []);
        int[] before = [.. Pieces(world, HatcheryRules.CoopObjectId).Select(o => o.Id)];

        GameSimulation loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(sim), db, []);

        Assert.Equal(before, Pieces(loaded.World, HatcheryRules.CoopObjectId).Select(o => o.Id));
        Assert.Equal(sim.Rng.SaveState(), loaded.Rng.SaveState());
    }

    /// <summary>The sweep has no restore test (<c>0x0050C4E6</c>): a tile whose draw failed at the start draws again on
    /// every load, after the furniture.</summary>
    [Fact]
    public void ALoadDrawsForTheHeroLairsTrestlesAfterTheFurniture()
    {
        GameDatabase db = Database();
        for (uint seed = 1; seed < 1000; seed++)
        {
            WorldState world = World(db);
            Build(db, world, RoomTypeId.Hatchery, 4, 4, 3, 3);
            for (int i = 0; i < 9; i++)
            {
                world.Tile(20 + (i % 3), 20 + (i / 3)).TerrainId = Lair;
            }

            var sim = new GameSimulation(db, world, seed, []);
            byte[] save = WorldSnapshot.ToBytes(sim);
            var stream = SimRandom.Restore(sim.Rng.SaveState());
            bool wrongOrder = stream.NextInt(4) == 0;
            for (int i = 1; i < Pieces(world, HatcheryRules.CoopObjectId).Count; i++)
            {
                stream.NextInt(4);
            }

            if (world.Objects.Any(o => o.ObjectTypeId == HeroLairRules.TrestleObjectId) || wrongOrder || stream.NextInt(4) != 0)
            {
                continue;
            }

            GameSimulation loaded = WorldSnapshot.LoadGame(save, db, []);
            ObjectState trestle = Assert.Single(loaded.World.Objects, o => o.ObjectTypeId == HeroLairRules.TrestleObjectId);
            Assert.Equal(stream.NextInt(0x800), trestle.Heading);
            Assert.Equal(stream.SaveState(), loaded.Rng.SaveState());
            return;
        }

        Assert.Fail("no seed draws the trestle on the load only");
    }

    /// <summary>A save read exactly goes on as the run that made it; the same save loaded twice gives one game.</summary>
    [Fact]
    public void AnExactCopyContinuesTheRunAndTwoLoadsAgree()
    {
        GameDatabase db = Database();
        WorldState world = World(db);
        Build(db, world, RoomTypeId.Hatchery, 12, 12, 3, 3);
        Build(db, world, RoomTypeId.TrainingRoom, 4, 4, 5, 5);
        world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 5));
        var sim = new GameSimulation(db, world, 7);
        sim.Run(20);
        byte[] save = WorldSnapshot.ToBytes(sim);
        ulong saved = sim.StateHash();

        GameSimulation exact = WorldSnapshot.FromBytes(save, db), first = WorldSnapshot.LoadGame(save, db), second = WorldSnapshot.LoadGame(save, db);

        Assert.Equal(saved, exact.StateHash());
        Assert.NotEqual(saved, first.StateHash());
        Assert.Equal(first.StateHash(), second.StateHash());
        foreach (GameSimulation each in new[] { sim, exact, first, second })
        {
            each.Run(40);
        }

        Assert.Equal(sim.StateHash(), exact.StateHash());
        Assert.Equal(first.StateHash(), second.StateHash());

        // A loaded game's own save is exact too.
        Assert.Equal(first.StateHash(), WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(first), db).StateHash());
    }
}
