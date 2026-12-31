// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The engine-free bottom panel (ADR-0805): what it draws and how it answers the pointer,
/// with no install and no engine. A 16:9 screen is 3413.3 virtual units wide.</summary>
public sealed class BottomPanelHudTests
{
    private const float Wide = 1920f * 16 / 9;
    private static readonly HudRect RoomsTab = BottomPanelLayout.Tab((int)BottomPanelCategory.Rooms);

    private sealed class Art : IBottomPanelArt
    {
        public string? Icon(BottomPanelChoiceKey key)
        {
            return "icon " + key.Value;
        }

        public string Text(uint id)
        {
            return "text " + id;
        }
    }

    private static BottomPanelHud Panel()
    {
        return new BottomPanelHud(new Art(), new BottomPanelView(new GameDatabase([], [], [], new GlobalVariables()), PlayerIds.FirstKeeper, (_, name) => name));
    }

    private static HudFrame Build(BottomPanelHud hud, long now = 0)
    {
        var frame = new HudFrame();
        hud.Build(Wide, now, frame);
        return frame;
    }

    private static void Click(BottomPanelHud hud, HudRect at, bool shift = false)
    {
        float x = at.X + at.Width / 2, y = at.Y + at.Height / 2;
        Assert.True(hud.PointerDown(x, y, 0));
        Assert.True(hud.PointerUp(x, y, 0, shift, false, false));
    }

    [Fact]
    public void TheStoneAndRailSpanTheScreenBehindTheTabs()
    {
        HudFrame frame = Build(Panel());
        HudDraw[] draws = frame.Draws.ToArray();
        HudDraw[] stone = [.. draws.Where(d => d.Image.Path == "GUI\\Windows\\Panel-BG")];
        Assert.Equal((int)Math.Ceiling(Wide / 160), stone.Length);
        Assert.Equal(new HudRect(0, 1600, 160, 300), stone[0].Rect);
        Assert.Equal(Wide, stone[^1].Rect.X + stone[^1].Rect.Width, 3);
        // The metal pair covers the last 480 units; the wood stops where it starts.
        Assert.Equal(new HudRect(Wide - 480, 1460, 240, 128), draws.Single(d => d.Image.Path == "GUI\\Windows\\Bar-02").Rect);
        Assert.Equal(Wide - 480, draws.Where(d => d.Image.Path == "GUI\\Windows\\Bar-00").Max(d => d.Rect.X + d.Rect.Width), 3);
        // Back to front: the stone first, the tabs over the rail.
        Assert.Equal("GUI\\Windows\\Panel-BG", draws[0].Image.Path);
        Assert.True(Array.FindIndex(draws, d => d.Image.Path == "GUI\\Tabs\\t-rooms") > Array.FindIndex(draws, d => d.Image.Path == "GUI\\Windows\\Bar-03"));
    }

    [Fact]
    public void WithNoSpellOrWorkshopItemOnlyCreaturesAndRoomsTabsShow()
    {
        string[] tabs = [.. Build(Panel()).Draws.ToArray().Select(d => d.Image.Path!).Where(p => p.StartsWith("GUI\\Tabs\\"))];
        Assert.Equal(["GUI\\Tabs\\t-creatures", "GUI\\Tabs\\t-rooms"], tabs);
    }

    [Fact]
    public void HoveringATabDrawsTheAdditiveHighlightOverIt()
    {
        BottomPanelHud hud = Panel();
        Build(hud);
        hud.PointerMove(RoomsTab.X + 10, RoomsTab.Y + 10);
        HudDraw hover = Build(hud).Draws.ToArray().Single(d => d.Image.Path == "GUI\\Icons\\hilight");
        Assert.Equal(RoomsTab, hover.Rect);
        Assert.Equal(HudBlend.Additive, hover.Blend);
        Assert.Equal("text " + HudWidgetText.Tab(BottomPanelCategory.Rooms), hud.HoverText.TooltipName);

        hud.PointerLeave();
        Assert.DoesNotContain(Build(hud).Draws.ToArray(), d => d.Image.Path == "GUI\\Icons\\hilight");
    }

