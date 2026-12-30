// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The hand's clicks entered at the pointer, through <see cref="WorldPointerInput"/> and the shared pick
/// (<see cref="PointerHarness"/>, Q965), over shipped definitions.</summary>
public sealed class PointerHarnessTests
{
    private static readonly PlayerId Keeper = new PlayerId(3), Rival = new PlayerId(4);
    private const int X0 = 4, Y0 = 4;

    private static GameDatabase Database()
    {
        return GameDatabaseLoader.Load(Dk2InstallGate.Path);
    }

    private static byte TerrainNamed(GameDatabase db, string name)
    {
        return db.Terrain.Values.Single(t => t.Name == name).TerrainId;
    }

    /// <summary>A 16 x 16 Claimed Path of <see cref="Keeper"/>'s, unfogged, with <see cref="Rival"/> playing too.</summary>
    private static WorldState Floor(GameDatabase db)
    {
        var tiles = new MapTile[16 * 16];
        Array.Fill(tiles, new MapTile(TerrainNamed(db, "Claimed Path"), Keeper.Value, 0, 0));
        return WorldState.FromMap(db, new LevelMap(16, 16, tiles), [PlayerIds.Neutral, PlayerIds.Good, Keeper.Value, Rival.Value],
            fogOfWarEnabled: false);
    }

    /// <summary>A room of <paramref name="type"/> inside a ring of Reinforced Wall, all <see cref="Keeper"/>'s, its top-left
    /// tile at (X0 + 1, Y0 + 1) (ObjectPlacementTests' room).</summary>
    private static void Carve(GameDatabase db, WorldState world, RoomTypeId type, int width, int height)
    {
        byte wall = TerrainNamed(db, "Reinforced Wall"), floor = db.Room(type).TerrainId;
        for (int y = Y0; y <= Y0 + height + 1; y++)
        {
            for (int x = X0; x <= X0 + width + 1; x++)
            {
                bool ring = x == X0 || x == X0 + width + 1 || y == Y0 || y == Y0 + height + 1;
                world.Tile(x, y).TerrainId = ring ? wall : floor;
                world.Tile(x, y).OwnerPlayerId = Keeper.Value;
            }
        }
    }

    private static CreatureState Goblin(GameDatabase db, WorldState world, PlayerId owner, TilePos at)
    {
        return world.SpawnCreature(db, db.CreatureByName("Goblin")!.CreatureId, owner, at);
    }

    /// <summary>Q2288: with a room chosen a press on rock starts the tag drag (0x00408031-0x00408135), its release tags and the
    /// room stays chosen (0x00407F53-0x00407F72); a press on the floor still lays the room.</summary>
    [InstallFact]
    public void ARoomsToolTagsRockAndStaysChosen()
    {
        (PointerHarness hand, TilePos rock) = RoomToolBesideRock();
        hand.PointAt(rock);
        hand.Frame(primary: true);
        Assert.True(hand.Input.ExcavationPreviewTagged);
        Assert.Null(hand.Input.DragFrom(PlayerToolMode.BuildRoom));
        Assert.Equal(PlacementFeedback.None, hand.Tools.Placement(hand.World, hand.Database, null!, Keeper, rock,
            new WorldHoverHit(WorldHoverKind.Tile, rock), 0, hand.Input, hand.Panel));
        hand.PointAt(new TilePos(rock.X, rock.Y + 1));
        TagTilesCommand tag = Assert.IsType<TagTilesCommand>(Assert.Single(hand.Frame(primaryUp: true)));
        Assert.True(tag.Tagged);
        Assert.Equal([rock, new TilePos(rock.X, rock.Y + 1)], tag.Tiles);

        Assert.Equal(PlayerToolMode.BuildRoom, hand.Tools.ActiveTool);
        hand.PointAt(new TilePos(8, 8));
        Assert.IsType<BuildRoomCommand>(Assert.Single(hand.Click()));
    }

