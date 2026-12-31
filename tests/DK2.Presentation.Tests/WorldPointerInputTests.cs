// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Unity's DungeonRunner.QueueInput as <see cref="WorldPointerInput"/> (plan step 2h): the gates in order, each
/// ending the frame, and the host's calls in the order Unity made them.</summary>
public sealed class WorldPointerInputTests
{
    private static readonly PlayerId Keeper = PressFixture.Keeper;
    private static readonly TilePos Tile = new TilePos(2, 2);

    private sealed class Host : IWorldPointerHost, IHudPressHost
    {
        private readonly ClassicHudControls _controls;

        public Host(ClassicHudControls controls)
        {
            _controls = controls;
        }

        public readonly List<string> Calls = [];
        public TilePos? Tile;
        public Func<string>? AtMinimap;

        public bool OnMinimap;
        public bool MinimapPress(in HudPress press)
        {
            Calls.Add("minimap " + press.Primary + AtMinimap?.Invoke());
            return OnMinimap && press.Primary;
        }

        public FpPosition2? Position;
        public FpPosition2? PointerPosition(TilePos tile) { Calls.Add("position"); return Position; }
        public Dk2Angle Heading = new Dk2Angle(300);
        public Dk2Angle ViewHeading() { return Heading; }
        public bool OverHud;
        public bool PointerOverHud() { Calls.Add("over hud"); return OverHud; }
        public TilePos? PointerTile() { Calls.Add("tile"); return OverHud ? null : Tile; }
        public TilePos? DragTile() { Calls.Add("drag tile"); return Tile; }
        public WorldHoverHit? Hit;
        public WorldHoverHit Hover(TilePos tile) { Calls.Add("hover"); return Hit ?? new WorldHoverHit(WorldHoverKind.Tile, tile); }
        public void FollowQueriedCreature()
        {
            Calls.Add("follow");
        }

        public void ApplyHudAction(ClassicHudAction action) { Calls.Add("apply " + action); _controls.Apply(action); }
        public void GoToFullMapTile()
        {
            Calls.Add("full map tile");
        }

        public void PollGameOptionsKeyboard()
        {
            Calls.Add("poll keys");
        }

        public ClassicOptionsAction OptionsActionAtPointer() { Calls.Add("options entry"); return ClassicOptionsAction.None; }
        public void RefreshSaves()
        {
            Calls.Add("refresh saves");
        }

        public void StartSession(ClassicSessionAction session)
        {
            Calls.Add("session " + session);
        }

        public CreatureOverviewRequest? Overview;
        public bool TryPressOverview(in HudPress press, out CreatureOverviewRequest request)
        {
            Calls.Add("overview");
            request = Overview ?? default;
            return Overview is not null;
        }
        public void FocusCreature(FpPosition3 position)
        {
            Calls.Add("focus");
        }

        public ClassicHudAction PressMinimap(in HudPress press) { Calls.Add("hud minimap"); return ClassicHudAction.None; }
        public KeeperResourceKind Resource = KeeperResourceKind.None;
        public bool OverQueryTick()
        {
            return false;
        }

        public KeeperResourceKind ResourceAtPointer() { Calls.Add("resource"); return Resource; }
    }

    private sealed class Rig
    {
        public readonly GameDatabase Database;
        public readonly WorldState World;
        public readonly ClassicHudControls Controls = new ClassicHudControls();
        public readonly HudToolState Tools = new HudToolState();
        public readonly PlayerInputTranslator Input = new PlayerInputTranslator();
        public readonly WorldView View;
        public readonly Host Host;
        public readonly BottomPanelView Panel;
        public readonly WorldPointerInput Pointer;
        public readonly CreatureQueryView Query;
        public readonly List<PlayerCommand> Pending = [];

        public Rig(GameDatabase? database = null, WorldState? world = null, FrameJournalSession? journal = null)
        {
            Database = database ?? PressFixture.Database();
            World = world ?? PressFixture.World(Database);
            View = new WorldView(Database, Keeper);
            Host = new Host(Controls);
            Panel = PressFixture.Panel(Database);
            BottomPanelView panel = Panel;
            var pickups = new PickupFlow(View, null);
            CreatureQueryView query = Query = PressFixture.Query(Database);
            var presses = new HudPressRouter(Controls, Tools, Input, query, new CreatureOverview(Database, Keeper, (_, name) => name),
                panel, pickups, Keeper, Host);
            var clicks = new WorldClickCommands(Tools, Input, query, panel, Keeper, Host);
            Pointer = new WorldPointerInput(Input, Tools, presses, clicks, pickups, View, null, null, journal, Host);
        }