    [Fact]
    public void ClickingATabPostsItsButtonAndOpensIt()
    {
        BottomPanelHud hud = Panel();
        var posted = new List<GuiButtonTarget>();
        hud.GuiButton += posted.Add;
        Build(hud);
        Click(hud, RoomsTab);
        Assert.Equal([GuiButtonPairs.ForTab(BottomPanelCategory.Rooms)], posted);
        Assert.True(hud.OpenPanel.Contains(BottomPanelCategory.Rooms));
        Assert.False(hud.HasPointerCapture);
        Assert.Contains(Build(hud).Draws.ToArray(), d => d.Image.Path == "GUI\\Icons\\selected-room" && d.Rect == RoomsTab);
    }

    [Fact]
    public void AReleaseAwayFromThePressedWidgetDoesNothing()
    {
        BottomPanelHud hud = Panel();
        Build(hud);
        Assert.True(hud.PointerDown(RoomsTab.X + 1, RoomsTab.Y + 1, 0));
        Assert.True(hud.HasPointerCapture);
        Assert.True(hud.PointerUp(10, 10, 0, false, false, false));
        Assert.False(hud.HasPointerCapture);
        Assert.False(hud.OpenPanel.Contains(BottomPanelCategory.Rooms));
    }

    [Fact]
    public void ARightClickOnATabIsNotTakenAndAMismatchedReleaseKeepsThePress()
    {
        BottomPanelHud hud = Panel();
        Build(hud);
        Assert.False(hud.PointerDown(RoomsTab.X + 1, RoomsTab.Y + 1, 1));
        Assert.True(hud.PointerDown(RoomsTab.X + 1, RoomsTab.Y + 1, 0));
        Assert.False(hud.PointerUp(RoomsTab.X + 1, RoomsTab.Y + 1, 1, false, false, false));
        Assert.True(hud.HasPointerCapture);
    }

