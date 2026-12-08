// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

public partial class CampaignPlayerTests
{
    private static readonly TilePos FarPost = new TilePos(36, 4);
    private static readonly ObjectTypeId GoblinBed = new ObjectTypeId(22);
    private static readonly PlayerRoomOffer[] GuardBaseOffers =
    [
        new PlayerRoomOffer(RoomTypeId.Lair, new GoldAmount(100), true),
        new PlayerRoomOffer(RoomTypeId.Hatchery, new GoldAmount(100), true),
    ];

    [Fact]
    public void ARemoteLivingGuardMovesItsBedBeforeItIsPosted()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        string[] map = GuardBaseMap();
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = ArmyAt(1, Goblin);
        PlayerDecision build = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        PlayerAction.BuildRoom hatchery = Assert.Single(build.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(RoomTypeId.Hatchery, hatchery.Room);
        Assert.Empty(build.Actions.OfType<PlayerAction.PickUp>());
        GuardBasePaint(map, hatchery, 'A');

        (guard, panel) = ArmyAt(2, Goblin);
        build = player.Decide(Observe(2, map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 105));
        PlayerAction.BuildRoom lair = Assert.Single(build.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(RoomTypeId.Lair, lair.Room);
        GuardBasePaint(map, lair, 'L');
        var oldBed = new TilePos(3, 3);

        (guard, panel) = ArmyAt(3, Goblin);
        Assert.Equal(new PlayerAction.PickUp(guard[0].Handle),
            Assert.Single(player.Decide(Observe(3, map: map, rooms: GuardBaseOffers,
                things: [.. guard, GuardBed(3, oldBed, GoblinBed), GuardBed(3, lair.To, GoblinBed)],
                creatures: panel, tick: 109)).Actions.OfType<PlayerAction.PickUp>()));

        PlayerAction.DropAt stage = Assert.Single(player.Decide(Observe(4, map: map, rooms: GuardBaseOffers, hand: 1,
            things: [GuardBed(4, oldBed, GoblinBed), GuardBed(4, lair.To, GoblinBed)], tick: 113)).Actions.OfType<PlayerAction.DropAt>());
        Assert.InRange(stage.Tile.X, lair.From.X, lair.To.X);
        Assert.InRange(stage.Tile.Y, lair.From.Y, lair.To.Y);

        PlayerDecision localOnly = ObserveStaged(5, GuardBed(5, stage.Tile, new ObjectTypeId(23)),
            GuardBed(5, oldBed, GoblinBed), GuardBed(5, lair.To, GoblinBed));
        Assert.Empty(localOnly.Actions.OfType<PlayerAction.PickUp>());
        PlayerDecision moved = ObserveStaged(6, GuardBed(6, stage.Tile, GoblinBed), GuardBed(6, lair.To, GoblinBed));
        Assert.Equal(new PlayerAction.PickUp(Handle(10, 6)), Assert.Single(moved.Actions.OfType<PlayerAction.PickUp>()));
        Assert.Equal(new PlayerAction.DropAt(FarPost), Assert.Single(player.Decide(Observe(7, map: map, rooms: GuardBaseOffers, hand: 1,
            tick: 125)).Actions.OfType<PlayerAction.DropAt>()));

        PlayerDecision returnedToBed = ObserveStaged(8, GuardBed(8, stage.Tile, GoblinBed), GuardBed(8, lair.To, GoblinBed));
        Assert.Equal(new PlayerAction.PickUp(Handle(10, 8)), Assert.Single(returnedToBed.Actions.OfType<PlayerAction.PickUp>()));
        Assert.Equal(new PlayerAction.DropAt(FarPost), Assert.Single(player.Decide(Observe(9, map: map, rooms: GuardBaseOffers, hand: 1,
            tick: 133)).Actions.OfType<PlayerAction.DropAt>()));

        PlayerDecision ObserveStaged(long revision, params PlayerVisibleThing[] beds)
        {
            var fighter = new PlayerVisibleThing(Handle(10, revision), PlayerThingKind.Creature, stage.Tile, Me, PlayerThingActions.PickUp, Goblin);
            var flower = new PlayerCreatureSummary(Goblin, stage.Tile, false, fighter.Handle, Level: 3, Petals: 6);
            return player.Decide(Observe(revision, map: map, rooms: GuardBaseOffers, things: [fighter, .. beds], creatures: [flower],
                tick: 113 + (revision - 4) * 4));
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void OnlyGuardsThatBothSleepAndEatNeedARemoteBase(bool hasBed, bool getsHungry)
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed, getsHungry);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        string[] map = GuardBaseMap();
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>());
        Assert.Empty(lift.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(new PlayerAction.DropAt(FarPost), Assert.Single(player.Decide(Observe(2, map: map,
            rooms: GuardBaseOffers, hand: 1, tick: 105)).Actions.OfType<PlayerAction.DropAt>()));
    }

    [Fact]
    public void TheGuardBaseLeavesThePaydayReserveAndWaitsForFundingForBothRooms()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        PlayerDecision decision = player.Decide(Observe(map: GuardBaseMap(), rooms: GuardBaseOffers,
            things: guard, creatures: panel, gold: 2_500, wageBill: 1_000, tick: 101));
        Assert.Empty(decision.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Empty(decision.Actions.OfType<PlayerAction.PickUp>());
    }

    [Fact]
    public void AGuardNearBothExistingNeedRoomsGoesStraightToThePost()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        string[] map = GuardBaseMap();
        map[2] = map[2][..29] + "L.A" + map[2][32..];
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>());
        Assert.Empty(lift.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(new PlayerAction.DropAt(FarPost), Assert.Single(player.Decide(Observe(2, map: map,
            rooms: GuardBaseOffers, hand: 1, tick: 105)).Actions.OfType<PlayerAction.DropAt>()));
    }

