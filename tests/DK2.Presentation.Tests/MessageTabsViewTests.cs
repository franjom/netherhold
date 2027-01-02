// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Menu39's message tabs (message-tabs.md): the first eight of the viewer's records,
/// oldest first, each sliding in from the right and flashing until opened; the interface's
/// dismissed and opened bits; the type table's strings and graphics.</summary>
public sealed class MessageTabsViewTests
{
    [InstallFact]
    public void TheLibraryFurnitureWarningGetsItsTabButRetainsTheNativeMissingGoto()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        WorldState world = MessageWorld();
        RoomInstance room = RoomIndex.Build(world, database).First(r => r.OwnerPlayerId == PlayerIds.FirstKeeper);
        int roomTag = SlabChain.FirstSlab(world, room);
        PlayerMessage warning = world.Messages.Post(world, PlayerIds.FirstKeeper,
            PlayerMessageKind.LibraryStorageUnavailable, roomTag, 0) ?? throw new InvalidOperationException("Warning refused.");
        var view = new MessageTabsView(PlayerIds.FirstKeeper, database);

        view.Capture(world, 1000);

        Assert.Equal(1, Assert.Single(view.Tabs).Graphic);
        Assert.Equal(-10394, MessageTypeTable.StringReference(25, roomTag));
        Assert.Null(view.Location(world, warning));
        Assert.NotNull(view.Location(world, warning with { Data2 = roomTag }));
    }

    [InstallFact]
    public void ASlidingTabRequestsStartSlideAndLandingOnOneVoice()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [PlayerIds.FirstKeeper], fogOfWarEnabled: false);
        world.Messages.Post(world, PlayerIds.FirstKeeper, PlayerMessageKind.HeartAttacked, 0, 0);
        var view = new MessageTabsView(PlayerIds.FirstKeeper);
        view.Capture(world, 1000); view.Capture(world, 1010); view.Capture(world, 1640); view.Capture(world, 1650);
        Assert.Equal(new uint[] { 0x320, 0x321, 0x322 }, view.Sounds.Pending.Select(r => r.Id.Value));
        Assert.All(view.Sounds.Pending, r => Assert.Equal(new SoundVoiceId(1), r.Voice));
    }

    // 0x00403DE0..0x00403E27 skips 0x00407260 in path mode; speech is separate.
    [InstallFact]
    public void HiddenHud_00403E27_ObservesMessagesWithoutTabSoundsOrSuppressingSpeech()
    {
        WorldState world = MessageWorld();
        world.Messages.Post(world, PlayerIds.FirstKeeper, PlayerMessageKind.HeartAttacked, 0, 0);
        var view = new MessageTabsView(PlayerIds.FirstKeeper);
        view.Capture(world, 1000, new HudVisibility(false, false));
        view.Capture(world, 1010, new HudVisibility(false, false));
        Assert.Empty(view.Tabs);
        Assert.Empty(view.Sounds.Pending);
        Assert.Single(view.Speech.Pending);
    }

    // Row 65 (0x006A0D8A): string reference -10387, a tab, graphic 1.
    [InstallFact]
    public void ARisenSkeletonIsSpokenByTheMentorAndGetsATab()
    {
        WorldState world = MessageWorld();
        world.Messages.Post(world, PlayerIds.FirstKeeper, PlayerMessageKind.PrisonerRoseAsSkeleton, 0, 0);
        var view = new MessageTabsView(PlayerIds.FirstKeeper);
        view.Capture(world, 1000);
        SoundRequest spoken = Assert.Single(view.Speech.Pending);
        Assert.Equal((SoundCategory.Mentor, 388u), (spoken.Category, spoken.Id.Value));
        Assert.Single(view.Tabs);
    }

    /// <summary>The Mentor line of each type, from the bytes of the table 0x006A0B00 and its lists: reference minus 9999. A
    /// door or trap beyond the keeper's money speaks the default line of 55 (0x006A06B8).</summary>
    [InstallTheory]
    [InlineData(PlayerMessageKind.PortalAtCreatureLimit, 0, 375u)]
    [InlineData(PlayerMessageKind.PortalsAtCreatureLimit, 0, 376u)]
    [InlineData(PlayerMessageKind.CreatureRebelled, 7, 507u)]
    [InlineData(PlayerMessageKind.TrainingUnpaid, PlayerMessageQueue.BlueprintUnpaidVariant, 446u)]
    [InlineData(PlayerMessageKind.CreatureImprisoned, 7, 384u)]
    [InlineData(PlayerMessageKind.PrisonerHungry, 7, 1347u)]
    [InlineData(PlayerMessageKind.PrisonersReleased, 7, 390u)]
    [InlineData(PlayerMessageKind.GraveyardRaised, 7, 374u)]
    [InlineData(PlayerMessageKind.RivalHeartFell, 4, 1520u)]
    [InlineData(PlayerMessageKind.ContentRemark, 1, 509u)]
    [InlineData(PlayerMessageKind.ContentRemark, 8, 516u)]
    [InlineData(PlayerMessageKind.MentorRemark, 1, 1168u)]
    [InlineData(PlayerMessageKind.MentorRemark, 10, 1180u)]
    [InlineData(PlayerMessageKind.MentorRemark, 24, 1195u)]
    [InlineData(PlayerMessageKind.MentorRemark, 27, 1199u)]
    [InlineData(PlayerMessageKind.OneShotReaperReady, 0, 1159u)]
    [InlineData(PlayerMessageKind.ReaperManaLow, 0, 1350u)]
    [InlineData(PlayerMessageKind.SaturdayDance, 0, 371u)]
    public void ANewMessageAsksTheMentorForItsOwnLineOnce(PlayerMessageKind kind, int data1, uint line)
    {
        WorldState world = MessageWorld();
        Assert.NotNull(world.Messages.Post(world, PlayerIds.FirstKeeper, kind, data1, 0));
        var view = new MessageTabsView(PlayerIds.FirstKeeper);
        view.Capture(world, 1000);
        view.Capture(world, 1010);
        SoundRequest spoken = Assert.Single(view.Speech.Pending);
        Assert.Equal((SoundCategory.Mentor, line), (spoken.Category, spoken.Id.Value));
    }

    // 0x004C4600 stamps insertion; 0x00423D8D skips landing when the slot never slid.
    [InstallFact]
    public void RestoredHud_00423D8D_DoesNotRestartAnExpiredSlideOrPlayItsLanding()
    {
        WorldState world = MessageWorld();
        world.Messages.Post(world, PlayerIds.FirstKeeper, PlayerMessageKind.HeartAttacked, 0, 0);
        var view = new MessageTabsView(PlayerIds.FirstKeeper);
        view.Capture(world, 1000, new HudVisibility(false, false));
        view.Capture(world, 1640);
        Assert.Equal(MessageTabsView.SlotWidth, Assert.Single(view.Tabs).LocalX);
        Assert.Empty(view.Sounds.Pending);
    }

    [InstallFact]
    public void RestoredHud_00423CF3_UsesTheRemainingSlideTimeAndThenLandsOnce()
    {
        WorldState world = MessageWorld();
        world.Messages.Post(world, PlayerIds.FirstKeeper, PlayerMessageKind.HeartAttacked, 0, 0);
        var view = new MessageTabsView(PlayerIds.FirstKeeper);
        view.Capture(world, 1000, new HudVisibility(false, false));
        view.Capture(world, 1410);
        Assert.Equal(88 + 1020 - 16 * 41, Assert.Single(view.Tabs).LocalX);
        view.Capture(world, 1420);
        view.Capture(world, 1640);
        view.Capture(world, 1650);
        Assert.Equal(new uint[] { 0x320, 0x321, 0x322 }, view.Sounds.Pending.Select(r => r.Id.Value));
    }

    // The state byte at interface +0x32 + slot survives a change of message id.
    [InstallFact]
    public void ReusedSlot_00423D04_KeepsItsSlideStateAndVoice()
    {
        WorldState world = MessageWorld();
        world.Messages.Post(world, PlayerIds.FirstKeeper, PlayerMessageKind.HeartAttacked, 0, 0);
        var view = new MessageTabsView(PlayerIds.FirstKeeper);
        view.Capture(world, 1000);
        view.DismissTab(0);
        world.Messages.Post(world, PlayerIds.FirstKeeper, PlayerMessageKind.LowManaWarning, 1, 0);
        view.Capture(world, 1100);
        Assert.Equal(new uint[] { 0x320, 0x321 }, view.Sounds.Pending.Select(r => r.Id.Value));
        Assert.All(view.Sounds.Pending, r => Assert.Equal(new SoundVoiceId(1), r.Voice));
    }

    private static WorldState MessageWorld()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        return WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [PlayerIds.FirstKeeper], fogOfWarEnabled: false);
    }

    [Fact]
    public void TheTypeTableGivesEachTypeItsStringAndTabGraphic()
    {
        Assert.Equal(-10345, MessageTypeTable.StringReference(1, 0));   // Speech 345, "Your Dungeon Heart is under attack!"
        Assert.Equal(3, MessageTypeTable.Graphic(1));                    // mt-fight
        Assert.Equal(-11299, MessageTypeTable.StringReference(5, 3));   // Speech 1299, "The King is dying!"
        Assert.Equal(0, MessageTypeTable.StringReference(5, 23));        // off the list: the terminator's
        Assert.Equal(-10042, MessageTypeTable.StringReference(23, 1));   // the list before the table (0x0069FFB0)
        Assert.Equal(1, MessageTypeTable.Graphic(6));                    // graphic 0 reads as mt-info
        Assert.Equal(2, MessageTypeTable.Graphic(13));                   // mt-creature
        Assert.Equal(MessageTypeTable.StringReference(0, 0), MessageTypeTable.StringReference(250, 0));
    }

    [InstallFact]
    public void TheFirstEightRecordsTabOldestFirstSlidingInAndAnOpenedOneStopsFlashing_FlashTurnAssumedTickPlusOne()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        PlayerId keeper = PlayerIds.FirstKeeper;
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [keeper.Value], fogOfWarEnabled: false);
        var posted = new List<PlayerMessage>();
        posted.Add(world.Messages.Post(world, keeper.Value, PlayerMessageKind.HeartAttacked, 0, 0)!.Value);
        for (int v = 1; v <= 4; v++)
        {
            posted.Add(world.Messages.Post(world, keeper.Value, PlayerMessageKind.LowManaWarning, v, 0)!.Value);
        }

        for (int v = 1; v <= 5; v++)
        {
            posted.Add(world.Messages.Post(world, keeper.Value, PlayerMessageKind.ManaShortfall, v, 0)!.Value);
        }

        var view = new MessageTabsView(keeper);

        view.Capture(world, 1000);
        Assert.Equal(posted.Take(8).Select(m => m.Id), view.Tabs.Select(t => t.MessageId));
        Assert.Equal(3, view.Tabs[0].Graphic);
        Assert.Equal(88 + 1020, view.Tabs[0].LocalX);           // the slide starts 1020 to the right
        Assert.All(view.Tabs, t => Assert.Equal(2, t.Frame));   // tick 0 is DK2's odd turn 1

        view.Capture(world, 1640);
        Assert.Equal([88, 176, 264, 352, 440, 528, 616, 704], view.Tabs.Select(t => t.LocalX));

        view.OpenTab(1);
        Assert.Equal(posted[1].Id, view.Open?.Id);
        view.Hovered = 2;
        view.Capture(world, 1700);
        Assert.Equal([2, 0, 1], view.Tabs.Take(3).Select(t => t.Frame));

        // Dismissed, the first tab goes; the ninth record still waits, as only eight are examined.
        view.Hovered = -1;
        view.DismissTab(0);
        view.Capture(world, 1800);
        Assert.Equal(posted.Skip(1).Take(7).Select(m => m.Id), view.Tabs.Select(t => t.MessageId));
        view.DismissOpen();
        Assert.Null(view.Open);
    }

    /// <summary>Q2392: menu40 draws a copy of the record (0x00424035, read at 0x0042438D), so an expired message
    /// stays open with the line it was posted with; the exit button and another tab's right click work as before.</summary>
    [InstallFact]
    public void AnOpenMessageOutlivesItsRecordUntilItIsClosed()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        PlayerId keeper = PlayerIds.FirstKeeper;
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [keeper.Value], fogOfWarEnabled: false);
        CreatureState imp = world.SpawnCreature(db, db.CreatureByName("Imp")!.CreatureId, keeper.Value, new TilePos(8, 8));
        PlayerMessage unhappy = world.Messages.Post(world, keeper.Value, PlayerMessageKind.CreatureUnhappy, 4, imp.Id)!.Value;
        var clock = new GameSimulation(db, world, 1, []);
        var view = new MessageTabsView(keeper, db);
        view.Capture(world, 1000);
        view.OpenTab(0);
        int line = view.Reference(unhappy);
        Assert.NotEqual(MessageTabsView.StringReference(unhappy), line);

        clock.Run(100);
        PlayerMessage later = world.Messages.Post(world, keeper.Value, PlayerMessageKind.HeartAttacked, 0, 0)!.Value;
        clock.Run(150);
        Assert.DoesNotContain(world.Messages.Entries, m => m.Id == unhappy.Id);
        view.Capture(world, 2000);
        Assert.Equal(later.Id, Assert.Single(view.Tabs).MessageId);
        Assert.Equal(unhappy.Id, view.Open?.Id);
        Assert.Equal(line, view.Reference(unhappy));

        view.DismissTab(0);                 // another message's tab (0x004242BF compares ids)
        view.Capture(world, 2100);
        Assert.Empty(view.Tabs);
        Assert.Equal(unhappy.Id, view.Open?.Id);
        view.DismissOpen();
        Assert.Null(view.Open);
    }

    /// <summary>0x004C4600 types 17 and 18: Speech <c>base + complaint</c>, base the creature's
    /// unhappy or angry line (file 0xD05/0xD07), fixed when the message is posted.</summary>
    [InstallFact]
    public void AnUnhappyOrAngryTabNamesTheCreaturesOwnLineForItsComplaint()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef impDef = db.Creatures.Values.Single(c => c.Name == "Imp");
        Assert.Equal((585, 855, 1117), ((int)impDef.UnhappySpeechId, (int)impDef.AngrySpeechId, (int)impDef.LeftSpeechId));

        PlayerId keeper = PlayerIds.FirstKeeper;
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [keeper.Value], fogOfWarEnabled: false);
        CreatureState imp = world.SpawnCreature(db, impDef.CreatureId, keeper, new TilePos(1, 1));
        PlayerMessage unhappy = world.Messages.Post(world, keeper.Value, PlayerMessageKind.CreatureUnhappy,
            (int)AngerComplaint.Slapped, imp.Id)!.Value;
        PlayerMessage angry = world.Messages.Post(world, keeper.Value, PlayerMessageKind.CreatureAngry,
            (int)AngerComplaint.NoFood, imp.Id)!.Value;
        var view = new MessageTabsView(keeper, db);
        view.Capture(world, 0);
        Assert.Equal(-10000 - 589, view.Reference(unhappy));   // "An Imp has become unhappy because it has been slapped"
        Assert.Equal(-10000 - 856, view.Reference(angry));     // "... angry because it has no food"
        Assert.Equal(MessageTabsView.StringReference(unhappy), new MessageTabsView(keeper).Reference(unhappy));
    }

    /// <summary>Level 20 raises the King's party from a condition on level time 30 alone; the keeper hears of him (Q1754).</summary>
    [InstallFact]
    public void Level20TellsTheKeeperThatTheKingHasCome()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, "Level20");
        GameSimulation simulation = level.CreateSimulation(1, fogOfWarEnabled: true);
        var view = new MessageTabsView(PlayerIds.FirstKeeper, level.Database);
        PlayerMessage? told = null;
        for (int i = 0; i < 200 && told is null; i++)
        {
            simulation.Tick(InputFrame.Empty);
            foreach (PlayerMessage message in simulation.World.Messages.Entries)
            {
                told = message.PlayerId == PlayerIds.FirstKeeper && message.Kind == PlayerMessageKind.KingArrived ? message : told;
            }
        }

        PlayerMessage king = told ?? throw new InvalidOperationException("The King was not announced.");
        Assert.True(simulation.World.CurrentTick.Value >= 30 * SimulationTiming.TicksPerSecond);
        Assert.Equal((byte)21, simulation.World.CreatureById(king.Data2)!.CreatureTypeId);
        view.Capture(simulation.World, 1000);
        Assert.Contains(view.Tabs, t => t.MessageId == king.Id);
        Assert.Equal(-10000 - 1297, view.Reference(king));   // "The King has entered your realm"
        Assert.NotNull(view.Location(simulation.World, king));
    }

    /// <summary>0x004C42E0 saves the record's first 0x30 bytes: the dismissed and opened bits (+0x2A), the slide
    /// stamp (+0x2C) and the string reference (+0x0F). The interface writes them outside the turn, so no hash moves.</summary>
    [InstallFact]
    public void ALoadedGameKeepsDismissedAndOpenedTabs_AndNeitherSlidesNorSpeaksAgain()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, "Level1");
        GameDatabase db = level.Database;
        GameSimulation simulation = level.CreateSimulation(1, fogOfWarEnabled: false);
        WorldState world = simulation.World;
        PlayerId keeper = PlayerIds.FirstKeeper;
        CreatureState imp = world.SpawnCreature(db, db.Creatures.Values.Single(c => c.Name == "Imp").CreatureId, keeper, new TilePos(3, 4));
        PlayerMessage Post(PlayerMessageKind kind, int data1, int data2)
        {
            return world.Messages.Post(world, keeper.Value, kind, data1, data2) ?? throw new InvalidOperationException("Refused.");
        }

        PlayerMessage dismissed = Post(PlayerMessageKind.HeartAttacked, 5, 6);
        PlayerMessage opened = Post(PlayerMessageKind.CreatureUnhappy, (int)AngerComplaint.Slapped, imp.Id);
        PlayerMessage untouched = Post(PlayerMessageKind.PrisonerRoseAsSkeleton, 0, 0);
        ulong hash = simulation.StateHash();
        var before = new MessageTabsView(keeper, db);
        before.Capture(world, 1000);
        Assert.Equal(3, before.Speech.Pending.Count);
        before.DismissTab(0);
        before.Capture(world, 1010);
        before.OpenTab(0);
        Assert.Equal(hash, simulation.StateHash());
        world.RemoveCreature(imp.Id);   // its line was taken at the post
        byte[] saved = WorldSnapshot.ToBytes(simulation);
        // Posted, but never met by the interface: a loaded game still tells it.
        PlayerMessage unmet = Post(PlayerMessageKind.LowManaWarning, 1, 0);
        byte[] savedUnmet = WorldSnapshot.ToBytes(simulation);

        GameSimulation resumed = WorldSnapshot.FromBytes(saved, db);
        WorldState loaded = resumed.World;
        var after = new MessageTabsView(keeper, db);
        after.Capture(loaded, 50);

        Assert.DoesNotContain(after.Tabs, t => t.MessageId == dismissed.Id);
        Assert.Equal([(opened.Id, 88), (untouched.Id, 176)], after.Tabs.Select(t => (t.MessageId, t.LocalX)));
        Assert.Equal(-10000 - 589, after.Reference(opened));
        Assert.Empty(after.Sounds.Pending);
        Assert.Empty(after.Speech.Pending);
        bool flashed = false;
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(0, after.Tabs[0].Frame);
            flashed |= after.Tabs[1].Frame == 2;
            resumed.Tick(InputFrame.Empty);
            after.Capture(loaded, 60);
        }

        Assert.True(flashed);

        after = new MessageTabsView(keeper, db);
        after.Capture(WorldSnapshot.FromBytes(savedUnmet, db).World, 50);
        Assert.Equal(unmet.Id, after.Tabs[2].MessageId);
        Assert.True(after.Tabs[2].LocalX > 1020);
        Assert.Single(after.Speech.Pending);
    }

    /// <summary>0x004C4BE0 per type, through 0x004C3DC0's tile centre: a tile, a live creature, a
    /// room's centre, or nothing (the goto button hides).</summary>
    [InstallFact]
    public void TheGotoLocationIsTheMessagesTileCreatureOrRoomCentre_RoomCentreAssumedTheBoxMiddle()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        PlayerId keeper = PlayerIds.FirstKeeper;
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [keeper.Value], fogOfWarEnabled: false);
        var view = new MessageTabsView(keeper, db);
        PlayerMessage Message(PlayerMessageKind kind, int data1, int data2)
        {
            return new PlayerMessage(1, keeper, kind, data1, data2, 0, 0, true, false);
        }

        Assert.Equal((5.5f, 6.5f), view.Location(world, Message(PlayerMessageKind.HeartAttacked, 5, 6)));
        Assert.Null(view.Location(world, Message(PlayerMessageKind.CombatStarted, 5, 6)));
        Assert.Null(view.Location(world, Message(PlayerMessageKind.LowManaWarning, 1, 0)));
        // 36 and 37 pack the tile in Data2 (0x004C4C31); 22 and 48 name an object in Data1 (0x004C4D59), 26 in Data2 (0x004C4DD9).
        Assert.Equal((6.5f, 5.5f), view.Location(world, Message(PlayerMessageKind.OnlyRoomDestroyed, 1, (5 << 16) | 6)));
        Assert.Equal((6.5f, 5.5f), view.Location(world, Message(PlayerMessageKind.RoomDestroyed, 1, (5 << 16) | 6)));
        ObjectState box = world.SpawnObject(db, 117, PlayerIds.Neutral, world.TileIndex(new TilePos(9, 4)));
        (float X, float Y)? there = (9.5f, 4.5f);
        Assert.Equal(there, view.Location(world, Message(PlayerMessageKind.SpellResearched, box.Id, 0)));
        Assert.Equal(there, view.Location(world, Message(PlayerMessageKind.SpecialClaimed, box.Id, 0)));
        Assert.Equal(there, view.Location(world, Message(PlayerMessageKind.ItemManufactured, 52, box.Id)));
        Assert.Null(view.Location(world, Message(PlayerMessageKind.SpecialClaimed, 9999, 0)));

        CreatureState imp = world.SpawnCreature(db, db.Creatures.Values.Single(c => c.Name == "Imp").CreatureId, keeper, new TilePos(3, 4));
        Assert.Equal((imp.PosX / (float)Fp32.One, imp.PosY / (float)Fp32.One),
            view.Location(world, Message(PlayerMessageKind.CreatureUnhappy, 4, imp.Id)));
        Assert.Null(view.Location(world, Message(PlayerMessageKind.CreatureUnhappy, 4, 9999)));

        (ushort X, ushort Y) heart = ManaRemovalLifecycle.HeartTile(world, db, keeper);
        RoomInstance room = RoomIndex.RoomAt(world, db, heart.Y * world.Width + heart.X)!;
        int firstSlab = SlabChain.FirstSlab(world, room);
        Assert.Equal((room.CentreFieldX + .5f, room.CentreFieldY + .5f),
            view.Location(world, Message(PlayerMessageKind.RoomAttacked, (int)room.Definition.RoomId, firstSlab)));
        Assert.Null(view.Location(world, Message(PlayerMessageKind.RoomAttacked, 0xFF, firstSlab)));
        // 87 is the fallen player's Heart; 66 leaves Data2 zero, so it has no place.
        Assert.Equal((heart.X + .5f, heart.Y + .5f), view.Location(world, Message(PlayerMessageKind.RivalHeartFell, 1, keeper.Value)));
        Assert.Null(view.Location(world, Message(PlayerMessageKind.PrisonersReleased, firstSlab, 0)));
    }

    /// <summary>The goto location a host asks for every frame is worked out once a tick per message: a creature that
    /// moved within the tick keeps its old answer, another message or the next tick asks again.</summary>
    [InstallFact]
    public void TheGotoLocationIsWorkedOutOnceATickPerMessage()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, "Level1");
        GameSimulation simulation = level.CreateSimulation(1, fogOfWarEnabled: true);
        WorldState world = simulation.World;
        GameDatabase db = level.Database;
        PlayerId keeper = PlayerIds.FirstKeeper;
        var view = new MessageTabsView(keeper, db);
        CreatureState imp = world.SpawnCreature(db, db.Creatures.Values.Single(c => c.Name == "Imp").CreatureId, keeper, new TilePos(3, 4));
        var unhappy = new PlayerMessage(1, keeper, PlayerMessageKind.CreatureUnhappy, 4, imp.Id, 0, 0, true, false);
        var tile = new PlayerMessage(2, keeper, PlayerMessageKind.HeartAttacked, 5, 6, 0, 0, true, false);

        (float X, float Y)? before = view.LocationOncePerTick(world, unhappy);
        Assert.Equal(view.Location(world, unhappy), before);
        imp.PosX += Fp32.One;
        Assert.Equal(before, view.LocationOncePerTick(world, unhappy));
        Assert.NotEqual(before, view.Location(world, unhappy));
        Assert.Equal((5.5f, 6.5f), view.LocationOncePerTick(world, tile));
        Assert.Equal(view.Location(world, unhappy), view.LocationOncePerTick(world, unhappy));

        imp.PosX += Fp32.One;
        (float X, float Y)? stale = view.LocationOncePerTick(world, unhappy);
        simulation.Tick();
        Assert.NotEqual(stale, view.Location(world, unhappy));
        Assert.Equal(view.Location(world, unhappy), view.LocationOncePerTick(world, unhappy));
    }
}