    /// <summary>Q2059: a Workshop slot's right click posts trap button (4, kind) and goes to the next door or trap of that kind
    /// (0x00416070, 0x00416119, 0x00416142); a spell's is not taken.</summary>
    [InstallTheory]
    [InlineData(BottomPanelChoiceKind.Door)]
    [InlineData(BottomPanelChoiceKind.Trap)]
    [InlineData(BottomPanelChoiceKind.Spell)]
    public void ARightClickOnAWorkshopSlotGoesToTheNextOfItsKind(BottomPanelChoiceKind kind)
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [PlayerIds.FirstKeeper], fogOfWarEnabled: false);
        var view = new BottomPanelView(db, PlayerIds.FirstKeeper, (_, name) => name);
        view.Capture(world);
        BottomPanelChoiceKey key = view.Choices.First(c => c.Kind == kind).Key;
        world.SetAvailability(PlayerIds.FirstKeeper, kind == BottomPanelChoiceKind.Door ? AvailabilityKind.Door
            : kind == BottomPanelChoiceKind.Trap ? AvailabilityKind.Trap : AvailabilityKind.Spell, key.Value, 4);
        view.Capture(world);
        var hud = new BottomPanelHud(new Art(), view);
        var calls = new List<string>();
        hud.GuiButton += target => calls.Add(target.ToString());
        hud.NavigateDoor += id => calls.Add("door " + id);
        hud.NavigateTrap += id => calls.Add("trap " + id);
        Build(hud);
        Click(hud, BottomPanelLayout.Tab((int)(kind == BottomPanelChoiceKind.Spell ? BottomPanelCategory.Spells : BottomPanelCategory.Workshop)));
        calls.Clear();
        HudRect slot = Build(hud).Draws.ToArray().Last(d => d.Image.Path == "icon " + key.Value).Rect;
        float x = slot.X + slot.Width / 2, y = slot.Y + slot.Height / 2;

        Assert.Equal(kind != BottomPanelChoiceKind.Spell, hud.PointerDown(x, y, 1));
        hud.PointerUp(x, y, 1, false, false, false);
        Assert.Equal(kind == BottomPanelChoiceKind.Spell ? []
            : [GuiButtonTarget.Trap(key.Value).ToString(), kind.ToString().ToLowerInvariant() + " " + key.Value], calls);
    }

    /// <summary>Q2193: a room the keeper owns but may not build (availability 4) is crossed out over its icon (0x0041416D), and its
    /// slot is in state 1 (0x00410A08): grey when too dear, lit under the pointer in front of the icon and behind the slash.</summary>
    [InstallFact]
    public void ARoomOwnedButNotForBuildingIsCrossedOutGreyedAndLit()
    {
        const string slash = "GUI\\Icons\\slash", hilight = "GUI\\Icons\\hilight";
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level4");
        PlayerId keeper = PlayerIds.FirstKeeper;
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level4")!,
            [PlayerIds.FirstKeeper], fogOfWarEnabled: false);
        RoomTypeId guard = RoomTypeId.GuardRoom;
        string name = "icon " + (byte)guard;
        Assert.Equal(4, world.Availability(keeper, AvailabilityKind.Room, (byte)guard));   // as the level ships it
        world.SetAvailability(keeper, AvailabilityKind.Room, (byte)RoomTypeId.Lair, 3);
        HudDraw[] none = Rooms(db, world, out _, out _);
        Assert.Contains(none, d => d.Image.Path == "icon " + (byte)RoomTypeId.Lair);
        Assert.DoesNotContain(none, d => d.Image.Path == slash || d.Image.Path == name);

        RoomRules.Place(db, ref world.Tile(1, 1), db.Room(guard), keeper);
        ref TileState vault = ref world.Tile(2, 1);
        RoomRules.Place(db, ref vault, db.Room(RoomTypeId.Treasury), keeper);
        vault.GoldHeld = 100000;
        HudDraw[] draws = Rooms(db, world, out BottomPanelHud hud, out BottomPanelView view);
        HudDraw icon = draws.Single(d => d.Image.Path == name);
        Assert.Equal(icon.Rect, Assert.Single(draws, d => d.Image.Path == slash).Rect);
        Assert.Equal(HudColor.White, icon.Tint);

        hud.PointerMove(icon.Rect.X + icon.Rect.Width / 2, icon.Rect.Y + icon.Rect.Height / 2);
        draws = Build(hud).Draws.ToArray();
        int at = Array.FindIndex(draws, d => d.Image.Path == name);
        int lit = Array.FindIndex(draws, d => d.Image.Path == hilight && d.Rect == icon.Rect), crossed = Array.FindIndex(draws, d => d.Image.Path == slash);
        Assert.True(at >= 0 && at < lit && lit < crossed);

        hud.FlashTarget = new HudFlashTarget((ushort)(1 | (byte)guard << 8));
        Assert.NotEqual(HudColor.White, Build(hud, 500).Draws.ToArray().Single(d => d.Image.Path == name).Tint);
        Assert.Equal(HudColor.White, Build(hud, 1000).Draws.ToArray().Single(d => d.Image.Path == name).Tint);
        // The click presses the slot, but only drops the tool held.
        Assert.True(view.Select(new BottomPanelChoiceKey(BottomPanelChoiceKind.Room, (byte)RoomTypeId.Lair)));
        view.Sounds.Clear();
        Click(hud, icon.Rect);
        Assert.Contains(view.Sounds.Pending, s => s.Id.Value == 0x104);
        Assert.Null(view.Selection.Choice);
        Assert.Equal(PlayerToolMode.Hand, view.Selection.Tool);

        vault.GoldHeld = 0;
        Assert.Equal(HudColor.Grey(100), Rooms(db, world, out _, out _).Single(d => d.Image.Path == name).Tint);
    }

    /// <summary>The Rooms panel as a fresh HUD draws it: a view keeps the gold and the owned rooms of a turn.</summary>
    private static HudDraw[] Rooms(GameDatabase db, WorldState world, out BottomPanelHud hud, out BottomPanelView view)
    {
        view = new BottomPanelView(db, PlayerIds.FirstKeeper, (_, name) => name);
        view.Capture(world);
        hud = new BottomPanelHud(new Art(), view);
        Build(hud);
        if (!hud.OpenPanel.Contains(BottomPanelCategory.Rooms))
        {
            Click(hud, RoomsTab);
        }

        return Build(hud).Draws.ToArray();
    }

    /// <summary>Q2168: a slot's status line is its description; an unknown (<c>?</c>) slot writes nothing (<c>0x0042D84E</c>).</summary>
    [InstallFact]
    public void HoveringASpellSlotWritesItsDescription()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [PlayerIds.FirstKeeper], fogOfWarEnabled: false);
        byte imp = db.KeeperSpell("Create Imp")!.KeeperSpellId;
        world.SetAvailability(PlayerIds.FirstKeeper, AvailabilityKind.Spell, imp, 4);
        var view = new BottomPanelView(db, PlayerIds.FirstKeeper, (_, name) => name);
        view.Capture(world);
        var hud = new BottomPanelHud(new Art(), view);
        Build(hud);
        Click(hud, BottomPanelLayout.Tab((int)BottomPanelCategory.Spells));
        HudRect slot = Build(hud).Draws.ToArray().Last(d => d.Image.Path == "icon " + imp).Rect;
        hud.PointerMove(slot.X + slot.Width / 2, slot.Y + slot.Height / 2);
        Assert.Equal("text 2212", hud.HoverText.TopStatus);

        world.SetAvailability(PlayerIds.FirstKeeper, AvailabilityKind.Spell, imp, 2);
        view.Capture(world);
        Build(hud);
        Assert.True(view.Choices.Single(c => c.Kind == BottomPanelChoiceKind.Spell && c.Key.Value == imp).Unknown);
        Assert.Equal("", hud.HoverText.TopStatus);
    }

    [Fact]
    public void ResizeCollapsesThePanelAndDropsTheStrip()
    {
        BottomPanelHud hud = Panel();
        var collapsed = new List<bool>();
        hud.CollapsedChanged += collapsed.Add;
        Build(hud);
        Click(hud, new HudRect(472 + 544, 1460, 128, 128));
        Assert.Equal([true], collapsed);
        int drop = ClassicCamera.CollapsedPanelTop - ClassicCamera.ExpandedPanelTop;
        HudDraw rooms = Build(hud).Draws.ToArray().Single(d => d.Image.Path == "GUI\\Tabs\\t-rooms");
        Assert.Equal(RoomsTab.Y + drop, rooms.Rect.Y);
        Assert.Equal(1460 + drop, hud.Bounds.Y);
        Assert.DoesNotContain(Build(hud).Draws.ToArray(), d => d.Image.Path == "GUI\\Spells\\reaper_talisman-00");
    }

    // The generic press asks slot 7's 0x104 (0x0052BDF6) before the callback 0x004167D0 asks 0x135 (collapse) or 0x134.
    [Fact]
    public void ResizeAsksTheButtonsPressThenTheCollapseOrExpandSound()
    {
        BottomPanelHud hud = Panel();
        Build(hud);
        var resize = new HudRect(472 + 544, 1460, 128, 128);
        Click(hud, resize);
        Assert.Equal([("gui_button_size", 0x104u), ("gui_button_size", 0x135u)],
            hud.Sounds.Pending.Select(s => (s.Category.Name, s.Id.Value)));
        hud.Sounds.Clear();
        Build(hud);
        int drop = ClassicCamera.CollapsedPanelTop - ClassicCamera.ExpandedPanelTop;
        Click(hud, resize with { Y = resize.Y + drop });
        Assert.Equal([("gui_button_size", 0x104u), ("gui_button_size", 0x134u)],
            hud.Sounds.Pending.Select(s => (s.Category.Name, s.Id.Value)));
    }

    [Fact]
    public void AStillPointerLosesTheResizeHoverWhenTheButtonDrops()
    {
        BottomPanelHud hud = Panel();
        var resize = new HudRect(472 + 544, 1460, 128, 128);
        Build(hud);
        hud.PointerMove(resize.X + 64, resize.Y + 10);
        Assert.Equal("text " + HudWidgetText.ResizePanel, hud.HoverText.TooltipName);
        Click(hud, resize);
        Build(hud);
        hud.Repick();
        Assert.Equal("", hud.HoverText.TooltipName);
    }

    [Fact]
    public void AHiddenPanelDrawsNothingAndTakesNoPointer()
    {
        BottomPanelHud hud = Panel();
        Build(hud);
        hud.SetVisibility(new HudVisibility(ShowNormalHud: false, AllowOrdinaryInput: false));
        Assert.Equal(0, Build(hud).Count);
        Assert.Equal(-1, hud.HitAction(RoomsTab.X + 1, RoomsTab.Y + 1));
        Assert.False(hud.ContainsPointer(600, 1700));
    }

    [Fact]
    public void ThePanelClaimsTheStripAndTheReaperButNotTheWorldAbove()
    {
        BottomPanelHud hud = Panel();
        Build(hud);
        Assert.True(hud.ContainsPointer(600, 1700));
        Assert.True(hud.ContainsPointer(Wide - 200, 1700));
        Assert.False(hud.ContainsPointer(600, 1000));
        Assert.False(hud.ContainsPointer(100, 1700));   // under the minimap
    }

    [Fact]
    public void AnUnchangedPanelBuildsTheSameFrame()
    {
        BottomPanelHud hud = Panel();
        HudFrame first = Build(hud), copy = new HudFrame();
        copy.CopyFrom(first);
        Assert.True(Build(hud).SameAs(copy));
        hud.PointerMove(RoomsTab.X + 1, RoomsTab.Y + 1);
        Assert.False(Build(hud).SameAs(copy));
    }

    [Theory]
    [InlineData(25, 4)]
    [InlineData(50, 5)]
    [InlineData(99, 7)]
    [InlineData(0, 0)]
    [InlineData(100, 0)]
    public void ASectorFanReachesTheCornersItSweepsPast(int percent, int vertices)
    {
        Span<HudVertex> fan = stackalloc HudVertex[HudSector.MaxVertices];
        Assert.Equal(vertices, HudSector.Fan(new HudRect(0, 0, 128, 128), percent, fan));
        if (vertices == 0)
        {
            return;
        }

        Assert.Equal(new HudVertex(64, 64, .5f, .5f), fan[0]);
        Assert.Equal(new HudVertex(64, 0, .5f, 0), fan[1]);
    }

    [Fact]
    public void HalfASectorEndsAtSixOClock()
    {
        Span<HudVertex> fan = stackalloc HudVertex[HudSector.MaxVertices];
        int n = HudSector.Fan(new HudRect(0, 0, 128, 128), 50, fan);
        Assert.Equal(64, fan[n - 1].X, 3);
        Assert.Equal(128, fan[n - 1].Y, 3);
    }

    [Fact]
    public void TheTalismanKeepsItsQuartersClockwiseFromTheTopLeft()
    {
        byte[] opaque = [.. Enumerable.Repeat((byte)255, 2 * 2 * 4)];
        static bool[] Kept(byte[] p)
        {
            return [p[3] != 0, p[7] != 0, p[11] != 0, p[15] != 0];   // TL, TR, BL, BR
        }

        Assert.Equal([true, false, false, false], Kept(HudImagePixels.Apply(opaque, 2, 2, new HudImage("t", HudImageVariant.TalismanArc, 1))));
        Assert.Equal([true, true, false, false], Kept(HudImagePixels.Apply(opaque, 2, 2, new HudImage("t", HudImageVariant.TalismanArc, 2))));
        Assert.Equal([true, true, false, true], Kept(HudImagePixels.Apply(opaque, 2, 2, new HudImage("t", HudImageVariant.TalismanArc, 3))));
        Assert.Equal([false, false, false, true], Kept(HudImagePixels.Apply(opaque, 2, 2, new HudImage("t", HudImageVariant.TalismanQuarter, 3))));
        Assert.All(opaque, b => Assert.Equal(255, b));
    }

    [Fact]
    public void TheAdditiveStandInScalesColourToFullAndMovesBrightnessIntoAlpha()
    {
        byte[] baked = HudImagePixels.AdditiveOverAlpha([100, 50, 0, 255, 0, 0, 0, 255]);
        Assert.Equal(new byte[] { 255, 127, 0, 100, 0, 0, 0, 0 }, baked);
    }
}