    /// <summary>The right button cancels a tag drag begun with a room chosen by giving the hand back (mode 1, 0x00409591), where a
    /// room's own drag keeps the room (0x00409526).</summary>
    [InstallTheory]
    [InlineData(true, PlayerToolMode.Hand)]
    [InlineData(false, PlayerToolMode.BuildRoom)]
    public void ARightPressDuringADragBegunWithARoomChosen(bool onRock, PlayerToolMode left)
    {
        (PointerHarness hand, TilePos rock) = RoomToolBesideRock();
        hand.PointAt(onRock ? rock : new TilePos(8, 8));
        hand.Frame(primary: true);
        Assert.True(hand.Input.Dragging(PlayerToolMode.BuildRoom));
        Assert.Empty(hand.Frame(secondary: true));
        Assert.False(hand.Input.Dragging(PlayerToolMode.BuildRoom));
        Assert.Equal(left, hand.Tools.ActiveTool);
        Assert.Empty(hand.Frame(primaryUp: true));
    }

    /// <summary>Q2460: rock inside a room or sell drag takes the tag look, which asks the published rectangle and no tool
    /// (0x0043FC64-0x0043FCD1, rebuilt at 0x0043B4DA-0x0043B6E3). With the pointer itself on the rock a room's drag lights nothing
    /// (0x0040B24B-0x0040B279) and a sale's still does (0x0040B600). The minimap reads the tag bit, so it shows none.</summary>
    [InstallTheory]
    [InlineData(DungeonToolMode.BuildRoom, false)]
    [InlineData(DungeonToolMode.SellRoom, true)]
    public void ARoomOrSellDragLightsTheRockInsideIt(DungeonToolMode tool, bool litFromTheRock)
    {
        (PointerHarness hand, TilePos rock) = RoomToolBesideRock();
        hand.Tools.StartWith(tool, RoomTypeId.Lair);
        var floor = new TilePos(5, 4);
        hand.PointAt(floor);
        hand.Frame(primary: true);
        hand.View.PreviewDrag(hand.World, hand.Input, floor);
        Assert.False(hand.View.TileAt(hand.World, rock.X, rock.Y).Tagged);

        var past = new TilePos(rock.X - 1, rock.Y);
        hand.View.PreviewDrag(hand.World, hand.Input, past);
        Assert.True(hand.View.TileAt(hand.World, rock.X, rock.Y).Tagged);
        Assert.False(hand.View.TileAt(hand.World, floor.X, floor.Y).Tagged);
        Assert.False(hand.World.Tile(rock).IsTaggedBy(Keeper));
        Assert.NotEqual(MinimapColourClass.Tagged, hand.View.MinimapColourAt(hand.World, new OpenGrid(), rock));

        hand.View.PreviewDrag(hand.World, hand.Input, rock);
        Assert.Equal(litFromTheRock, hand.View.TileAt(hand.World, rock.X, rock.Y).Tagged);
        hand.View.PreviewDrag(hand.World, hand.Input, past);

        // Off the map the far end keeps the last tile; the release ends the look.
        hand.View.PreviewDrag(hand.World, hand.Input, null);
        Assert.True(hand.View.TileAt(hand.World, rock.X, rock.Y).Tagged);
        hand.Frame(primaryUp: true);
        hand.View.PreviewDrag(hand.World, hand.Input, rock);
        Assert.False(hand.View.TileAt(hand.World, rock.X, rock.Y).Tagged);
    }

