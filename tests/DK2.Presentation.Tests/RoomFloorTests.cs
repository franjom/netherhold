// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>DK2's room floors and liquid beds (floor-and-terrain-pieces.md §4 and §6), on rooms
/// carved into the shipped Level 1: quadrants NW, NE, SE, SW.</summary>
public class RoomFloorTests
{
    private const int NW = 0, NE = 1, SE = 2, SW = 3;
    private const int X0 = 10, Y0 = 10;

    private sealed record Room(GameDatabase Database, WorldState World, WorldView View);

    /// <summary>A room <paramref name="width"/> by <paramref name="height"/> inside a ring of
    /// Reinforced Wall, owned by player 3, its top-left tile at (X0 + 1, Y0 + 1).</summary>
    private static Room Carve(RoomTypeId type, int width, int height)
    {
        string dir = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.Load(dir);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(dir, "Level1")!;
        var world = WorldState.FromMap(db, map, [0, 1]);
        byte wall = db.Terrain.Values.Single(t => t.Name == "Reinforced Wall").TerrainId;
        byte floor = db.Room(type).TerrainId;
        for (int y = Y0; y <= Y0 + height + 1; y++)
        {
            for (int x = X0; x <= X0 + width + 1; x++)
            {
                bool ring = x == X0 || x == X0 + width + 1 || y == Y0 || y == Y0 + height + 1;
                world.Tile(x, y).TerrainId = ring ? wall : floor;
                world.Tile(x, y).OwnerPlayerId = 3;
            }
        }

        return new Room(db, world, new WorldView(db));
    }

    private static PieceSet Floor(Room room, int x, int y)
    {
        return room.View.TileAt(room.World, x, y).RoomFloor;
    }

    /// <summary>The top-left corner: an outer corner NW (piece 1), the two edges beside it (piece
    /// 0) and an interior quarter SE (piece 3), each turned by its table rotation plus its quadrant.</summary>
    [InstallFact]
    public void ACornerTileDrawsAnOuterCornerTwoEdgesAndAnInteriorQuarter()
    {
        PieceSet floor = Floor(Carve(RoomTypeId.Treasury, 3, 4), X0 + 1, Y0 + 1);

        Assert.False(floor.HasWhole);
        Assert.Equal((1, 3), (floor.QuarterPiece(NW), floor.QuarterRotation(NW)));
        Assert.Equal((0, 0), (floor.QuarterPiece(NE), floor.QuarterRotation(NE)));
        Assert.Equal((3, 2), (floor.QuarterPiece(SE), floor.QuarterRotation(SE)));
        Assert.Equal((0, 3), (floor.QuarterPiece(SW), floor.QuarterRotation(SW)));
    }

    /// <summary>A tile inside a room's wall but beside another room tile's missing corner takes an
    /// inner corner (piece 2): here the room is an L, and the tile at its bend lacks only its SE.</summary>
    [InstallFact]
    public void TheBendOfAnLTakesAnInnerCorner()
    {
        Room room = Carve(RoomTypeId.Treasury, 3, 3);
        room.World.Tile(X0 + 3, Y0 + 3).TerrainId =
            room.Database.Terrain.Values.Single(t => t.Name == "Reinforced Wall").TerrainId;

        PieceSet floor = Floor(room, X0 + 2, Y0 + 2);
        Assert.Equal((2, 3), (floor.QuarterPiece(SE), floor.QuarterRotation(SE)));
        Assert.Equal((3, 0), (floor.QuarterPiece(NW), floor.QuarterRotation(NW)));
    }

    /// <summary>A Treasury's interior tile is a floor slot and draws the centre piece 9 whole.</summary>
    [InstallFact]
    public void AnInteriorTreasuryTileDrawsTheCentrePiece()
    {
        PieceSet floor = Floor(Carve(RoomTypeId.Treasury, 3, 4), X0 + 2, Y0 + 2);

        Assert.True(floor.HasWhole);
        Assert.False(floor.HasQuarters);
        Assert.Equal((9, 0), (floor.WholePiece, floor.WholeRotation));
    }

