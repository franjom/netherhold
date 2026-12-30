// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Q2429: an opened message and a creature query are one box, menu 40, and interface <c>+0x4B1D</c> says which
/// it shows (<c>0x00426EF0</c>, <c>0x004242F0</c>).</summary>
public sealed class DetailsMenuTests
{
    private static readonly PlayerId Keeper = PlayerIds.FirstKeeper;
    private static readonly HudScreen FullHd = new HudScreen(1920, 1080);
    private static readonly HudVisibility Shown = new HudVisibility(ShowNormalHud: true, AllowOrdinaryInput: true);
    private static readonly BitmapFont Font = new BitmapFont(10, [new BitmapGlyph('A', 2, 2, 0, 0, 3, [15, 15, 15, 15])]);

    private sealed class NoNames : IClassicCreatureNames
    {
        public string Name(CreatureNameIndex index)
        {
            return "";
        }

        public string BloodGroup(CreatureBloodGroupIndex index)
        {
            return "";
        }
    }

    private sealed class Art : IBottomPanelArt
    {
        public string? Icon(BottomPanelChoiceKey key)
        {
            return null;
        }

        public string Text(uint id)
        {
            return "";
        }
    }

    /// <summary>Level 1 with an Imp and two posted messages, and both views over one box.</summary>
    private sealed class Rig
    {
        public readonly WorldState World;
        public readonly CreatureState Imp;
        public readonly PlayerMessage First, Second;
        public readonly MessageTabsView Messages;
        public readonly CreatureQueryView Query;
        private readonly MessageTabsHud _messagesHud;
        private readonly CreatureQueryHud _queryHud = new CreatureQueryHud(_ => Font);

        public Rig()
        {
            GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
            World = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [Keeper.Value], fogOfWarEnabled: false);
            Imp = World.SpawnCreature(db, db.CreatureByName("Imp")!.CreatureId, Keeper, new TilePos(8, 8));
            First = World.Messages.Post(World, Keeper.Value, PlayerMessageKind.HeartAttacked, 0, 0)!.Value;
            Second = World.Messages.Post(World, Keeper.Value, PlayerMessageKind.PaydayStarted, 0, 0)!.Value;
            var menu = new DetailsMenu();
            Messages = new MessageTabsView(Keeper, db, menu);
            Query = new CreatureQueryView(db, _ => "A", Keeper, new NoNames(), menu);
            _messagesHud = new MessageTabsHud(new Art(), Messages, _ => Font, r => "message " + r, _ => "");
        }

        /// <summary>One frame of the box, as the host draws it: the message's part, then the query's.</summary>
        public (HudDraw[] Message, HudDraw[] Query) Frame()
        {
            Messages.Capture(World, 1000);
            var message = new HudFrame();
            _messagesHud.Build(FullHd, 1920, Shown, collapsed: false, default, default, message);
            CreatureQuerySnapshot snapshot = Query.Capture(World);
            var query = new HudFrame();
            _queryHud.Build(FullHd, snapshot, Shown, !Query.Shown, query);
            return ([.. message.Draws.ToArray().Where(IsBox)], query.Draws.ToArray());
        }

        /// <summary>A left press on the Review Objective button at the left end of the tabs.</summary>
        public void PressObjective()
        {
            Assert.True(_messagesHud.PointerDown(1112 + 44, 1460 + 64, 0));
        }