    [Fact]
    public void ALivingGuardCanBePostedProvisionallyWhenTheRoadHasNoRoomSites()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        string[] map = GuardBaseMap();
        for (int y = 0; y < map.Length; y++)
        {
            if (y != FarPost.Y)
            {
                map[y] = map[y][..10] + new string('R', map[y].Length - 10);
            }
        }
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>());
        Assert.Empty(lift.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(new PlayerAction.DropAt(FarPost), Assert.Single(player.Decide(Observe(2, map: map,
            rooms: GuardBaseOffers, hand: 1, tick: 105)).Actions.OfType<PlayerAction.DropAt>()));

        (guard, panel) = ArmyAt(3, Goblin);
        PlayerDecision available = player.Decide(Observe(3, map: GuardBaseMap(), rooms: GuardBaseOffers,
            things: guard, creatures: panel, tick: 201));
        Assert.Equal(RoomTypeId.Hatchery, Assert.Single(available.Actions.OfType<PlayerAction.BuildRoom>()).Room);
    }

    [Fact]
    public void ARemoteBaseOpensItsOwnEarthWhileTheGuardGoesToThePost()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        string[] map = GuardEarthMap();

        PlayerDecision begin = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        Assert.Single(begin.Actions.OfType<PlayerAction.PickUp>());
        Assert.Empty(begin.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Contains(begin.Thoughts, note => note.Note.Contains("excavate a guard base", StringComparison.Ordinal));
        Assert.Contains(new PlayerAction.TagArea(new TilePos(32, 1), new TilePos(32, 1)), begin.Actions);
        map[1] = map[1][..32] + "x" + map[1][33..];

        PlayerDecision post = player.Decide(Observe(2, map: map, rooms: GuardBaseOffers, hand: 1, tick: 105));
        Assert.Equal(new PlayerAction.DropAt(FarPost), Assert.Single(post.Actions.OfType<PlayerAction.DropAt>()));
        Assert.Contains(post.Thoughts, note => note.Note.Contains("guard base excavation", StringComparison.Ordinal));

        map[1] = map[1][..32] + "nnn" + map[1][35..];
        Assert.Empty(player.Decide(Observe(3, map: map, rooms: GuardBaseOffers, tick: 109)).Actions.OfType<PlayerAction.BuildRoom>());
        map[1] = map[1][..32] + "..." + map[1][35..];
        PlayerAction.BuildRoom lair = Assert.Single(player.Decide(Observe(4, map: map, rooms: GuardBaseOffers, tick: 113))
            .Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(RoomTypeId.Lair, lair.Room);
        map[lair.From.Y] = map[lair.From.Y][..lair.From.X] + "LLL" + map[lair.From.Y][(lair.To.X + 1)..];
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Treasury], Dig = DigMode.Off });
        PlayerDecision abandoned = player.Decide(Observe(5, map: map,
            rooms: [.. GuardBaseOffers, new PlayerRoomOffer(RoomTypeId.Treasury, new GoldAmount(100), true)], tick: 117));
        Assert.Contains(abandoned.Thoughts, note => note.Note.Contains("abandon guard base excavation", StringComparison.Ordinal));
        Assert.Empty(abandoned.Actions.OfType<PlayerAction.BuildRoom>());
    }

    [Theory]
    [InlineData('R')]
    [InlineData('w')]
    [InlineData('h')]
    [InlineData('$')]
    public void TheGuardBaseDoesNotExcavateThroughForbiddenGround(char obstacle)
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        string[] map = GuardEarthMap(obstacle);
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        Assert.Single(decision.Actions.OfType<PlayerAction.PickUp>());
        Assert.DoesNotContain(decision.Thoughts, note => note.Note.Contains("excavate a guard base", StringComparison.Ordinal));
    }

    [Fact]
    public void AGuardBaseThatCannotBeReadyGivesUpItsOwnMarks()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        string[] map = GuardEarthMap();
        player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        map[1] = map[1][..32] + "x" + map[1][33..];
        PlayerDecision timeout = player.Decide(Observe(2, map: map, rooms: GuardBaseOffers, tick: 501));
        Assert.Contains(timeout.Thoughts, note => note.Note.Contains("abandon guard base excavation", StringComparison.Ordinal));
        var mark = new TilePos(32, 1);
        Assert.Contains(new PlayerAction.TagArea(mark, mark, Untag: true),
            player.Decide(Observe(3, map: map, rooms: GuardBaseOffers, tick: 505)).Actions);
    }

    [Fact]
    public void GuardExcavationMarksTheAccessibleEarthBeforeTheBackRow()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        string[] map = GuardEarthMap();
        map[2] = map[2][..32] + "###" + map[2][35..];
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));
        var face = new TilePos(32, 2);
        Assert.Contains(new PlayerAction.TagArea(face, face), decision.Actions);
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), tag => tag.From.Y == 1);
    }

    [Fact]
    public void TheGuardBaseWaitsForItsRoomToFinishBeforeOrderingTheSecondRoom()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        string[] map = GuardBaseMap();
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = ArmyAt(1, Goblin);
        PlayerAction.BuildRoom hatchery = Assert.Single(player.Decide(Observe(map: map, rooms: GuardBaseOffers,
            things: guard, creatures: panel, tick: 101)).Actions.OfType<PlayerAction.BuildRoom>());

        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Treasury] });
        map[hatchery.From.Y] = map[hatchery.From.Y][..hatchery.From.X] + "AAA" + map[hatchery.From.Y][(hatchery.To.X + 1)..];
        (guard, panel) = ArmyAt(2, Goblin);
        PlayerDecision pending = player.Decide(Observe(2, map: map,
            rooms: [.. GuardBaseOffers, new PlayerRoomOffer(RoomTypeId.Treasury, new GoldAmount(100), true)],
            things: guard, creatures: panel, tick: 105));
        Assert.Empty(pending.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Empty(pending.Actions.OfType<PlayerAction.PickUp>());

        GuardBasePaint(map, hatchery, 'A');
        (guard, panel) = ArmyAt(3, Goblin);
        PlayerAction.BuildRoom lair = Assert.Single(player.Decide(Observe(3, map: map, rooms: GuardBaseOffers,
            things: guard, creatures: panel, tick: 109)).Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(RoomTypeId.Lair, lair.Room);
    }

    [Fact]
    public void AGuardBasePurchaseDoesNotSpendTheSameGoldOnAnotherRoom()
    {
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Treasury] });
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        PlayerDecision decision = player.Decide(Observe(map: GuardBaseMap(), gold: 3_000, wageBill: 1_000,
            rooms: [.. GuardBaseOffers, new PlayerRoomOffer(RoomTypeId.Treasury, new GoldAmount(100), true)],
            things: guard, creatures: panel, tick: 101));
        Assert.Equal(RoomTypeId.Hatchery, Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>()).Room);
    }

    private static CampaignPlayer GuardBaseKeeper(bool hasBed, bool getsHungry)
    {
        var player = new CampaignPlayer(new CampaignPlayerOptions(Run, Me, [Imp])
        {
            LairBeds = hasBed ? new Dictionary<CreatureTypeId, ObjectTypeId> { [Goblin] = GoblinBed } : new Dictionary<CreatureTypeId, ObjectTypeId>(),
            HungryTypes = getsHungry ? [Goblin] : [],
        });
        player.Apply(player.Strategy with
        {
            Rooms = [],
            AttackAt = new TilePos(5, 5),
            AttackThen = [new TilePos(42, 8)],
            AttackParty = 4,
            TakeAt = [FarPost],
            RoadHoldParty = 1,
            CreateImps = 0,
        });
        return player;
    }

    private static string[] GuardBaseMap()
    {
        string[] map = [.. Enumerable.Repeat(new string('.', 44), 10)];
        map[3] = map[3][..2] + "HL.A" + map[3][6..];
        return map;
    }

    private static string[] GuardEarthMap(char earth = '#')
    {
        string[] map = GuardBaseMap();
        for (int y = 0; y < map.Length; y++)
        {
            if (y != FarPost.Y)
            {
                map[y] = map[y][..10] + new string('R', map[y].Length - 10);
            }
        }
        for (int y = 1; y <= 3; y++)
        {
            map[y] = map[y][..32] + (y == 1 ? new string(earth, 3) : "...") + map[y][35..];
        }
        for (int y = 5; y <= 7; y++)
        {
            map[y] = map[y][..37] + "AAA" + map[y][40..];
        }
        map[3] = map[3][..35] + "." + map[3][36..];
        map[4] = map[4][..32] + "RRR" + map[4][35..];
        return map;
    }

    private static void GuardBasePaint(string[] map, PlayerAction.BuildRoom build, char symbol)
    {
        Assert.Equal(2, build.To.X - build.From.X);
        Assert.Equal(2, build.To.Y - build.From.Y);
        for (int y = build.From.Y; y <= build.To.Y; y++)
        {
            map[y] = map[y][..build.From.X] + new string(symbol, 3) + map[y][(build.To.X + 1)..];
        }
    }

    private static PlayerVisibleThing GuardBed(long revision, TilePos at, ObjectTypeId type)
    {
        return new PlayerVisibleThing(Handle(100 + at.X, revision), PlayerThingKind.Object, at, Me, PlayerThingActions.None, objectType: type);
    }

    private static string[] ClosedGuardEarthMap(char earth = '#')
    {
        string[] map = ClosedGuardBaseMap();
        map[1] = map[1][..32] + new string(earth, 3) + map[1][35..];
        for (int y = 5; y <= 7; y++) { map[y] = map[y][..31] + "AAA" + map[y][34..]; }
        return map;
    }

    private static string[] ClosedGuardBaseMap()
    {
        char[][] cells = [.. Enumerable.Range(0, 10).Select(_ => new string('R', 44).ToCharArray())];
        for (int y = 0; y < 10; y++)
        {
            for (int x = 0; x < 10; x++) { cells[y][x] = '.'; }
        }
        for (int x = 0; x <= 29; x++) { cells[4][x] = '.'; }
        for (int y = 4; y <= 9; y++) { cells[y][29] = '.'; }
        for (int x = 29; x <= 36; x++) { cells[9][x] = '.'; }
        for (int y = 2; y <= 9; y++) { cells[y][36] = '.'; }
        cells[3][2] = 'H'; cells[3][3] = 'L'; cells[3][5] = 'A';
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 32; x <= 34; x++) { cells[y][x] = '.'; }
        }
        cells[2][35] = '.';
        for (int y = 5; y <= 7; y++)
        {
            for (int x = 31; x <= 33; x++) { cells[y][x] = '.'; }
        }
        cells[6][34] = '.'; cells[6][35] = '.';
        return [.. cells.Select(row => new string(row))];
    }

    [Fact]
    public void GuardExcavationReusesAnExistingHatcheryEvenWhenItsRingIsOpen()
    {
        string[] map = ClosedGuardEarthMap();
        map[8] = map[8][..31] + "..." + map[8][34..];
        CampaignPlayer player = GuardBaseKeeper(hasBed: true, getsHungry: true);
        player.Apply(player.Strategy with { Layout = PlayerLayout.Closed });
        (PlayerVisibleThing[] guard, PlayerCreatureSummary[] panel) = Army(Goblin);
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: GuardBaseOffers, things: guard, creatures: panel, tick: 101));

        Assert.Contains(decision.Actions, action => action is PlayerAction.TagArea { Untag: false });
        Assert.Contains(decision.Thoughts, note => note.Note.Contains("excavate a guard base", StringComparison.Ordinal));
    }
}