    /// <summary>A Guard Room's floor slots are one parity of a checkerboard: an interior tile of
    /// the other parity draws four interior quarters, each turned by its quadrant.</summary>
    [InstallFact]
    public void AGuardRoomsOffParityInteriorTileDrawsFourInteriorQuarters()
    {
        Room room = Carve(RoomTypeId.GuardRoom, 5, 5);
        int centres = 0;
        for (int y = Y0 + 2; y <= Y0 + 4; y++)
        {
            for (int x = X0 + 2; x <= X0 + 4; x++)
            {
                PieceSet floor = Floor(room, x, y);
                if (floor.HasWhole) { centres++; continue; }
                for (int q = 0; q < 4; q++)
                {
                    Assert.Equal((3, q), (floor.QuarterPiece(q), floor.QuarterRotation(q)));
                }
            }
        }

        // The leftmost slot (X0 + 2, Y0 + 2) sets the parity: five of the nine.
        Assert.Equal(5, centres);
        Assert.True(Floor(room, X0 + 2, Y0 + 2).HasWhole);
    }

    /// <summary>A Work Shop slot whose position hash picks the empty object 46 draws no centre.</summary>
    [InstallFact]
    public void AWorkShopSlotOfTheEmptyObjectDrawsNoCentre()
    {
        Room room = Carve(RoomTypeId.Workshop, 7, 7);
        RoomDef shop = room.Database.Room(RoomTypeId.Workshop);
        int empty = 0, centres = 0;
        for (int y = Y0 + 2; y <= Y0 + 6; y++)
        {
            for (int x = X0 + 2; x <= X0 + 6; x++)
            {
                if (((x + y) & 1) != ((X0 + 2 + Y0 + 2) & 1))
                {
                    continue;
                }

                bool isEmpty = shop.ObjectIds[AutoFurnitureRules.Choice(x, y, 3)] == 46;
                Assert.Equal(!isEmpty, Floor(room, x, y).HasWhole);
                if (isEmpty)
                {
                    empty++;
                }
                else
                {
                    centres++;
                }
            }
        }

        Assert.True(empty > 0 && centres > 0, $"{empty} empty, {centres} centres: the hash picked one kind only");
    }

    [InstallFact]
    public void PlainTerrainHasNoRoomFloor()
    {
        Room room = Carve(RoomTypeId.Treasury, 3, 4);
        Assert.True(Floor(room, X0, Y0).IsEmpty);
        Assert.Null(room.View.TileAt(room.World, X0, Y0).RoomKeys);
    }