    /// <summary>The tag drag's look stops at the limit its release does and shows on the minimap too.</summary>
    [InstallFact]
    public void ATagDragLightsWhatItsReleaseTags()
    {
        (PointerHarness hand, TilePos rock) = RoomToolBesideRock();
        var far = new TilePos(rock.X + PlacementCursor.RubberBandLimit(hand.Database) + 1, rock.Y);
        hand.World.Tile(far).TerrainId = hand.World.Tile(new TilePos(far.X - 1, far.Y)).TerrainId = TerrainNamed(hand.Database, "Rock");
        hand.PointAt(rock);
        hand.Frame(primary: true);
        hand.View.PreviewDrag(hand.World, hand.Input, far);
        Assert.True(hand.View.TileAt(hand.World, far.X - 1, far.Y).Tagged);
        Assert.False(hand.View.TileAt(hand.World, far.X, far.Y).Tagged);
        Assert.Equal(MinimapColourClass.Tagged, hand.View.MinimapColourAt(hand.World, new OpenGrid(), rock));
    }

    private sealed class OpenGrid : INavByteGrid
    {
        public int Width
        {
            get
            {
                return 16;
            }
        }

        public int Height
        {
            get
            {
                return 16;
            }
        }

        public byte NavByte(int x, int y)
        {
            return NavBytes.Floor;
        }
    }

    private static (PointerHarness Hand, TilePos Rock) RoomToolBesideRock()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        var rock = new TilePos(3, 3);
        foreach (TilePos at in new[] { rock, new TilePos(3, 4) })
        {
            world.Tile(at).TerrainId = TerrainNamed(db, "Rock");
            world.Tile(at).OwnerPlayerId = 0;
        }