        /// <summary>A sell drag in flight, which only a cancel or a press drops.</summary>
        public void StartDrag()
        {
            Input.Translate(new PlayerIntent(Keeper, PlayerToolMode.SellRoom, Tile, PointerButtonTransition.Pressed, default),
                PlayerInputSnapshot.Capture(View, World, Keeper));
            Assert.Equal(Tile, Input.DragFrom(PlayerToolMode.SellRoom));
        }

        public void Queue(bool ordinary = true, bool possessing = false, bool modal = false, bool primary = false,
            bool secondary = false, bool primaryUp = false, bool watching = false)
        {
            Pointer.Queue(new WorldPointerFrame(Keeper, ordinary, possessing, modal, new HudPress(primary, secondary), primaryUp,
                false, 0, watching), World, Database, Pending);
        }
    }

    /// <summary>DK2's hand posts the camera's angle word with a slap (0x004092CF): the knock-back's direction.</summary>
    [Fact]
    public void ASlapCarriesTheCamerasHeading()
    {
        var rig = new Rig();
        CreatureState creature = rig.World.SpawnCreature(rig.Database, rig.Database.Creatures.Values.First().CreatureId, Keeper, Tile);
        rig.Host.Tile = Tile;
        rig.Host.Heading = new Dk2Angle(1234);
        rig.Host.Hit = new WorldHoverHit(WorldHoverKind.Creature, Tile, creature.Id);

        rig.Queue(secondary: true);

        DK2.Simulation.Commands.SlapCreatureCommand slap = Assert.IsType<DK2.Simulation.Commands.SlapCreatureCommand>(Assert.Single(rig.Pending));
        Assert.Equal((creature.Id, new Dk2Angle(1234)), (slap.CreatureId, slap.Angle));
    }

    /// <summary>And with a drop (0x0040DAB0): the dropped thing's heading.</summary>
    [Fact]
    public void ADropCarriesTheCamerasHeading()
    {
        var rig = new Rig();
        CreatureState creature = rig.World.SpawnCreature(rig.Database, rig.Database.Creatures.Values.First().CreatureId, Keeper, Tile);
        creature.InHand = true;
        rig.World.Player(Keeper).Hand.Add(HandItem.Of(creature));
        rig.Host.Tile = Tile;
        rig.Host.Heading = new Dk2Angle(77);

        rig.Queue(secondary: true);

        DK2.Simulation.Commands.DropCommand drop = Assert.IsType<DK2.Simulation.Commands.DropCommand>(Assert.Single(rig.Pending));
        Assert.Equal((Tile, new Dk2Angle(77)), (drop.Tile, drop.Heading));
    }

    [Fact]
    public void Watching_TheHudAndTheMinimapAnswerButNoPressReachesTheWorld()
    {
        var rig = new Rig();
        rig.Host.Tile = Tile;
        rig.StartDrag();
        rig.Queue(primary: true, primaryUp: true, watching: true);
        Assert.Null(rig.Input.DragFrom(PlayerToolMode.SellRoom));
        Assert.Equal(["overview", "hud minimap", "resource", "minimap True", "over hud"], rig.Host.Calls);
        Assert.Empty(rig.Pending);
    }

