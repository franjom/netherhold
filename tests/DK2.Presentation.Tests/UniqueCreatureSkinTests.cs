// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art.Kmf;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Q681: who wears the <c>unique_</c> textures (<c>0x004879C1</c>, <c>0x0048E0D0</c>) and which names they are
/// (<c>0x0059A3CA</c>).</summary>
public sealed class UniqueCreatureSkinTests
{
    private const byte Knight = 13, UniqueTroll = 35;
    private static readonly PlayerId Keeper = new PlayerId(3);
    private static readonly TilePos Start = new TilePos(5, 5);

    [InstallFact]
    public void AUniqueKindAMercenaryAndAHeroPortalArrivalWearIt()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        Assert.Equal("Unique Troll", database.CreatureById(UniqueTroll).Name);
        WorldState world = Open(database);
        CreatureState unique = world.SpawnCreature(database, UniqueTroll, Keeper, Start);
        CreatureState knight = world.SpawnCreature(database, Knight, Keeper, Start);
        CreatureState marked = world.SpawnCreature(database, Knight, Keeper, Start);
        CreatureState hired = world.SpawnCreature(database, Knight, Keeper, Start);
        CreatureState joined = world.SpawnCreature(database, Troll(database), Keeper, Start);
        marked.IsMercenary = true;
        hired.PortalEntranceTile = PortalTile(world, database, RoomTypeId.HeroPortal, 40);
        joined.PortalEntranceTile = PortalTile(world, database, RoomTypeId.Portal, 60);

        var worn = new WorldView(database).Creatures(world).ToDictionary(c => c.Id, c => c.UniqueSkin);
        Assert.Equal((true, false, true, true, false),
            (worn[unique.Id], worn[knight.Id], worn[marked.Id], worn[hired.Id], worn[joined.Id]));
    }

    /// <summary>The body is a new thing whose selector starts at 0 (<c>0x004B3728</c>).</summary>
    [InstallFact]
    public void ABodyWearsTheOrdinarySkin()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        WorldState world = Open(database);
        CreatureState unique = world.SpawnCreature(database, UniqueTroll, Keeper, Start);
        Assert.True(UniqueCreatureSkin.Wears(world, database, unique));
        unique.Dk2StateId = -1;
        Assert.Equal(CreatureActivity.Dead, unique.Activity);
        Assert.False(UniqueCreatureSkin.Wears(world, database, unique));
    }

    [Fact]
    public void TheUniqueRowNamesTheOwnTexturesAndNotTheEnvironment()
    {
        KmfMaterial[] materials =
        [
            new KmfMaterial("skin", ["trollfrnt", "second"], KmfMaterial.EnvironmentMapFlag, 0f, 0.5f, "Shine"),
            new KmfMaterial("bare", [], 0, 0f, 0f, ""),
        ];
        var passes = new List<ObjectPass>();
        ObjectModelPasses.Build(materials, 2, null, passes, uniqueSkin: true);
        Assert.Equal(["unique_trollfrnt", "", "Shine"], passes.Select(pass => pass.Look.Texture));
        ObjectModelPasses.Build(materials, 2, null, passes);
        Assert.Equal(["trollfrnt", "", "Shine"], passes.Select(pass => pass.Look.Texture));
    }

    /// <summary>What hangs from the Hand takes the creature's row (<c>0x0040D7CF</c>).</summary>
    [InstallFact]
    public void AHeldUniqueCreatureHangsInItsOwnSkin()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        using var art = DK2.Art.InstallArtProvider.Open(Dk2InstallGate.Path, database);
        Assert.All(Hanging(art, database, UniqueTroll), name => Assert.StartsWith("unique_", name));
        Assert.DoesNotContain(Hanging(art, database, Troll(database)), name => name.StartsWith("unique_", StringComparison.Ordinal));
    }

    private static byte Troll(GameDatabase database)
    {
        return database.CreatureByName("Troll")!.CreatureId;
    }

    private static List<string> Hanging(DK2.Art.InstallArtProvider art, GameDatabase database, byte type)
    {
        WorldState world = Open(database);
        CreatureState creature = world.SpawnCreature(database, type, Keeper, Start);
        world.Player(Keeper).Hand.Add(HandItem.Of(creature));
        var frame = new HudFrame();
        new HeldCreatureDangle().Build(art, world, database, Keeper, 100, 100, 480, 1f, 0, frame);
        List<string> names = [.. frame.Draws.ToArray().Select(draw => draw.Image.Path!)];
        Assert.NotEmpty(names);
        return names;
    }

    private static int PortalTile(WorldState world, GameDatabase database, RoomTypeId type, int index)
    {
        world.TileAtIndex(index).TerrainId = database.RoomsByTerrain.First(pair => pair.Value.TypeId == type).Key;
        return index;
    }

    private static WorldState Open(GameDatabase database)
    {
        byte path = database.Terrain.Values.First(terrain => terrain.Name == "Dirt Path").TerrainId;
        return WorldState.FromMap(database, new LevelMap(16, 16,
            [.. Enumerable.Repeat(new MapTile(path, 0, 0, 0), 256)]), [PlayerIds.Neutral, Keeper.Value]);
    }
}