    /// <summary>Level 20's Hero Gate Final (<c>0x004464C0</c>, codes <c>0x0066DCC8</c>; walls <c>0x00445BD0</c>): every tile
    /// draws the piece of its place, the cap stands at (1, 5), and the walls ask no neighbour.</summary>
    [InstallFact]
    public void TheFinalHeroGateDrawsItsOwnLayout()
    {
        (WorldState world, WorldView view) = Level("Level20");
        RoomDef final = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level20").Room(RoomTypeId.HeroGateFinal);
        byte gate = final.TerrainId;
        var tiles = new List<TilePos>();
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                if (world.Tile(x, y).TerrainId == gate)
                {
                    tiles.Add(new TilePos(x, y));
                }
            }
        }

        Assert.Equal(16, tiles.Count);
        int x0 = tiles.Min(t => t.X), y0 = tiles.Min(t => t.Y);
        TileView At(int dx, int dy)
        {
            return view.TileAt(world, x0 + dx, y0 + dy);
        }

        (int, int) Whole(int dx, int dy)
        {
            PieceSet floor = At(dx, dy).RoomFloor;
            return (floor.WholePiece, floor.WholeRotation);
        }

        for (int dy = 0; dy < 5; dy++)
        {
            Assert.Equal((2, 0), Whole(0, dy));
            Assert.Equal((dy == 0 ? 0 : 1, 0), Whole(1, dy));
            Assert.Equal((2, 2), Whole(2, dy));
        }

        Assert.Equal((8, 0), Whole(1, 5));
        Assert.Equal(FrontEndAssets.EntranceCap(final.Name), At(1, 5).ExtraRoomPiece);
        Assert.True(At(1, 4).ExtraRoomPiece.IsEmpty);

        // Rotation → piece, by place.
        Assert.Equal([(0, 6), (3, 6)], Walls(At(0, 0)));
        Assert.Equal([(3, 6)], Walls(At(0, 2)));
        Assert.Equal([(2, 3), (3, 6)], Walls(At(0, 4)));
        Assert.Equal([(0, 4)], Walls(At(1, 0)));
        Assert.Empty(Walls(At(1, 3)));
        Assert.Equal([(0, 5), (2, 5)], Walls(At(1, 5)));
        Assert.Equal([(0, 6), (1, 6)], Walls(At(2, 0)));
        Assert.Equal([(1, 6), (2, 7)], Walls(At(2, 4)));

        static List<(int, int)> Walls(TileView tile)
        {
            return [.. Enumerable.Range(0, 4).Where(tile.Walls.HasWall)
                .Select(side => (tile.Walls.WholeRotation(side), tile.Walls.WholePiece(side)))];
        }
    }

    /// <summary>A gate that a level script collapsed (<c>0x004E91A6</c>) takes its floor from the destroyed set
    /// (<c>0x00446823</c>) at the same number and rotation; a 3×1 gate's walls stay intact.</summary>
    [InstallTheory]
    [InlineData("Level8", RoomTypeId.HeroGate2By2, 19, 15)]
    [InlineData("Level20", RoomTypeId.HeroGate3By1, 46, 11)]
    public void ACollapsedHeroGateDrawsItsDestroyedFloor(string level, RoomTypeId type, int x, int y)
    {
        (WorldState world, WorldView view) = Level(level);
        var at = new TilePos(x, y);
        TileView intact = view.TileAt(world, at.X, at.Y);
        Assert.True(intact.RoomFloor.HasWhole);
        string name = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, level).Room(type).Name;
        Assert.Equal(AssetCatalogue.RoomPiece(name, intact.RoomFloor.WholePiece), intact.RoomKeys!.Piece(intact.RoomFloor.WholePiece));

        world.Tile(at.X, at.Y).RoomRuined = true;
        TileView ruined = view.TileAt(world, at.X, at.Y);
        Assert.Equal(AssetCatalogue.DestroyedGatePiece(name, intact.RoomFloor.WholePiece), ruined.RoomKeys!.Piece(ruined.RoomFloor.WholePiece));
        Assert.Equal(intact.RoomFloor.WholeRotation, ruined.RoomFloor.WholeRotation);
        Assert.Equal(type == RoomTypeId.HeroGate2By2, intact.Walls.IsEmpty);
        Assert.Equal(intact.Walls, ruined.Walls);
    }

    /// <summary>The Final gate's walls are the room's own (<c>0x00445BD0</c>-<c>0x0044611D</c>): each takes the gate
    /// tile's light and no tag, unlike a common room wall, which shows the tile behind it.</summary>
    [InstallFact]
    public void TheFinalHeroGatesWallsTakeTheRoomsLightAndNoTag()
    {
        (WorldState world, WorldView view) = Level("Level20");
        byte gate = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level20").Room(RoomTypeId.HeroGateFinal).TerrainId;
        var tiles = new TileView[world.Width * world.Height];
        int corner = -1;
        for (int i = 0; i < tiles.Length; i++)
        {
            tiles[i] = view.TileAt(world, i % world.Width, i / world.Width);
            corner = corner < 0 && world.TileAtIndex(i).TerrainId == gate ? i : corner;
        }

        var builder = new TerrainTileBuilder(new TerrainTileBuilderTests.FakePieces(), world.Width, world.Height, null, true);
        var geometry = new TerrainTileGeometry();
        builder.Prepare(corner % world.Width, corner / world.Width, tiles, geometry);
        builder.Build(geometry);

        Assert.Equal([0, 0, 3], geometry.Pieces.Select(p => p.Rotation));
        Assert.All(geometry.Pieces, p => Assert.Equal(new System.Numerics.Vector2(-1, corner), p.StateSource));
    }

    /// <summary>The Mana Vault's floor (<c>0x0043FE59</c>-<c>0x0043FEAD</c>): plain while neutral, else the claimed piece.</summary>
    [InstallFact]
    public void AManaVaultTileDrawsAFloorByItsOwner()
    {
        (WorldState world, WorldView view) = Level("Level14");
        int found = -1;
        for (int i = 0; i < world.Width * world.Height && found < 0; i++)
        {
            found = world.TileAtIndex(i).TerrainId == AssetCatalogue.ManaVaultTerrainId ? i : -1;
        }

        Assert.True(found >= 0);
        int x = found % world.Width, y = found / world.Width;
        world.Tile(x, y).OwnerPlayerId = PlayerIds.Neutral;
        TileView free = view.TileAt(world, x, y);
        Assert.True(free.Pieces.HasFloor);
        Assert.False(free.Pieces.HasClaimedFloor);
        world.Tile(x, y).OwnerPlayerId = PlayerIds.FirstKeeper;
        TileView claimed = view.TileAt(world, x, y);
        Assert.True(claimed.Pieces.HasClaimedFloor);
        Assert.False(claimed.Pieces.HasFloor);
        Assert.False(claimed.PieceKeys!.ClaimedFloor.IsEmpty);
    }

    /// <summary>The built vault tile holds one floor piece: MANA_VAULT's while neutral, MANA_VAULT_CLAIMED's for a player.</summary>
    [InstallTheory]
    [InlineData(PlayerIds.Neutral, false)]
    [InlineData(PlayerIds.FirstKeeper, true)]
    public void AManaVaultTileBuildsOneFloorPieceByItsOwner(byte owner, bool claimed)
    {
        (WorldState world, WorldView view) = Level("Level14");
        int vault = Enumerable.Range(0, world.Width * world.Height)
            .First(i => world.TileAtIndex(i).TerrainId == AssetCatalogue.ManaVaultTerrainId);
        world.TileAtIndex(vault).OwnerPlayerId = owner;
        TileView[] tiles = [.. Enumerable.Range(0, world.Width * world.Height)
            .Select(i => view.TileAt(world, i % world.Width, i / world.Width))];
        var pieces = new TerrainTileBuilderTests.FakePieces();
        var builder = new TerrainTileBuilder(pieces, world.Width, world.Height);
        var geometry = new TerrainTileGeometry();
        builder.Prepare(vault % world.Width, vault / world.Width, tiles, geometry);
        builder.Build(geometry);

        TerrainPieceKeys keys = tiles[vault].PieceKeys!;
        Assert.Same(pieces.Piece(claimed ? keys.ClaimedFloor : keys.Floor), Assert.Single(geometry.Pieces).Piece);
    }

    /// <summary>A 3×3 Portal (<c>0x004EF730</c>, <c>0x00446140</c>): each tile one whole piece,
    /// PORTAL dx + 3·dy from the north-west tile, unturned.</summary>
    [InstallFact]
    public void APortalTileDrawsThePieceOfItsPlaceInTheThreeByThree()
    {
        Room room = Carve(RoomTypeId.Portal, 3, 3);
        for (int dy = 0; dy < 3; dy++)
        {
            for (int dx = 0; dx < 3; dx++)
            {
                PieceSet floor = Floor(room, X0 + 1 + dx, Y0 + 1 + dy);
                Assert.False(floor.HasQuarters);
                Assert.Equal((dx + (3 * dy), 0), (floor.WholePiece, floor.WholeRotation));
            }
        }
    }

    /// <summary>The Heart's 5×5 table (<c>0x0066DBC8</c>) from its first slab: the outer ring's
    /// corners piece 3 and edges piece 2, the inner ring's corners piece 0 and edges piece 1, and
    /// nothing at the centre, which is still the room's to draw.</summary>
    [InstallFact]
    public void TheHeartLaysItsFiveByFiveTableAndLeavesItsCentreEmpty()
    {
        Room room = Carve(RoomTypeId.DungeonHeart, 5, 5);
        (int, int) At(int dx, int dy)
        {
            PieceSet floor = Floor(room, X0 + 1 + dx, Y0 + 1 + dy);
            return (floor.WholePiece, floor.WholeRotation);
        }

        Assert.Equal((3, 3), At(0, 0));
        Assert.Equal((2, 3), At(2, 0));
        Assert.Equal((3, 1), At(4, 4));
        Assert.Equal((0, 0), At(1, 1));
        Assert.Equal((1, 3), At(1, 2));
        Assert.Equal((2, 0), At(4, 2));
        Assert.True(Floor(room, X0 + 3, Y0 + 3).IsEmpty);
        Assert.NotNull(room.View.TileAt(room.World, X0 + 3, Y0 + 3).RoomKeys);
    }

    /// <summary>A Prison (DoubleQuad, §6.4): its door tile, north of the first interior tile, draws
    /// only piece 14 in its north-west quarter; an interior tile piece 13 four times.</summary>
    [InstallFact]
    public void APrisonsDoorTileDrawsPieceFourteenAndItsInteriorPieceThirteen()
    {
        Room room = Carve(RoomTypeId.Prison, 5, 5);
        PieceSet door = Floor(room, X0 + 2, Y0 + 1);
        Assert.True(door.HasQuarter(NW));
        Assert.False(door.HasQuarter(NE) || door.HasQuarter(SE) || door.HasQuarter(SW) || door.HasWhole);
        Assert.Equal((14, 0), (door.QuarterPiece(NW), door.QuarterRotation(NW)));

        PieceSet inside = Floor(room, X0 + 3, Y0 + 3);
        for (int q = 0; q < 4; q++)
        {
            Assert.Equal((13, q), (inside.QuarterPiece(q), inside.QuarterRotation(q)));
        }
    }

    /// <summary>A DoubleQuad edge quarter with no interior neighbour takes the outer ring's piece
    /// from the inverted mask, half a turn on: on the north edge, the same edge piece 0 at rotation
    /// 0 the Normal floor gives. Its southern quarters touch the interior and take the inner ring's
    /// piece 10 at the table rotation plus the quadrant (0x00444553, 0x00444734).</summary>
    [InstallFact]
    public void ATempleNorthEdgeTileTakesTheOuterRingAboveAndTheInnerRingBelow()
    {
        Room room = Carve(RoomTypeId.Temple, 5, 5);
        PieceSet edge = Floor(room, X0 + 3, Y0 + 1);
        Assert.Equal((0, 0), (edge.QuarterPiece(NW), edge.QuarterRotation(NW)));
        Assert.Equal((0, 0), (edge.QuarterPiece(NE), edge.QuarterRotation(NE)));
        Assert.Equal((10, 0), (edge.QuarterPiece(SE), edge.QuarterRotation(SE)));
        Assert.Equal((10, 0), (edge.QuarterPiece(SW), edge.QuarterRotation(SW)));
    }

    /// <summary>The bed (<c>0x0043E440</c>): open water draws none, a pool's corner its outer corner
    /// BED1, and lava with every neighbour lava the whole BED3; both keep the liquid's keys.</summary>
    [InstallFact]
    public void ALiquidPoolsBedFollowsItsNeighbours()
    {
        Room room = Carve(RoomTypeId.Treasury, 3, 3);
        TerrainDef water = room.Database.WaterTerrain!, lava = room.Database.LavaTerrain!;
        for (int y = Y0 + 1; y <= Y0 + 3; y++)
        {
            for (int x = X0 + 1; x <= X0 + 3; x++)
            {
                room.World.Tile(x, y).TerrainId = water.TerrainId;
            }
        }

        TileView centre = room.View.TileAt(room.World, X0 + 2, Y0 + 2);
        Assert.True(centre.Bed.IsEmpty);
        Assert.NotNull(centre.BedKeys);
        Assert.Equal(LiquidSurface.Water, centre.Surface);

        // Translucent Water shows the bed under open water (0x0043E45E), and turning it off hides it again.
        int version = room.View.PreviewVersion;
        room.View.SetTranslucentWater(true);
        Assert.NotEqual(version, room.View.PreviewVersion);
        PieceSet seen = room.View.TileAt(room.World, X0 + 2, Y0 + 2).Bed;
        Assert.Equal((3, 0), (seen.WholePiece, seen.WholeRotation));
        room.View.SetTranslucentWater(false);
        Assert.True(room.View.TileAt(room.World, X0 + 2, Y0 + 2).Bed.IsEmpty);

        PieceSet corner = room.View.TileAt(room.World, X0 + 1, Y0 + 1).Bed;
        Assert.Equal((1, 1), (corner.WholePiece, corner.WholeRotation));

        for (int y = Y0 + 1; y <= Y0 + 3; y++)
        {
            for (int x = X0 + 1; x <= X0 + 3; x++)
            {
                room.World.Tile(x, y).TerrainId = lava.TerrainId;
            }
        }

        PieceSet open = room.View.TileAt(room.World, X0 + 2, Y0 + 2).Bed;
        Assert.Equal((3, 0), (open.WholePiece, open.WholeRotation));
        Assert.Equal(LiquidSurface.Lava, room.View.TileAt(room.World, X0 + 2, Y0 + 2).Surface);
    }

    /// <summary>A bridge over water (Quad, <c>0x00443910</c>) draws the Normal floor's quarters by
    /// its own mask, and over open water, as here, no bed but the water's surface.</summary>
    [InstallFact]
    public void ABridgeOverOpenWaterDrawsQuartersAndNoBed()
    {
        Room room = Carve(RoomTypeId.Treasury, 3, 3);
        TerrainDef water = room.Database.WaterTerrain!;
        byte bridge = room.Database.Room(RoomTypeId.WoodenBridge).TerrainId;
        for (int y = Y0 + 1; y <= Y0 + 3; y++)
        {
            for (int x = X0 + 1; x <= X0 + 3; x++)
            {
                room.World.Tile(x, y).TerrainId = water.TerrainId;
            }
        }

        room.World.Tile(X0 + 2, Y0 + 2).TerrainId = bridge;
        room.World.Tile(X0 + 2, Y0 + 2).Flags = BridgeRules.SpansWater;

        TileView tile = room.View.TileAt(room.World, X0 + 2, Y0 + 2);
        Assert.Equal((1, 3), (tile.RoomFloor.QuarterPiece(NW), tile.RoomFloor.QuarterRotation(NW)));
        Assert.True(tile.Bed.IsEmpty);
        Assert.Same(room.View.TileAt(room.World, X0 + 1, Y0 + 1).BedKeys, tile.BedKeys);
        Assert.Equal(LiquidSurface.Water, tile.Surface);

        // The bridge's bed takes the same option (0x0043E440 by 0x00443910).
        room.View.SetTranslucentWater(true);
        PieceSet bed = room.View.TileAt(room.World, X0 + 2, Y0 + 2).Bed;
        Assert.Equal((3, 0), (bed.WholePiece, bed.WholeRotation));

        // Over lava a bridge draws the bed but no surface (0x0043D1C5..0x0043D394).
        room.World.Tile(X0 + 2, Y0 + 2).Flags = BridgeRules.SpansLava;
        Assert.Equal(LiquidSurface.None, room.View.TileAt(room.World, X0 + 2, Y0 + 2).Surface);
    }

    [InstallFact]
    public void RuinedHeartDrawsDestroyedFloorIncludingItsCentre()
    {
        (WorldState world, WorldView view) = Level("Level8");
        ThingProjection.Place(world, GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level8"),
            GameDatabaseLoader.LoadCampaignThings(Dk2InstallGate.Path, "Level8")!);
        Assert.True(world.Player(4).HeartRuined);
        RoomInstance heart = RoomIndex.Build(world, GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level8"))
            .Single(r => r.Definition.TypeId == RoomTypeId.DungeonHeart && r.OwnerPlayerId == 4);
        foreach (int index in heart.TileIndices)
        {
            TileView tile = view.TileAt(world, index % world.Width, index / world.Width);
            Assert.True(tile.RoomFloor.HasWhole);
            if (tile.RoomFloor.WholePiece != 5)
            {
                Assert.Contains("destroyedpiece", tile.RoomKeys!.Piece(tile.RoomFloor.WholePiece).Key);
            }
            else
            {
                Assert.EndsWith(".piece0", tile.RoomKeys!.Piece(5).Key);
            }
        }
        int first = heart.TileIndices[0];
        TileView centre = view.TileAt(world, first % world.Width + 2, first / world.Width + 2);
        Assert.Equal(4, centre.RoomFloor.WholePiece);
    }

    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePortalGemFlagSelectsTheRuinedHeartsFifthFloorPiece(bool gemCreated)
    {
        (WorldState world, WorldView view) = Level("Level8");
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level8");
        ThingProjection.Place(world, database, GameDatabaseLoader.LoadCampaignThings(Dk2InstallGate.Path, "Level8")!);
        RoomInstance heart = RoomIndex.Build(world, database)
            .Single(r => r.Definition.TypeId == RoomTypeId.DungeonHeart && r.OwnerPlayerId == 4);
        foreach (int index in heart.TileIndices)
        {
            world.TileAtIndex(index).HeartPortalGemCreated = gemCreated;
        }
        TileView gemFloor = heart.TileIndices.Select(i => view.TileAt(world, i % world.Width, i / world.Width))
            .Single(t => t.RoomFloor.WholePiece == 5);

        Assert.EndsWith(gemCreated ? ".destroyedpiece5" : ".piece0", gemFloor.RoomKeys!.Piece(5).Key);
    }

    [InstallFact]
    public void ACapturedGemHeartKeepsItsFloorThroughSaveAndFinalePickup()
    {
        string install = Dk2InstallGate.Path;
        const string levelName = "Level10";
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, levelName);
        LevelDef level = GameDatabaseLoader.LoadCampaignLevel(install, levelName)!;
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, levelName)!;
        List<ThingRecord> things = GameDatabaseLoader.LoadCampaignThings(install, levelName)!;
        List<TriggerRecord> triggers = GameDatabaseLoader.LoadCampaignTriggers(install, levelName)!;
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, levelName)!,
            players.Select(p => p.PlayerId));
        ThingProjection.Place(world, database, things, players.ToDictionary(p => p.PlayerId, p => p.StartingGold));
        var simulation = new GameSimulation(database, world, new SimRandom(1),
            new ISimulationSystem[] { new DestroyEnemyHeart() }.Concat(DK2.Simulation.Systems.SimulationSystems.Default()),
            CampaignSimulationFactory.Triggers(level, players, things, triggers));
        var winner = new PlayerId(3);
        simulation.Run(2);
        for (int tick = 0; tick < 200 && !simulation.World.Player(4).HeartRuined; tick++)
        {
            simulation.Tick();
        }
        Assert.True(simulation.World.Player(4).HeartRuined);
        Assert.Equal(0, simulation.World.Player(winner).Finale.PickupTick);
        RoomInstance fallen = RoomIndex.Build(simulation.World, database)
            .Single(r => r.Definition.TypeId == RoomTypeId.DungeonHeart && r.OwnerPlayerId == 4);
        var view = new WorldView(database);
        int floorIndex = fallen.TileIndices.Single(i => view.TileAt(simulation.World,
            i % simulation.World.Width, i / simulation.World.Width).RoomFloor.WholePiece == 5);
        TilePos gemFloor = simulation.World.TilePosition(floorIndex);
        TileView floor = view.TileAt(simulation.World, gemFloor.X, gemFloor.Y);
        Assert.EndsWith(".destroyedpiece5", floor.RoomKeys!.Piece(5).Key);

        Assert.Equal(RoomHealthOutcome.TookOver, RoomHealthRules.Apply(simulation.World, database, fallen,
            -RoomHealthRules.Health(simulation.World, database, fallen) - 1, winner));
        Assert.Equal(winner, simulation.World.Tile(gemFloor).OwnerPlayerId);
        Assert.True(simulation.World.Tile(gemFloor).RoomRuined);
        Assert.EndsWith(".destroyedpiece5", view.TileAt(simulation.World, gemFloor.X, gemFloor.Y).RoomKeys!.Piece(5).Key);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database,
            DK2.Simulation.Systems.SimulationSystems.Default(), CampaignSimulationFactory.Triggers(level, players, things, triggers));
        Assert.Equal(simulation.StateHash(), restored.StateHash());
        Assert.EndsWith(".destroyedpiece5", view.TileAt(restored.World, gemFloor.X, gemFloor.Y).RoomKeys!.Piece(5).Key);
        for (int tick = 0; tick < 600 && restored.World.Player(winner).Finale.PickupTick == 0; tick++)
        {
            restored.Tick();
        }
        Assert.True(restored.World.Player(winner).Finale.PickupTick > 0);
        Assert.Equal(PlayerStatus.Won, restored.World.Player(winner).Status);
    }

    private sealed class DestroyEnemyHeart : ISimulationSystem
    {
        public DestroyEnemyHeart()
        {
        }

        public string Name
        {
            get { return "test Heart destruction"; }
        }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value == 0)
            {
                context.World.Player(4).HeartInvulnerable = false;
                context.World.DamageHeart(new PlayerId(4), context.World.Player(4).HeartHealth, new PlayerId(3));
            }
        }
    }

    [InstallFact]
    public void ThreeByOneGateDrawsItsFaceInTheNorthRockWall()
    {
        (WorldState world, WorldView view) = Level("Level8");
        for (int i = 0; i < 3; i++)
        {
            RoomWalls walls = view.TileAt(world, 32 + i, 3).Walls;
            Assert.True(walls.IsWhole(0));
            Assert.Equal(i, walls.WholePiece(0));
            Assert.Equal(3, walls.WholeRotation(0));
        }
    }

    private static (WorldState World, WorldView View) Level(string level)
    {
        string dir = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(dir, level);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(dir, level)!;
        byte[] players = [.. map.Tiles.Select(t => t.PlayerId).Distinct().Order()];
        return (WorldState.FromMap(db, map, players), new WorldView(db));
    }

    /// <summary>Level 8's 2×2 hero gate at (18,14) (<c>0x004F0070</c>, <c>0x00446800</c>): each tile
    /// one whole piece, Hero_Gate dx + 2·dy from the first slab, unturned, with its keys.</summary>
    [InstallFact]
    public void LevelEightsTwoByTwoHeroGateLaysHeroGateZeroToThree()
    {
        (WorldState world, WorldView view) = Level("Level8");
        for (int dy = 0; dy < 2; dy++)
        {
            for (int dx = 0; dx < 2; dx++)
            {
                TileView tile = view.TileAt(world, 18 + dx, 14 + dy);
                Assert.False(tile.RoomFloor.HasQuarters);
                Assert.Equal((dx + (2 * dy), 0), (tile.RoomFloor.WholePiece, tile.RoomFloor.WholeRotation));
                Assert.EndsWith(".piece" + (dx + (2 * dy)), tile.RoomKeys!.Piece(tile.RoomFloor.WholePiece).Key);
            }
        }
    }

    /// <summary>Level 8's 3×1 hero gate at (32..34, 3), whose record has direction 4 (o = 2, rock
    /// to its north) (<c>0x004F00F0</c>): along x, k = 3, 4, 5 west to east, each turned (o + 1) &amp; 3 = 3.</summary>
    [InstallFact]
    public void LevelEightsThreeByOneHeroGateLaysPiecesThreeToFiveTurnedThrice()
    {
        (WorldState world, WorldView view) = Level("Level8");
        for (int i = 0; i < 3; i++)
        {
            PieceSet floor = view.TileAt(world, 32 + i, 3).RoomFloor;
            Assert.False(floor.HasQuarters);
            Assert.Equal((3 + i, 3), (floor.WholePiece, floor.WholeRotation));
        }
    }

    /// <summary>The 3×1 gate's orientation is inferred, not read from its room record (a doubt this
    /// test exists to check): across every shipped level, each gate's record tile turns its floor by
    /// (direction / 2 + 1) &amp; 3, as DK2's THINGS loader (<c>0x00521420</c>) sets it.</summary>
    [InstallFact]
    public void TheInferredThreeByOneOrientationMatchesEveryShippedRoomRecord()
    {
        string dir = Dk2InstallGate.Path;
        string maps = Path.Combine(dir, "Data", "editor", "maps");
        int gates = 0;
        foreach (string file in Directory.GetFiles(maps, "*Things.kld"))
        {
            string level = Path.GetFileName(file)[..^"Things.kld".Length];
            List<ThingRecord>? things = GameDatabaseLoader.LoadCampaignThings(dir, level);
            if (things is null || GameDatabaseLoader.LoadCampaignMap(dir, level) is null)
            {
                continue;
            }

            (WorldState world, WorldView view) = Level(level);
            GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(dir, level);
            byte gate = db.Room(RoomTypeId.HeroGate3By1).TerrainId;
            foreach (RoomThing record in things.OfType<RoomThing>().Where(r => r.RoomType == gate))
            {
                PieceSet floor = view.TileAt(world, record.X, record.Y).RoomFloor;
                Assert.True(floor.HasWhole, $"{level} ({record.X},{record.Y})");
                Assert.Equal(((record.Direction / 2) + 1) & 3, floor.WholeRotation);
                gates++;
            }
        }
        Assert.Equal(41, gates);
    }
}