    [Fact]
    public void Watching_AHeldQueryToolStillLooksUnderThePointer()
    {
        var rig = new Rig();
        rig.Host.Tile = Tile;
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, rig.Panel);
        rig.Queue(primary: true, watching: true);
        Assert.Equal(["overview", "hud minimap", "resource", "minimap True", "over hud", "over hud", "tile", "hover"], rig.Host.Calls);
        Assert.Empty(rig.Pending);
    }

    /// <summary>A left press that sends the camera from the minimap clicks (sound slot 12, 0x00690FC8).</summary>
    [Fact]
    public void AMinimapPressThatMovesTheCameraClicks()
    {
        var rig = new Rig();
        rig.Queue(primary: true);
        Assert.Empty(rig.Controls.Sounds.Pending);
        rig.Host.OnMinimap = true;
        rig.Queue(primary: true);
        Assert.Equal(new SoundRequest(new SoundCategory("gui_minimap"), new SoundId(0x104)), Assert.Single(rig.Controls.Sounds.Pending));
    }

    [Fact]
    public void Watching_TheGoldTakesThePressButWithdrawsNothing()
    {
        var rig = new Rig();
        rig.Host.Resource = KeeperResourceKind.Gold;
        rig.Queue(primary: true, watching: true);
        Assert.Equal(["overview", "hud minimap", "resource"], rig.Host.Calls);
        Assert.Empty(rig.Pending);
        rig.Host.Calls.Clear();
        rig.Queue(primary: true);
        Assert.Single(rig.Pending);
    }

    [Fact]
    public void WithoutOrdinaryInput_TheWorldDragIsDroppedAndNothingElseRuns()
    {
        var rig = new Rig();
        rig.StartDrag();
        rig.Queue(ordinary: false, primary: true);
        Assert.Null(rig.Input.DragFrom(PlayerToolMode.SellRoom));
        Assert.Empty(rig.Host.Calls);
        Assert.Empty(rig.Pending);
    }

    [Fact]
    public void Possessing_OnlyAModalPanelTakesThePressAndTheWorldDragIsDropped()
    {
        var rig = new Rig();
        rig.StartDrag();
        rig.Queue(possessing: true, primary: true);
        Assert.Null(rig.Input.DragFrom(PlayerToolMode.SellRoom));
        Assert.Empty(rig.Host.Calls);

        rig.Controls.Apply(ClassicHudAction.ToggleOptions);
        rig.Queue(possessing: true, modal: true, primary: true);
        Assert.Equal(["options entry", "apply None"], rig.Host.Calls);
    }

    [Fact]
    public void AHudPressTakesTheFrameBeforeTheMinimapAndTheWorld()
    {
        var rig = new Rig();
        rig.Controls.Apply(ClassicHudAction.ToggleFullMap);
        rig.Host.Calls.Clear();
        rig.Queue(primary: true);
        Assert.DoesNotContain(rig.Host.Calls, c => c.StartsWith("minimap ", StringComparison.Ordinal) || c == "tile");
    }

    [Fact]
    public void TheHudTakesThePressBeforeAHeldQueryTool()
    {
        var rig = new Rig();
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, rig.Panel);
        rig.Controls.Apply(ClassicHudAction.ToggleFullMap);
        rig.Queue(secondary: true);
        // The full map took the right press and closed; the query tool is still held.
        Assert.False(rig.Controls.FullMapVisible);
        Assert.True(rig.Tools.QueryTool);
    }

    [Fact]
    public void TheMinimapIsAskedBeforeTheToolIsSelected()
    {
        var rig = new Rig();
        rig.StartDrag();
        rig.Host.AtMinimap = () => rig.Input.DragFrom(PlayerToolMode.SellRoom) is null ? " dropped" : " held";
        rig.Queue();
        Assert.Contains("minimap False held", rig.Host.Calls);
        Assert.Null(rig.Input.DragFrom(PlayerToolMode.SellRoom));
    }

    [Fact]
    public void AHeldQueryToolsRightPressTakesTheFrameBeforeTheWorld()
    {
        var rig = new Rig();
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, rig.Panel);
        rig.Queue(secondary: true);
        Assert.False(rig.Tools.QueryTool);
        Assert.DoesNotContain("tile", rig.Host.Calls);
    }

    private static void Arm(Rig rig, string held)
    {
        if (held == "query")
        {
            rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, rig.Panel);
        }
        else if (held == "sell")
        {
            rig.Tools.StartWith(DungeonToolMode.SellRoom, default);
        }
        else
        {
            BottomPanelChoiceKind kind = held switch
            {
                "door" => BottomPanelChoiceKind.Door,
                "trap" => BottomPanelChoiceKind.Trap,
                _ => BottomPanelChoiceKind.Spell,
            };
            rig.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(kind, 9), PlayerToolMode.Hand,
                RoomTypeId.Portal), rig.Input, PressFixture.Query(rig.Database));
        }
    }

    private static bool Armed(Rig rig)
    {
        return rig.Tools.QueryTool || rig.Tools.PanelChoice is not null || rig.Tools.Tool != DungeonToolMode.Hand
            || rig.Input.Targeting is not null;
    }

    /// <summary>Q2353: the GUI is offered a press before the hand (0x004065E3), so a click on the minimap moves the camera
    /// whatever is armed, and nothing is placed, cast or queried.</summary>
    [Theory]
    [InlineData("spell")]
    [InlineData("door")]
    [InlineData("trap")]
    [InlineData("query")]
    [InlineData("sell")]
    public void AClickOnTheMinimapReachesItWhateverIsArmed(string held)
    {
        var rig = new Rig();
        Arm(rig, held);
        rig.Host.Tile = Tile;
        rig.Host.OverHud = true;

        rig.Queue(primary: true);
        rig.Queue(primaryUp: true);

        Assert.Contains("minimap True", rig.Host.Calls);
        Assert.Empty(rig.Pending);
        Assert.True(Armed(rig));
    }

    /// <summary>Q2354: a right press the GUI takes never reaches Hand_HandleSecondary (0x004065EA), so the armed tool stays;
    /// over the world the same press cancels it.</summary>
    [Theory]
    [InlineData("spell")]
    [InlineData("door")]
    [InlineData("trap")]
    [InlineData("query")]
    [InlineData("sell")]
    public void ARightPressOnAPanelKeepsTheArmedTool(string held)
    {
        var rig = new Rig();
        Arm(rig, held);
        rig.Host.Tile = Tile;
        rig.Host.OverHud = true;
        rig.Queue(secondary: true);
        Assert.True(Armed(rig));

        rig.Host.OverHud = false;
        rig.Queue(secondary: true);
        Assert.False(Armed(rig));
    }

    /// <summary>Q2351: the creature panel's pick-up cancels the armed tool first (0x004180A6), so the next click in the world is
    /// the hand's.</summary>
    [InstallTheory]
    [InlineData("room")]
    [InlineData("spell")]
    [InlineData("door")]
    [InlineData("trap")]
    [InlineData("query")]
    [InlineData("sell")]
    [InlineData("special")]
    public void APickUpFromTheCreaturePanelGivesTheHandBack(string held)
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = PressFixture.Goblin();
        var rig = new Rig(db, world);
        if (held == "special")
        {
            rig.Input.ActivateStoredSpecial(Keeper, 8, SpecialTargeting.KillCreatures);
        }
        else if (held == "room")
        {
            rig.Tools.StartWith(DungeonToolMode.BuildRoom, RoomTypeId.Portal);
        }
        else
        {
            Arm(rig, held);
        }

        Assert.True(Armed(rig));
        if (held == "query")
        {
            rig.Query.Query(new CreatureQueryTarget(goblin.Id));
        }

        rig.Host.Overview = new CreatureOverviewRequest(new CreatureOverviewType(goblin.CreatureTypeId), CreatureOverviewSelection.PickupNext);

        rig.Queue(primary: true);

        Assert.Equal(new PickUpCreatureCommand(Keeper, goblin.Id), Assert.Single(rig.Pending));
        Assert.False(Armed(rig));
        Assert.Equal(ClassicHudAction.None, rig.Tools.SelectedCorner);
        Assert.Equal(CreatureQueryTarget.None, rig.Query.Target);
    }

    /// <summary>A watched level posts no pick-up, so its press keeps the tool.</summary>
    [Fact]
    public void Watching_APressOnACreaturesPickUpKeepsTheTool()
    {
        var rig = new Rig();
        Arm(rig, "query");
        rig.Host.Overview = new CreatureOverviewRequest(new CreatureOverviewType(rig.Database.Creatures.Values.First().CreatureId),
            CreatureOverviewSelection.PickupNext);
        rig.Queue(primary: true, watching: true);
        Assert.True(Armed(rig));
    }

    /// <summary>The cancel returns at once when the hand is the tool (0x004094E6): a corner left lit stays.</summary>
    [Fact]
    public void APickUpWithTheHandChangesNoCorner()
    {
        var rig = new Rig();
        rig.Tools.SelectCorner(ClassicHudAction.SelectSell, rig.Input, rig.Panel);
        rig.Tools.StartWith(DungeonToolMode.Hand, default);
        ClassicHudAction corner = rig.Tools.SelectedCorner;
        Assert.NotEqual(ClassicHudAction.None, corner);
        rig.Host.Overview = new CreatureOverviewRequest(new CreatureOverviewType(rig.Database.Creatures.Values.First().CreatureId),
            CreatureOverviewSelection.PickupNext);
        rig.Queue(primary: true);
        Assert.Equal(corner, rig.Tools.SelectedCorner);
    }

    /// <summary>The cancel comes before the search (0x004180A6 before 0x00418134), so a row with nothing to pick up disarms too.</summary>
    [Fact]
    public void APickUpThatFindsNoCreatureStillGivesTheHandBack()
    {
        var rig = new Rig();
        Arm(rig, "spell");
        rig.Host.Overview = new CreatureOverviewRequest(new CreatureOverviewType(rig.Database.Creatures.Values.First().CreatureId),
            CreatureOverviewSelection.PickupNext);
        rig.Queue(primary: true);
        Assert.Empty(rig.Pending);
        Assert.False(Armed(rig));
    }

    /// <summary>The panel's focus press has no cancel (0x00417F60).</summary>
    [Fact]
    public void AFocusFromTheCreaturePanelKeepsTheArmedTool()
    {
        var rig = new Rig();
        CreatureState creature = rig.World.SpawnCreature(rig.Database, rig.Database.Creatures.Values.First().CreatureId, Keeper, Tile);
        Arm(rig, "spell");
        rig.Host.Overview = new CreatureOverviewRequest(new CreatureOverviewType(creature.CreatureTypeId), CreatureOverviewSelection.FocusNext);
        rig.Queue(secondary: true);
        Assert.Contains("focus", rig.Host.Calls);
        Assert.True(Armed(rig));
    }

    /// <summary>Q2357: a running drag skips the GUI (+0x10C, 0x004065CB), so its release over a panel completes it on the
    /// tile under the panel.</summary>
    [Fact]
    public void ADragReleasedOverAPanelCompletes()
    {
        var rig = new Rig();
        Arm(rig, "sell");
        rig.Host.Tile = Tile;
        rig.Queue(primary: true);
        Assert.Equal(Tile, rig.Input.DragFrom(PlayerToolMode.SellRoom));

        var end = new TilePos(Tile.X + 1, Tile.Y);
        rig.Host.Tile = end;
        rig.Host.OverHud = true;
        rig.Queue();
        Assert.Equal(Tile, rig.Input.DragFrom(PlayerToolMode.SellRoom));
        rig.Queue(primaryUp: true);

        SellRoomCommand sale = Assert.IsType<SellRoomCommand>(Assert.Single(rig.Pending));
        Assert.Equal((Tile, end), (sale.Min, sale.Max));
        Assert.Null(rig.Input.DragFrom(PlayerToolMode.SellRoom));
    }

    /// <summary>The hand's own tag drag is tool mode 1, which a right press only cancels (0x004090A3-0x004090C3): no slap and no
    /// drop on the tile below, over a panel or not.</summary>
    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARightPressDuringATagDragOnlyCancelsIt(bool overPanel)
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = PressFixture.Goblin();
        var rig = new Rig(db, world);
        var start = new TilePos(0, 0);
        rig.Input.Translate(new PlayerIntent(Keeper, PlayerToolMode.Hand, start, PointerButtonTransition.Pressed, default),
            new PlayerInputSnapshot(false, excavation: new ExcavationTarget(start, false)));
        Assert.Equal(start, rig.Input.DragFrom(PlayerToolMode.Hand));
        rig.Host.Tile = new TilePos(2, 2);
        rig.Host.Hit = new WorldHoverHit(WorldHoverKind.Creature, new TilePos(2, 2), goblin.Id);
        rig.Host.OverHud = overPanel;

        rig.Queue(secondary: true);

        Assert.Null(rig.Input.DragFrom(PlayerToolMode.Hand));
        Assert.Empty(rig.Pending);
    }

    /// <summary>A room's press tags rock only when the pick is the tile itself: a creature or a thing drawn in front of it leaves
    /// the room's own drag (0x0040803B).</summary>
    [InstallTheory]
    [InlineData(WorldHoverKind.Tile, true)]
    [InlineData(WorldHoverKind.Creature, false)]
    public void ARoomsPressTagsOnlyAPickedTile(WorldHoverKind kind, bool tags)
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = PressFixture.Goblin();
        var rock = new TilePos(3, 3);
        world.Tile(rock).TerrainId = db.Terrain.Values.Single(t => t.Name == "Rock").TerrainId;
        world.Tile(rock).OwnerPlayerId = 0;
        var rig = new Rig(db, world);
        rig.Tools.StartWith(DungeonToolMode.BuildRoom, RoomTypeId.Lair);
        rig.Host.Tile = rock;
        rig.Host.Hit = new WorldHoverHit(kind, rock, kind == WorldHoverKind.Creature ? goblin.Id : 0);

        rig.Queue(primary: true);

        Assert.True(rig.Input.Dragging(PlayerToolMode.BuildRoom));
        Assert.Equal(tags, rig.Input.ExcavationPreviewTagged != null);
    }

    /// <summary>A tag drag begun with a room chosen (Q2288) runs on over a panel as the hand's own does: its release there tags,
    /// and the room stays chosen.</summary>
    [Fact]
    public void ATagDragBegunWithARoomChosenIsReleasedOverAPanel()
    {
        var rig = new Rig();
        rig.Tools.StartWith(DungeonToolMode.BuildRoom, RoomTypeId.Portal);
        rig.Input.Translate(new PlayerIntent(Keeper, PlayerToolMode.BuildRoom, Tile, PointerButtonTransition.Pressed, default),
            new PlayerInputSnapshot(false, excavation: new ExcavationTarget(Tile, false)));
        rig.Host.Tile = Tile;
        rig.Host.OverHud = true;

        rig.Queue(primaryUp: true);

        Assert.Equal([Tile], Assert.IsType<DK2.Simulation.Commands.TagTilesCommand>(Assert.Single(rig.Pending)).Tiles);
        Assert.Equal(PlayerToolMode.BuildRoom, rig.Tools.ActiveTool);
    }

    /// <summary>The same routing drops a running drag on a right press over a panel (0x00408FC8); the router offers the panel
    /// nothing.</summary>
    [Fact]
    public void ARightPressOverAPanelDropsARunningDrag()
    {
        var rig = new Rig();
        Arm(rig, "sell");
        rig.Host.Tile = Tile;
        rig.Queue(primary: true);
        rig.Host.OverHud = true;
        rig.Host.Calls.Clear();

        rig.Queue(secondary: true);

        Assert.Null(rig.Input.DragFrom(PlayerToolMode.SellRoom));
        Assert.Empty(rig.Host.Calls);
        Assert.Empty(rig.Pending);
    }

    [Fact]
    public void WithNoPressOrRelease_TheMinimapIsAskedAndTheToolSelectedButNoIntentIsBuilt()
    {
        var rig = new Rig();
        rig.StartDrag();
        rig.Queue();
        Assert.Equal(["overview", "hud minimap", "resource", "minimap False"], rig.Host.Calls);
        // The tool is the hand: selecting it drops the sell drag.
        Assert.Null(rig.Input.DragFrom(PlayerToolMode.SellRoom));
    }

    [Fact]
    public void APress_AsksThePickingInUnitysOrderAndJournalsTheIntent()
    {
        string root = Path.Combine(Path.GetTempPath(), "dk2-world-pointer-" + Guid.NewGuid().ToString("N"));
        try
        {
            var journal = new FrameJournalSession(_ => { }, _ => { });
            journal.Open(root, "s", () => new Dictionary<string, string>());
            var rig = new Rig(journal: journal);
            rig.Host.Tile = Tile;
            journal.BeginFrame(new FrameInputRecord(), rig.Pending);
            rig.Queue(primary: true, primaryUp: true);
            journal.Close("done", rig.Pending, 0, null);

            Assert.Equal(["overview", "hud minimap", "resource", "minimap True", "over hud", "tile", "over hud", "position", "hover"], rig.Host.Calls);
            FrameInputJournal read;
            using (FileStream stream = File.OpenRead(Path.Combine(root, "s", FrameJournalSession.FramesFile)))
            {
                read = FrameInputJournal.Read(stream);
            }

            PlayerIntent intent = Assert.Single(Assert.Single(read.Frames).Intents);
            Assert.Equal(new PlayerIntent(Keeper, PlayerToolMode.Hand, Tile,
                PointerButtonTransition.Pressed | PointerButtonTransition.Released, rig.Tools.SelectedRoomId), intent);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void APressOffTheMap_BuildsAnIntentWithoutAPointAndAsksNoHover()
    {
        var rig = new Rig();
        rig.Queue(primary: true);
        Assert.Equal(["overview", "hud minimap", "resource", "minimap True", "over hud", "tile", "over hud"], rig.Host.Calls);
        Assert.Empty(rig.Pending);
    }

    /// <summary>Q957: the Temple offering is posted with the pointer's picked point (0x00408B39), not the tile's
    /// centre: the press enters at the frame's gates, and the host's picked point is asked only for the offering.</summary>
    [InstallFact]
    public void ATempleOfferingPostsThePickedPoint()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [(byte)0, PlayerIds.Neutral, Keeper.Value]);
        var at = new TilePos(2, 2);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                ref TileState tile = ref world.TileAtIndex(world.TileIndex(new TilePos(x, y)));
                RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Temple), Keeper);
            }
        }
        KeeperSpellDef spell = db.KeeperSpells.Values.First(s => s.KeeperSpellId != 4 && !KeeperSpellRules.TargetsAThing(s.TargetSelector) && s.ManaCost > 0);
        world.Player(Keeper).Mana = spell.ManaCost;
        var rig = new Rig(db, world);
        rig.Host.Tile = at;
        rig.Host.Position = new FpPosition2(new Fp32(at.X * Fp32.One + Fp32.One / 4), new Fp32(at.Y * Fp32.One + Fp32.One * 3 / 4));
        rig.Panel.Capture(world);
        rig.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(BottomPanelChoiceKind.Spell, spell.KeeperSpellId),
            PlayerToolMode.Hand, RoomTypeId.Portal), rig.Input, PressFixture.Query(db));

        rig.Queue(primary: true, primaryUp: true);

        OfferSpellToTempleCommand offering = Assert.IsType<OfferSpellToTempleCommand>(Assert.Single(rig.Pending));
        Assert.Equal(rig.Host.Position, offering.Position);
        Assert.Contains("position", rig.Host.Calls);
    }

    /// <summary>A place cast posts the picked point (<c>0x00408BBB</c>), and the tile's centre when the ray misses its plane.</summary>
    [Fact]
    public void APlaceCastPostsThePickedPoint()
    {
        Rig rig = PlaceCastRig(out _);
        rig.Host.Position = new FpPosition2(new Fp32(Tile.X * Fp32.One + Fp32.One / 4), new Fp32(Tile.Y * Fp32.One + Fp32.One * 3 / 4));
        rig.Queue(primary: true, primaryUp: true);
        Assert.Equal(new CastSpellAtPlaceCommand(Keeper, 9, Tile.X * Fp32.One + Fp32.One / 4, Tile.Y * Fp32.One + Fp32.One * 3 / 4),
            Assert.Single(rig.Pending));

        rig = PlaceCastRig(out _);
        rig.Queue(primary: true, primaryUp: true);
        Assert.Equal(new CastSpellAtPlaceCommand(Keeper, 9, CreatureState.CentreOf(Tile.X), CreatureState.CentreOf(Tile.Y)), Assert.Single(rig.Pending));
    }

    /// <summary>With location selector 4 a click on an unexplored tile posts nothing (<c>0x00408B97</c>-<c>0x00408BB5</c>);
    /// with the fog off it casts, as DK2 marks every tile explored then (<c>0x00451EF0</c>).</summary>
    [Theory]
    [InlineData(4, true, 0)]
    [InlineData(5, true, 1)]
    [InlineData(4, false, 1)]
    public void APlaceCastIntoTheDarkIsRefusedAtTheClickByItsLocationSelector(byte location, bool fog, int posted)
    {
        Rig rig = PlaceCastRig(out WorldState world, location, fog);
        world.Tile(Tile).ClearExploredBy(Keeper);
        rig.Queue(primary: true, primaryUp: true);
        Assert.Equal(posted, rig.Pending.Count);

        rig = PlaceCastRig(out _, location);
        rig.Queue(primary: true, primaryUp: true);
        Assert.Single(rig.Pending);
    }

    private static Rig PlaceCastRig(out WorldState world, byte location = 4, bool fog = true)
    {
        GameDatabase db = PressFixture.Database([PressFixture.Spell(9, targetSelector: 0) with { LocationSelector = location }]);
        world = PressFixture.World(db, fogOfWar: fog);
        world.Tile(Tile).SetExploredBy(Keeper);
        var rig = new Rig(db, world);
        rig.Host.Tile = Tile;
        rig.Panel.Capture(world);
        rig.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(BottomPanelChoiceKind.Spell, 9),
            PlayerToolMode.Hand, RoomTypeId.Portal), rig.Input, PressFixture.Query(db));
        return rig;
    }
}