        var hand = new PointerHarness(db, world, Keeper);
        hand.Tools.StartWith(DungeonToolMode.BuildRoom, RoomTypeId.Lair);
        return (hand, rock);
    }

    /// <summary>Hand_Click's object arm, object 116 (0x00407C92, action 0x7C): a left click where the Prison's Door Bar is
    /// drawn picks the bar and switches the Prison. Unreachable until 1071cc8b1, because the pick never offered the bar.</summary>
    [InstallFact]
    public void AClickOnTheDrawnPrisonDoorBarSwitchesThePrison()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        Carve(db, world, RoomTypeId.Prison, 3, 3);
        var hand = new PointerHarness(db, world, Keeper);
        ObjectView bar = hand.View.Decorations(world).Single(o => o.ObjectTypeId == WorldView.PrisonDoorBarObjectId);

        hand.PointAtDrawn(bar.PosX, bar.PosY);

        Assert.Equal(new WorldHoverHit(WorldHoverKind.Object, bar.Tile, bar.Id), hand.Hover());
        Assert.Equal([new TogglePrisonCommand(Keeper, bar.Tile)], hand.Click());
    }

    /// <summary>Hand_Click's creature arm (0x00407A5D): a left click on a drawn creature of the keeper's picks it up.</summary>
    [InstallFact]
    public void AClickOnADrawnCreaturePicksItUp()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        CreatureState goblin = Goblin(db, world, Keeper, new TilePos(8, 8));
        var hand = new PointerHarness(db, world, Keeper);

        hand.PointAtDrawn(goblin.PosX, goblin.PosY);

        Assert.Equal([new PickUpCreatureCommand(Keeper, goblin.Id)], hand.Click());
    }

    /// <summary>Hand_HandleSecondary's creature arm (0x004092BF): a right press on the keeper's creature slaps it, with the
    /// camera's heading.</summary>
    [InstallFact]
    public void ARightPressOnADrawnCreatureSlapsIt()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        CreatureState goblin = Goblin(db, world, Keeper, new TilePos(8, 8));
        var hand = new PointerHarness(db, world, Keeper);

        hand.PointAtDrawn(goblin.PosX, goblin.PosY);

        Assert.Equal([new SlapCreatureCommand(Keeper, goblin.Id) { Angle = new Dk2Angle(0) }], hand.RightClick());
    }

    /// <summary>Q959: when the slap predicate 0x004918B0 refuses, the right press does nothing (0x004092B2): a Horned Reaper
    /// that has not yet taken to fighting may not be slapped, so nothing is posted and the hand does not swing.</summary>
    [InstallFact]
    public void ARightPressOnACreatureThatMayNotBeSlappedDoesNothing()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        CreatureState reaper = world.SpawnCreature(db, db.Creatures.Values.Single(c => (c.Flags & CreatureFlags.IsHorny) != 0).CreatureId, Keeper,
            new TilePos(8, 8));
        reaper.ReaperCanAcquireFight = false;
        var hand = new PointerHarness(db, world, Keeper);

        hand.PointAtDrawn(reaper.PosX, reaper.PosY);

        Assert.Equal(WorldHoverKind.Creature, hand.Hover().Kind);
        Assert.Empty(hand.RightClick());
    }

    /// <summary>Hand_Click mode 0 on a taggable tile (0x00407A2C): the press starts the tag drag and the release tags.</summary>
    [InstallFact]
    public void APressAndReleaseOnRockTagsIt()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        var rock = new TilePos(8, 8);
        world.Tile(rock).TerrainId = TerrainNamed(db, "Rock");
        world.Tile(rock).OwnerPlayerId = 0;
        var hand = new PointerHarness(db, world, Keeper);

        hand.PointAt(rock);

        AssertTags(TagTilesCommand.Rect(Keeper, rock.X, rock.Y, rock.X, rock.Y, true), hand.Click());
    }

    private static void AssertTags(PlayerCommand expected, List<PlayerCommand> posted)
    {
        TagTilesCommand want = Assert.IsType<TagTilesCommand>(expected);
        TagTilesCommand tag = Assert.IsType<TagTilesCommand>(Assert.Single(posted));
        Assert.Equal((want.PlayerId, want.Tagged), (tag.PlayerId, tag.Tagged));
        Assert.Equal(want.Tiles.OrderBy(t => (t.Y, t.X)), tag.Tiles.OrderBy(t => (t.Y, t.X)));
    }

    /// <summary>Q954: the tag release clamps each axis of the drag's end to the anchor plus or minus the rubber-band limit
    /// (0x00407E41-0x00407E96), as the room release does.</summary>
    [InstallFact]
    public void ATagDragIsClampedToTheRubberBandLimit()
    {
        GameDatabase db = Database();
        int limit = PlacementCursor.RubberBandLimit(db);
        int size = limit + 8;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(TerrainNamed(db, "Rock"), 0, 0, 0));
        var world = WorldState.FromMap(db, new LevelMap(size, size, tiles), [PlayerIds.Neutral, Keeper.Value], fogOfWarEnabled: false);
        var hand = new PointerHarness(db, world, Keeper);
        var anchor = new TilePos(2, size - 3);

        hand.PointAt(anchor);
        Assert.Empty(hand.Frame(primary: true));
        hand.PointAt(new TilePos(size - 1, 0));

        AssertTags(TagTilesCommand.Rect(Keeper, anchor.X, anchor.Y, anchor.X + limit, anchor.Y - limit, true),
            hand.Frame(primaryUp: true));
    }

    /// <summary>Q955: after a permitted place cast of spell 5 or 14 (the Reaper talisman's two entries) DK2's click cancels
    /// the tool (0x00408C3E-0x00408C52); a refused cast, which DK2 does not post, keeps it.</summary>
    [InstallFact]
    public void APlaceCastOfTheReaperGivesTheHandBack()
    {
        GameDatabase db = Database();
        foreach (byte spell in new[] { WorldClickCommands.HornedReaperSpell, WorldClickCommands.OneShotReaperSpell })
        {
            Assert.False(KeeperSpellRules.TargetsAThing(db.KeeperSpellById(spell)!.TargetSelector));
            WorldState world = Floor(db);
            var hand = new PointerHarness(db, world, Keeper);
            var choice = new BottomPanelChoiceKey(BottomPanelChoiceKind.Spell, spell);
            hand.Tools.SelectPanelChoice(new BottomPanelSelection(choice, PlayerToolMode.Hand, default), hand.Input, null);
            hand.PointAt(new TilePos(8, 8));

            hand.CastRefused = true;
            Assert.IsType<CastSpellAtPlaceCommand>(Assert.Single(hand.Click()));
            Assert.Equal(choice, hand.Tools.PanelChoice);

            hand.CastRefused = false;
            Assert.IsType<CastSpellAtPlaceCommand>(Assert.Single(hand.Click()));
            Assert.Null(hand.Tools.PanelChoice);
        }
    }

    /// <summary>Q956: a left click on the Casino's lever (object 95) posts action 0x71 (0x00407BE4) when 0x0049C160 lets the
    /// hand use it; a rival's click on it posts nothing.</summary>
    [InstallFact]
    public void AClickOnTheCasinoLeverPullsIt()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        Carve(db, world, RoomTypeId.Casino, 3, 3);
        var at = new TilePos(X0 + 2, Y0 + 2);
        ObjectState lever = world.SpawnObject(db, AutoFurnitureRules.CasinoLeverObjectId, Keeper, world.TileIndex(at));
        lever.AutoPlaced = true;
        var hand = new PointerHarness(db, world, Keeper);
        ObjectView drawn = hand.View.Objects(world).Single(o => o.Id == lever.Id);

        hand.PointAtDrawn(drawn.PosX, drawn.PosY);

        Assert.Equal(new WorldHoverHit(WorldHoverKind.Object, at, lever.Id), hand.Hover());
        Assert.Equal([new PullCasinoLeverCommand(Keeper, at)], hand.Click());

        var rival = new PointerHarness(db, world, Rival);
        rival.PointAtDrawn(drawn.PosX, drawn.PosY);
        Assert.Empty(rival.Click());
    }

    /// <summary>Q962: over a navigation-solid tile, or a tile marked as another keeper's secret door, the pick is the bare tile
    /// (0x005994F3, 0x005994FF), though a creature on the next tile is drawn under the pointer.</summary>
    [InstallFact]
    public void OverASolidTileOrARivalsSecretDoorThePickIsTheBareTile()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        CreatureState goblin = Goblin(db, world, Keeper, new TilePos(8, 8));
        goblin.PosX = (8 * Fp32.One) + (Fp32.One * 9 / 10);
        var beside = new TilePos(9, 8);
        var hand = new PointerHarness(db, world, Keeper);
        hand.PointAt(9.05f, 8.5f);
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Creature, beside, goblin.Id), hand.Hover());

        world.Tile(beside).TerrainId = TerrainNamed(db, "Reinforced Wall");
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Tile, beside), hand.Hover());

        world.Tile(beside).TerrainId = TerrainNamed(db, "Claimed Path");
        world.Tile(beside).SecretDoor = true;
        world.Tile(beside).OwnerPlayerId = Rival.Value;
        // Past the hover memory, which would put the creature back over this open tile (0x0040C600).
        hand.Clock += HandHoverMemory.WindowMilliseconds + 1;
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Tile, beside), hand.Hover());

        world.Tile(beside).OwnerPlayerId = Keeper.Value;
        Assert.Equal(WorldHoverKind.Creature, hand.Hover().Kind);
    }

    /// <summary>Q967: the hand keeps a creature it hovered for 300 ms (0x0040C290 stores it, 0x0040C600 puts it back over
    /// an open tile in tool modes 0, 5, 8 and 10), so a click just after the pointer slid off still picks it up; later, over
    /// a solid tile, or with a door chosen, the click finds the tile.</summary>
    [InstallFact]
    public void AClickJustAfterThePointerLeavesACreatureStillPicksItUp()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        CreatureState goblin = Goblin(db, world, Keeper, new TilePos(8, 8));
        var hand = new PointerHarness(db, world, Keeper);
        var away = new TilePos(12, 12);

        hand.PointAtDrawn(goblin.PosX, goblin.PosY);
        Assert.Empty(hand.Frame());
        hand.PointAt(away);
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Creature, away, goblin.Id), hand.Hover());
        Assert.Equal([new PickUpCreatureCommand(Keeper, goblin.Id)], hand.Click());

        // A new hand: the old one has the goblin in its local pickup.
        hand = new PointerHarness(db, world, Keeper);
        hand.PointAtDrawn(goblin.PosX, goblin.PosY);
        hand.Frame();
        hand.PointAt(away);
        hand.Clock += HandHoverMemory.WindowMilliseconds;
        Assert.Equal(WorldHoverKind.Creature, hand.Hover().Kind);
        hand.Clock++;
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Tile, away), hand.Hover());

        hand.PointAtDrawn(goblin.PosX, goblin.PosY);
        hand.Frame();
        world.Tile(away).TerrainId = TerrainNamed(db, "Reinforced Wall");
        hand.PointAt(away);
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Tile, away), hand.Hover());
        world.Tile(away).TerrainId = TerrainNamed(db, "Claimed Path");

        hand.PointAtDrawn(goblin.PosX, goblin.PosY);
        hand.Frame();
        hand.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(BottomPanelChoiceKind.Door, 1), PlayerToolMode.Hand,
            default), hand.Input, null);
        hand.PointAt(away);
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Tile, away), hand.Hover());
    }

    /// <summary>Q967: 0x0040C290 returns 0 for a pick of nothing too (kind 0, 0x0040C2A6), so the creature comes back when
    /// the ray meets no top plane, and the restore does not ask the tile's terrain then; during a tag drag (tool mode 1,
    /// outside the table at 0x0040C114) it does not come back.</summary>
    [InstallFact]
    public void TheHoveredCreatureComesBackOverNothingButNotDuringATagDrag()
    {
        GameDatabase db = Database();
        WorldState world = Floor(db);
        CreatureState goblin = Goblin(db, world, Keeper, new TilePos(8, 8));
        var hand = new PointerHarness(db, world, Keeper);
        var away = new TilePos(12, 12);

        hand.PointAtDrawn(goblin.PosX, goblin.PosY);
        hand.Frame();
        hand.PointAt(away);
        hand.RayDirection = new System.Numerics.Vector3(1, 0, 0);
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Creature, away, goblin.Id), hand.Hover());

        // The memory alone: nothing hit over a solid tile still restores; a tile pick there does not.
        var memory = new HandHoverMemory();
        var wall = new TilePos(12, 12);
        world.Tile(wall).TerrainId = TerrainNamed(db, "Reinforced Wall");
        memory.Apply(world, db, Keeper, new WorldHoverHit(WorldHoverKind.Creature, goblin.Tile, goblin.Id), false, true, 0);
        Assert.Equal(WorldHoverKind.Tile,
            memory.Apply(world, db, Keeper, new WorldHoverHit(WorldHoverKind.Tile, wall), false, true, 10).Kind);
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Creature, wall, goblin.Id),
            memory.Apply(world, db, Keeper, new WorldHoverHit(WorldHoverKind.Tile, wall), true, true, 10));
        world.Tile(wall).TerrainId = TerrainNamed(db, "Claimed Path");

        hand.RayDirection = null;
        var rock = new TilePos(3, 3);
        world.Tile(rock).TerrainId = TerrainNamed(db, "Rock");
        world.Tile(rock).OwnerPlayerId = 0;
        hand.PointAtDrawn(goblin.PosX, goblin.PosY);
        hand.Frame();
        hand.PointAt(rock);
        hand.Frame(primary: true);
        Assert.NotNull(hand.Input.DragFrom(PlayerToolMode.Hand));
        hand.PointAt(new TilePos(12, 3));
        Assert.Equal(new WorldHoverHit(WorldHoverKind.Tile, new TilePos(12, 3)), hand.Hover());
    }
}