        private static bool IsBox(HudDraw draw)
        {
            return draw.Image.Text != null || draw.Image.Path is string path
                && (path.Contains("text_box-") || path.Contains("mt-exit") || path.Contains("mt-tick"));
        }
    }

    [InstallFact]
    public void AQueryTakesTheBoxFromAMessageAndCancellingItClosesTheBox()
    {
        var rig = new Rig();
        rig.Frame();
        rig.Messages.OpenTab(0);
        (HudDraw[] message, HudDraw[] query) = rig.Frame();
        Assert.NotEmpty(message);
        Assert.Empty(query);

        rig.Query.Query(new CreatureQueryTarget(rig.Imp.Id));
        (message, query) = rig.Frame();
        Assert.Empty(message);
        Assert.NotEmpty(query);
        Assert.Null(rig.Messages.Open);

        rig.Query.Clear();                      // 0x0040958C
        (message, query) = rig.Frame();
        Assert.Empty(message);
        Assert.Empty(query);
    }

    /// <summary>0x00423F50 copies the record and shows the box, but leaves the mode to the query.</summary>
    [InstallFact]
    public void AMessageOpenedDuringAQueryIsReadButTheQueryKeepsTheBox()
    {
        var rig = new Rig();
        rig.Query.Query(new CreatureQueryTarget(rig.Imp.Id));
        rig.Frame();
        rig.Messages.OpenTab(1);
        (HudDraw[] message, HudDraw[] query) = rig.Frame();
        Assert.Empty(message);
        Assert.NotEmpty(query);
        Assert.True(rig.Messages.MessageById(rig.Second.Id)!.Value.Tab.Opened);

        string details = TextOf(query);
        rig.World.RemoveCreature(rig.Imp.Id);   // 0x004245B7: the message's buttons, over the text the query left (0x00424364)
        rig.Frame();
        (message, query) = rig.Frame();
        Assert.Equal(rig.Second.Id, rig.Messages.Open?.Id);
        Assert.Equal(details, TextOf(message));
        Assert.Empty(query);

        rig.Messages.OpenTab(1);                // 0x00423F50 forgets the drawn position, so the message is drawn
        Assert.Equal("message " + rig.Messages.Reference(rig.Second), TextOf(rig.Frame().Message));
    }

    private static string TextOf(HudDraw[] draws)
    {
        return Assert.Single(draws, d => d.Image.Text != null).Image.Text!.Text;
    }

    /// <summary>The box still shows when the queried creature is gone, with the buttons of a message that was closed.</summary>
    [InstallFact]
    public void AClosedMessagesButtonsAreBackWhenTheQueriedCreatureIsGone()
    {
        var rig = new Rig();
        rig.Frame();
        rig.Messages.OpenTab(0);
        rig.Messages.CloseOpen();
        Assert.Null(rig.Messages.Open);
        rig.Query.Query(new CreatureQueryTarget(rig.Imp.Id));
        rig.Frame();
        rig.World.RemoveCreature(rig.Imp.Id);
        rig.Frame();
        Assert.Equal(rig.First.Id, rig.Messages.Open?.Id);
        rig.Messages.CloseOpen();
        Assert.Empty(rig.Frame().Message);
    }

    /// <summary>The query's text stays under the exit and the tick.</summary>
    [InstallFact]
    public void WithNoMessageEverOpenedTheBoxOfAGoneCreatureKeepsItsText()
    {
        var rig = new Rig();
        rig.Query.Query(new CreatureQueryTarget(rig.Imp.Id));
        string details = TextOf(rig.Frame().Query);
        rig.World.RemoveCreature(rig.Imp.Id);
        rig.Frame();
        HudDraw[] box = rig.Frame().Message;
        Assert.Equal(details, TextOf(box));
        Assert.Single(box, d => d.Image.Path == "GUI\\Tabs\\Messages\\mt-exit-00");
        Assert.Single(box, d => d.Image.Path == "GUI\\Tabs\\Messages\\mt-tick-00");
        rig.Messages.DismissOpen();
        Assert.Empty(rig.Frame().Message);
    }

    /// <summary>0x004288C0 hides menu 40 while Review Objective is open and shows it again after, whichever text it holds.</summary>
    [InstallFact]
    public void TheObjectiveHidesTheQueryUntilItCloses()
    {
        var rig = new Rig();
        rig.Query.Query(new CreatureQueryTarget(rig.Imp.Id));
        Assert.NotEmpty(rig.Frame().Query);
        rig.PressObjective();
        Assert.True(rig.Messages.ObjectiveOpen);
        Assert.Empty(rig.Frame().Query);
        rig.PressObjective();
        Assert.NotEmpty(rig.Frame().Query);
    }

    /// <summary>0x004242BF asks only whether the tab's message is the last the box took.</summary>
    [InstallFact]
    public void ARightClickOnTheLastOpenedTabHidesTheQueryToo()
    {
        var rig = new Rig();
        rig.Frame();
        rig.Messages.OpenTab(0);
        rig.Query.Query(new CreatureQueryTarget(rig.Imp.Id));
        rig.Frame();
        rig.Messages.DismissTab(1);
        Assert.NotEmpty(rig.Frame().Query);
        rig.Messages.DismissTab(0);
        Assert.Empty(rig.Frame().Query);
        Assert.Equal(rig.Imp.Id, rig.Query.Target.Value);
    }
}
