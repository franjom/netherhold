// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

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

        public void MinimapPress(in HudPress press)
        {
            Calls.Add("minimap " + press.Primary + AtMinimap?.Invoke());
        }

        public FpPosition2? PointerPosition(TilePos tile) { Calls.Add("position"); return null; }
        public Dk2Angle Heading = new Dk2Angle(300);
        public Dk2Angle ViewHeading() { return Heading; }
        public bool PointerOverHud() { Calls.Add("over hud"); return false; }
        public TilePos? PointerTile() { Calls.Add("tile"); return Tile; }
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

        public bool TryPressOverview(in HudPress press, out CreatureOverviewRequest request)
        {
            Calls.Add("overview");
            request = default;
            return false;
        }
        public void FocusCreature(FpPosition3 position)
        {
            Calls.Add("focus");
        }

        public ClassicHudAction PressMinimap(in HudPress press) { Calls.Add("hud minimap"); return ClassicHudAction.None; }
        public KeeperResourceKind Resource = KeeperResourceKind.None;
        public KeeperResourceKind ResourceAtPointer() { Calls.Add("resource"); return Resource; }
    }

    private sealed class Rig
    {
        public readonly GameDatabase Database = PressFixture.Database();
        public readonly WorldState World;
        public readonly ClassicHudControls Controls = new ClassicHudControls();
        public readonly HudToolState Tools = new HudToolState();
        public readonly PlayerInputTranslator Input = new PlayerInputTranslator();
        public readonly WorldView View;
        public readonly Host Host;
        public readonly BottomPanelView Panel;
        public readonly WorldPointerInput Pointer;
        public readonly List<PlayerCommand> Pending = [];

        public Rig(FrameJournalSession? journal = null)
        {
            World = PressFixture.World(Database);
            View = new WorldView(Database, Keeper);
            Host = new Host(Controls);
            Panel = PressFixture.Panel(Database);
            BottomPanelView panel = Panel;
            var pickups = new PickupFlow(View, null);
            var presses = new HudPressRouter(Controls, Tools, new CreatureOverview(Database, Keeper, (_, name) => name), panel, pickups,
                Keeper, Host);
            var clicks = new WorldClickCommands(Tools, Input, PressFixture.Query(Database), panel, Keeper, Host);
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
        Assert.Equal(["overview", "hud minimap", "resource", "minimap True"], rig.Host.Calls);
        Assert.Empty(rig.Pending);
    }

    [Fact]
    public void Watching_AHeldQueryToolStillLooksUnderThePointer()
    {
        var rig = new Rig();
        rig.Host.Tile = Tile;
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, rig.Panel);
        rig.Queue(primary: true, watching: true);
        Assert.Equal(["overview", "hud minimap", "resource", "over hud", "tile", "hover"], rig.Host.Calls);
        Assert.Empty(rig.Pending);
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
    public void AHeldQueryToolsRightPressTakesTheFrameBeforeTheMinimapAndTheWorld()
    {
        var rig = new Rig();
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, rig.Panel);
        rig.Queue(secondary: true);
        Assert.False(rig.Tools.QueryTool);
        Assert.DoesNotContain(rig.Host.Calls, c => c.StartsWith("minimap ", StringComparison.Ordinal) || c == "tile");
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
            var rig = new Rig(journal);
            rig.Host.Tile = Tile;
            journal.BeginFrame(new FrameInputRecord(), rig.Pending);
            rig.Queue(primary: true, primaryUp: true);
            journal.Close("done", rig.Pending, 0, null);

            Assert.Equal(["overview", "hud minimap", "resource", "minimap True", "tile", "over hud", "position", "hover"], rig.Host.Calls);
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
        Assert.Equal(["overview", "hud minimap", "resource", "minimap True", "tile", "over hud"], rig.Host.Calls);
        Assert.Empty(rig.Pending);
    }
}
