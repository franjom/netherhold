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
    private static readonly string[] RoomRock =
    [
        "RRRRRRRRRRRRRRRRR",
        "R###############R",
        "R###############R",
        "R###############R",
        "R###############R",
        "R###############R",
        "R######...######R",
        "R######.H.######R",
        "R######...######R",
        "R###############R",
        "R###############R",
        "R###############R",
        "R###############R",
        "R###############R",
        "RRRRRRRRRRRRRRRRR",
    ];

    private static CampaignPlayer RoomPlanner()
    {
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair], ExtraRooms = [], Sites = RoomSites.All });
        return player;
    }

    private static PlayerRoomSummary[] TreasuryBalances(int stored)
    {
        return [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Treasury, 9, Capacity: 27000, Used: stored)];
    }

    private static string[] ReadyWalledRooms()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        foreach (TilePos corner in new TilePos[] { new TilePos(7, 2), new TilePos(7, 10), new TilePos(2, 6), new TilePos(12, 6) })
        {
            for (int y = corner.Y; y < corner.Y + 3; y++)
            {
                for (int x = corner.X; x < corner.X + 3; x++) { cells[y][x] = '.'; }
            }
        }
        cells[5][8] = '.'; cells[9][8] = '.';
        cells[7][5] = '.'; cells[7][6] = '.';
        cells[7][10] = '.'; cells[7][11] = '.';
        return [.. cells.Select(row => new string(row))];
    }

    private static CampaignPlayer RecruitmentRoomPlanner()
    {
        var knowledge = new KeeperKnowledge(rooms:
        [
            new RoomFacts(room: RoomTypeId.Lair, costPerTile: 50,
                sizes: [new RoomSizeFacts(Side: 3, FloorSlots: 1, Attraction: 9, Gold: 0)], capsCreatures: false,
                rectangles:
                [
                    new RoomRectangleFacts(width: 3, height: 3, floorSlots: 1, capacity: 9, attraction: 9, gold: 0),
                    new RoomRectangleFacts(width: 3, height: 5, floorSlots: 3, capacity: 15, attraction: 15, gold: 0),
                    new RoomRectangleFacts(width: 5, height: 3, floorSlots: 3, capacity: 15, attraction: 15, gold: 0),
                ]),
        ], firstPortalCapacity: 15, additionalPortalCapacity: 5);
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = knowledge });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair], ExtraRooms = [], Sites = RoomSites.All });
        return player;
    }

    private static CampaignPlayer TreasuryGrowthPlanner()
    {
        var knowledge = new KeeperKnowledge(rooms:
        [
            new RoomFacts(room: RoomTypeId.Treasury, costPerTile: 50,
                sizes: [new RoomSizeFacts(Side: 3, FloorSlots: 0, Attraction: 0, Gold: 27000)], capsCreatures: false,
                rectangles: [new RoomRectangleFacts(width: 3, height: 3, floorSlots: 0, capacity: 0, attraction: 0, gold: 27000)]),
        ]);
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = knowledge, GoldPerTreasuryTile = 3000, HeartGold = 16000 });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Treasury], ExtraRooms = [], Sites = RoomSites.All });
        return player;
    }

    [Theory]
    [InlineData(22800, 16000, 1000, false)]
    [InlineData(26900, 19200, 1000, true)]
    [InlineData(26900, 19200, 26000, false)]
    public void RisingObservedIncomeStartsTreasuryGrowthBeforeTheBankReachesItsThreshold(int gold, int stored, int wageBill, bool expands)
    {
        string[] map = ReadyWalledRooms();
        for (int y = 10; y <= 12; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "TTT"); }
        CampaignPlayer player = TreasuryGrowthPlanner();
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Treasury)];
        PlayerDecision first = player.Decide(Observe(map: map, rooms: rooms, tick: 100, gold: 22800, wageBill: wageBill,
            owned: TreasuryBalances(16000)));
        Assert.Empty(first.Actions.OfType<PlayerAction.BuildRoom>());

        PlayerDecision rising = player.Decide(Observe(2, map: map, rooms: rooms, tick: 220, gold: gold, wageBill: wageBill,
            owned: TreasuryBalances(stored)));

        Assert.Equal(expands, rising.Actions.OfType<PlayerAction.BuildRoom>().Any(build => build.Room == RoomTypeId.Treasury));
    }

    [Fact]
    public void RisingObservedIncomeReservesStorageWhileAnotherRequiredRoomIsInProgress()
    {
        string[] map = ReadyWalledRooms();
        for (int y = 10; y <= 12; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "TTT"); }
        for (int y = 2; y <= 4; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "###"); }
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        var lairTag = new PlayerAction.TagArea(hint.Min, hint.Max);
        CampaignPlayer player = TreasuryGrowthPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Treasury, RoomTypeId.Lair] });
        PlayerDecision first = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)], tick: 100, gold: 22800,
            guidance: [hint], owned: TreasuryBalances(16000)));
        Assert.Contains(lairTag, first.Actions);
        for (int y = 2; y <= 4; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "xxx"); }

        PlayerDecision rising = player.Decide(Observe(2, map: map, rooms: [Offer(RoomTypeId.Treasury), Offer(RoomTypeId.Lair)],
            tick: 220, gold: 26900, receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)],
            owned: TreasuryBalances(19200)));

        Assert.Contains(rising.Thoughts, thought => thought.Routine == "room" && thought.Note.Contains("reserve future Treasury", StringComparison.Ordinal));
        Assert.DoesNotContain(new PlayerAction.TagArea(hint.Min, hint.Max, Untag: true), rising.Actions);
    }

    [Fact]
    public void FullTreasuryCanGrowWhileTheHeartStillHasSpace()
    {
        string[] map = ReadyWalledRooms();
        for (int y = 10; y <= 12; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "TTT"); }

        PlayerDecision full = TreasuryGrowthPlanner().Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Treasury)],
            tick: 100, gold: 27000, owned: TreasuryBalances(27000)));

        Assert.Contains(full.Actions.OfType<PlayerAction.BuildRoom>(), build => build.Room == RoomTypeId.Treasury);
    }

    [Theory]
    [InlineData(28_000)]
    [InlineData(26_000)]
    public void RisingTreasuryDepositsCanStartGrowthWhenTheCombinedWalletDoesNotGrow(int gold)
    {
        string[] map = ReadyWalledRooms();
        for (int y = 10; y <= 12; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "TTT"); }
        CampaignPlayer player = TreasuryGrowthPlanner();
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Treasury)];
        Assert.Empty(player.Decide(Observe(map: map, rooms: rooms, tick: 100, gold: 28_000, owned: TreasuryBalances(16_000)))
            .Actions.OfType<PlayerAction.BuildRoom>());

        PlayerDecision rising = player.Decide(Observe(2, map: map, rooms: rooms, tick: 220, gold: gold, owned: TreasuryBalances(20_000)));

        Assert.Contains(rising.Actions.OfType<PlayerAction.BuildRoom>(), build => build.Room == RoomTypeId.Treasury);
    }

    [Fact]
    public void ARoomWhollyInRockGetsItsOwnExcavationAndANarrowEntrance()
    {
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.BuildRoom);
        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark =>
            mark.To.X - mark.From.X >= 2 && mark.To.Y - mark.From.Y >= 2
            && Enumerable.Range(mark.From.Y, mark.To.Y - mark.From.Y + 1).All(y =>
                Enumerable.Range(mark.From.X, mark.To.X - mark.From.X + 1).All(x => RoomRock[y][x] == '#')));
    }

    [Fact]
    public void OpenFloorWithoutARockRingIsNotAReplacementForAWalledRoomSite()
    {
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: Open, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.BuildRoom);
        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.TagArea);
    }

    [Fact]
    public void AReservedRoomSiteDoesNotMoveWhenAnotherRimBecomesCheaper()
    {
        CampaignPlayer player = RoomPlanner();
        PlayerDecision first = player.Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair)]));
        Assert.Contains(first.Actions, action => action is PlayerAction.TagArea);

        string[] changed = [.. RoomRock];
        changed[11] = "R###...#########R";
        PlayerDecision second = player.Decide(Observe(2, map: changed, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.DoesNotContain(second.Actions, action => action is PlayerAction.BuildRoom);
        Assert.DoesNotContain(second.Actions.OfType<PlayerAction.TagArea>(), action => action.From.Y >= 10);
    }

    [Fact]
    public void ACompatibleHighlightedRectangleWinsOverACheaperGenericSite()
    {
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6));
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));

        Assert.Contains(new PlayerAction.TagArea(new TilePos(2, 2), new TilePos(4, 6)), decision.Actions);
    }

    [Fact]
    public void APartlyOpenFittingRectangleWinsOverNearerVirginRock()
    {
        string[] map = [.. RoomRock];
        map[2] = "R#...###########R";
        map[3] = "R#.#.###########R";
        map[4] = "R#...###########R";
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.Contains(new PlayerAction.TagArea(new TilePos(2, 2), new TilePos(4, 4)), decision.Actions);
    }

    [Fact]
    public void AnOutgrownWalledLairExcavatesAnExtensionBeforeItBuilds()
    {
        string[] map = [.. RoomRock];
        map[2] = "R##LLL##########R";
        map[3] = "R##LLL...#######R";
        map[4] = "R##LLL##.#######R";
        map[5] = "R#######.#######R";
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)],
            owned: [new PlayerRoomSummary(RoomTypeId.Lair, 9)], creatures: Goblins(10)));

        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.BuildRoom);
        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark =>
            mark.From.X <= 3 && mark.From.Y <= 2 && mark.To.X >= 5 && mark.To.Y >= 4
            && (mark.To.X - mark.From.X + 1) * (mark.To.Y - mark.From.Y + 1) > 9);
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(17, true)]
    public void AFullLairGrowsOnlyForCreaturesThePortalsCanStillBring(int portalCapacity, bool grows)
    {
        // R93: no creature was placed (the first look has none), so the beds wanted stop at what the Portals can bring.
        string[] map = [.. RoomRock];
        map[2] = "R##LLL##########R";
        map[3] = "R##LLL...#######R";
        map[4] = "R##LLL##.#######R";
        map[5] = "R#######.#######R";
        CampaignPlayer player = RoomPlanner();
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.Lair, 9, Capacity: 15), new PlayerRoomSummary(RoomTypeId.Portal, 9, Capacity: portalCapacity)];
        player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)], owned: owned));

        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: [Offer(RoomTypeId.Lair)], owned: owned, creatures: Goblins(14), tick: 4));

        // More beds come as an extension or a second Lair; either way a Lair site is marked.
        bool extends = decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag);
        Assert.True(grows == extends, string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Theory]
    [InlineData(6, 2, 120, true)]
    [InlineData(6, 2, 119, false)]
    [InlineData(6, 0, 120, false)]
    [InlineData(5, 2, 120, false)]
    public void ATrainingRoomGrowsOnlyAfterItIsSeenFullWithTraineesWaiting(int inRoom, int waiting, int ticks, bool grows)
    {
        // R91 (owner, 2026-12-08: creatures take turns): a 3x3 trains six at once (rooms.yaml); it grows once all six
        // places have been taken for 30 game seconds while trainees wait outside, to places for them all. The six in the
        // room are trained already, so the trainees and their spare (two waiting, four places) fit the room.
        var knowledge = new KeeperKnowledge(rooms:
        [
            new RoomFacts(room: RoomTypeId.TrainingRoom, costPerTile: 50, sizes: [], capsCreatures: false, rectangles:
            [
                new RoomRectangleFacts(width: 3, height: 3, floorSlots: 1, capacity: 6, attraction: 6, gold: 0),
                new RoomRectangleFacts(width: 4, height: 3, floorSlots: 2, capacity: 7, attraction: 7, gold: 0),
                new RoomRectangleFacts(width: 3, height: 4, floorSlots: 2, capacity: 7, attraction: 7, gold: 0),
                new RoomRectangleFacts(width: 4, height: 4, floorSlots: 4, capacity: 9, attraction: 9, gold: 0),
            ]),
        ]);
        string[] map = [.. RoomRock];
        map[2] = "R##GGG##########R";
        map[3] = "R##GGG...#######R";
        map[4] = "R##GGG##.#######R";
        map[5] = "R#######.#######R";
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = knowledge });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.TrainingRoom], ExtraRooms = [], Sites = RoomSites.All });

        PlayerCreatureSummary[] goblins =
        [
            .. Enumerable.Range(0, inRoom).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(3 + i % 3, 2 + i / 3), false, Handle(60 + i), Level: 4, Petals: 6)),
            .. Enumerable.Range(0, waiting).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(7 + i, 3), false, Handle(70 + i), Level: 1, Petals: 6)),
        ];
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9)];
        player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.TrainingRoom)], owned: owned, creatures: goblins, tick: 4));

        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: [Offer(RoomTypeId.TrainingRoom)], owned: owned, creatures: goblins, tick: 4 + ticks));

        PlayerAction.TagArea[] marks = [.. decision.Actions.OfType<PlayerAction.TagArea>().Where(mark => !mark.Untag)];
        Assert.True(grows == marks.Length > 0, string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
        if (grows)
        {
            // Eight want a place: the grown room is at least 4x4 (9), not 3x4 (7).
            int width = Math.Max(5, marks.Max(mark => Math.Max(mark.From.X, mark.To.X))) - Math.Min(3, marks.Min(mark => Math.Min(mark.From.X, mark.To.X))) + 1;
            int height = Math.Max(4, marks.Max(mark => Math.Max(mark.From.Y, mark.To.Y))) - Math.Min(2, marks.Min(mark => Math.Min(mark.From.Y, mark.To.Y))) + 1;
            Assert.True(width * height >= 16, $"{width}x{height}");
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ASleepingOrWorkingTraineeDoesNotWaitForATrainingPlace(bool waitersInRooms, bool grows)
    {
        // R91: only trainees idle on plain floor wait; one in the Lair is asleep, one in another room is at work.
        string[] map = [.. RoomRock];
        map[2] = "R##GGG##########R";
        map[3] = "R##GGG...#######R";
        map[4] = "R##GGG##LL######R";
        map[5] = "R#######.#######R";
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = TrainingKnowledge() });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.TrainingRoom], ExtraRooms = [], Sites = RoomSites.All });
        PlayerCreatureSummary[] goblins =
        [
            .. Enumerable.Range(0, 6).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(3 + i % 3, 2 + i / 3), false, Handle(60 + i), Level: 4, Petals: 6)),
            .. Enumerable.Range(0, 2).Select(i => new PlayerCreatureSummary(Goblin, waitersInRooms ? new TilePos(8 + i, 4) : new TilePos(6 + i, 3), false,
                Handle(70 + i), Level: 1, Petals: 6)),
        ];
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9), new PlayerRoomSummary(RoomTypeId.Lair, 2)];
        player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.TrainingRoom)], owned: owned, creatures: goblins, tick: 4));

        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: [Offer(RoomTypeId.TrainingRoom)], owned: owned, creatures: goblins, tick: 200));

        Assert.True(grows == decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag),
            string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void ATrainingRoomGrowsForItsTraineesAndTwoSpare(int goblins, bool grows)
    {
        // R91 (owner, 2026-12-08: "bot has 6 goblins and it still builds a 3x3 training room... makes no sense"): like the
        // Lair's beds, the places are the trainees and two spare; a 3x3 trains six.
        string[] map = [.. RoomRock];
        map[2] = "R##GGG##########R";
        map[3] = "R##GGG...#######R";
        map[4] = "R##GGG##.#######R";
        map[5] = "R#######.#######R";
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = TrainingKnowledge() });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.TrainingRoom], ExtraRooms = [], Sites = RoomSites.All });
        PlayerCreatureSummary[] trainees = [.. Enumerable.Range(0, goblins).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(8, 5), false,
            Handle(60 + i), Level: 1, Petals: 6))];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.TrainingRoom)],
            owned: [new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9), new PlayerRoomSummary(RoomTypeId.Portal, 9, Capacity: 10)], creatures: trainees));

        Assert.True(grows == decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag),
            string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Theory]
    [InlineData('.', true)]
    [InlineData('d', true)]
    [InlineData('#', false)]
    public void ThePlannedRoomIsTaggedWhileTheLastWaitsToBeLaid(char lair, bool tagsAhead)
    {
        // R94 (owner, 2026-12-08): once the room being made is dug out (its floor waits to be claimed, 'd') or bought
        // (claimed floor, '.', so it is bought at once and waits to be laid), the next planned room is tagged too, so the
        // Imps dig it meanwhile; a Lair still in rock ('#') keeps the Imps on it.
        string[] map = [.. RoomRock];
        // The square the bot picks for its Lair, (3,6) to (5,8), with its way in at (6,6) already own floor.
        map[6] = $"R##{lair}{lair}{lair}....######R";
        map[7] = $"R##{lair}{lair}{lair}#.H.######R";
        map[8] = $"R##{lair}{lair}{lair}#...######R";
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair, RoomTypeId.Hatchery], ExtraRooms = [], Sites = RoomSites.All, RoomHintWaitTicks = 0 });
        PlayerRoomOffer[] offers = [Offer(RoomTypeId.Lair), Offer(RoomTypeId.Hatchery)];

        PlayerDecision first = player.Decide(Observe(map: map, rooms: offers, gold: 20000));
        PlayerDecision second = player.Decide(Observe(2, map: map, rooms: offers, gold: 20000, tick: 8));

        string thoughts = string.Join(" | ", first.Thoughts.Concat(second.Thoughts).Select(thought => thought.Routine + ": " + thought.Note));
        Assert.True(tagsAhead == first.Thoughts.Concat(second.Thoughts)
            .Any(thought => thought.Routine == "dig purpose" && thought.Note.StartsWith("Hatchery room site", StringComparison.Ordinal)), thoughts);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(5, true)]
    public void ATraineeIsNotLiftedIntoAFullTrainingRoom(int inRoom, bool lifted)
    {
        string[] map = [.. RoomRock];
        map[2] = "R##GGG##########R";
        map[3] = "R##GGG...#######R";
        map[4] = "R##GGG##.#######R";
        map[5] = "R#######.#######R";
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = TrainingKnowledge() });
        player.Apply(player.Strategy with { ReadyLevel = 4, Rooms = [RoomTypeId.TrainingRoom], ExtraRooms = [], Sites = RoomSites.All });
        var outside = new PlayerVisibleThing(Handle(70), PlayerThingKind.Creature, new TilePos(7, 3), Me, PlayerThingActions.PickUp, Goblin);
        PlayerCreatureSummary[] goblins =
        [
            .. Enumerable.Range(0, inRoom).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(3 + i % 3, 2 + i / 3), false, Handle(60 + i), Level: 1, Petals: 6)),
            new PlayerCreatureSummary(Goblin, outside.Tile, false, outside.Handle, Level: 1, Petals: 6),
        ];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.TrainingRoom)], things: [outside],
            owned: [new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9)], creatures: goblins, tick: 4));

        Assert.True(lifted == decision.Actions.Contains(new PlayerAction.PickUp(outside.Handle)),
            string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    private static KeeperKnowledge TrainingKnowledge()
    {
        return new KeeperKnowledge(rooms:
        [
            new RoomFacts(room: RoomTypeId.TrainingRoom, costPerTile: 50, sizes: [], capsCreatures: false, rectangles:
            [
                new RoomRectangleFacts(width: 3, height: 3, floorSlots: 1, capacity: 6, attraction: 6, gold: 0),
                new RoomRectangleFacts(width: 4, height: 3, floorSlots: 2, capacity: 7, attraction: 7, gold: 0),
                new RoomRectangleFacts(width: 3, height: 4, floorSlots: 2, capacity: 7, attraction: 7, gold: 0),
                new RoomRectangleFacts(width: 4, height: 4, floorSlots: 4, capacity: 9, attraction: 9, gold: 0),
            ]),
        ]);
    }

    [Fact]
    public void AFoggedHintIsDraggedBeforeAnotherRoomSite()
    {
        string[] map = [.. RoomRock];
        for (int y = 2; y <= 6; y++) { map[y] = "R#???###########R"; }
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6));
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));

        Assert.Contains(new PlayerAction.TagArea(hint.Min, hint.Max), decision.Actions);
    }

    [Fact]
    public void ARoomSquareOverGoldDigsTheGoldWithIt()
    {
        string[] map = [.. RoomRock];
        for (int y = 2; y <= 4; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "???"); }
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        var entrance = new TilePos(8, 5);
        var ore = new TilePos(8, 4);
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { PlanGoldRoutes = false, TakeRooms = [], Scouts = 0 });
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Lair)];
        map[ore.Y] = map[ore.Y].Remove(ore.X, 1).Insert(ore.X, "$");
        PlayerDecision initial = player.Decide(Observe(map: map, rooms: rooms, guidance: [hint]));

        // R87: digging the room mines the vein inside it; the way in follows in the next decision.
        Assert.Contains(initial.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, ore));
        PlayerDecision next = player.Decide(Observe(2, map: map, rooms: rooms, guidance: [hint],
            receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));
        Assert.Contains(next.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, entrance));
    }

    [Fact]
    public void ASharedWallApertureCanConnectThroughTheExistingRoomFloor()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 3; y <= 5; y++)
        {
            for (int x = 3; x <= 5; x++) { cells[y][x] = '.'; }
            for (int x = 7; x <= 9; x++) { cells[y][x] = 'L'; }
        }
        cells[4][6] = '.';
        string[] map = [.. cells.Select(row => new string(row))];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Hatchery], ExtraRooms = [] });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Hatchery)],
            owned: [new PlayerRoomSummary(RoomTypeId.Lair, 9)],
            guidance: [new PlayerGuidanceRectangle(new TilePos(3, 3), new TilePos(5, 5))]));

        PlayerAction.BuildRoom build = Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal((new TilePos(3, 3), new TilePos(5, 5)), (build.From, build.To));
    }

    [Fact]
    public void ARefusedPurchaseReleasesItsReservationForAnotherRoomKind()
    {
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair, RoomTypeId.Hatchery] });
        PlayerAction.BuildRoom first = Assert.Single(player.Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)])).Actions.OfType<PlayerAction.BuildRoom>());
        var refusal = new PlayerReceipt(new PlayerActionId(2), PlayerReceiptStatus.Refused, PlayerRefusalReason.NotOffered);
        PlayerAction.BuildRoom next = Assert.Single(player.Decide(Observe(2, map: ReadyWalledRooms(),
            rooms: [Offer(RoomTypeId.Hatchery)], receipts: [refusal])).Actions.OfType<PlayerAction.BuildRoom>());

        Assert.Equal(first.From, next.From);
    }

    [Fact]
    public void PersistentGuidanceDoesNotReofferARefusedRoomCorner()
    {
        string[] map = ReadyWalledRooms();
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Lair)];
        CampaignPlayer player = RoomPlanner();
        PlayerAction.BuildRoom first = Assert.Single(player.Decide(Observe(map: map, rooms: rooms, guidance: [hint])).Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(hint.Min, first.From);
        var refused = new PlayerReceipt(new PlayerActionId(2), PlayerReceiptStatus.Refused, PlayerRefusalReason.NotOffered);

        PlayerDecision next = player.Decide(Observe(2, map: map, rooms: rooms, guidance: [hint], receipts: [refused]));

        Assert.NotEqual(first.From, Assert.Single(next.Actions.OfType<PlayerAction.BuildRoom>()).From);
    }

    [Fact]
    public void ALostRoomReleasesItsReservationOnceTheObservationShowsOwnFloor()
    {
        CampaignPlayer player = RoomPlanner();
        PlayerAction.BuildRoom first = Assert.Single(player.Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)])).Actions.OfType<PlayerAction.BuildRoom>());
        string[] built = PaintKnowledgeRoom(ReadyWalledRooms(), first, 'L');
        player.Decide(Observe(2, map: built, rooms: [], owned: [new PlayerRoomSummary(RoomTypeId.Lair, 9)]));
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Hatchery] });
        PlayerAction.BuildRoom next = Assert.Single(player.Decide(Observe(3, map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Hatchery)])).Actions.OfType<PlayerAction.BuildRoom>());

        Assert.Equal(first.From, next.From);
    }

    [Fact]
    public void AnObservedPurchaseKeepsItsWallProtectedFromMining()
    {
        string[] map = ReadyWalledRooms();
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        CampaignPlayer builder = WithClosedLayout(GoldPlanner());
        builder.Apply(builder.Strategy with { Rooms = [RoomTypeId.Treasury], ExtraRooms = [], Sites = RoomSites.All });
        PlayerAction.BuildRoom purchase = Assert.Single(builder.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Treasury)],
            guidance: [hint])).Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(hint.Min, purchase.From);
        string[] built = PaintKnowledgeRoom(map, purchase, 'T');
        built[1] = built[1].Remove(8, 1).Insert(8, "$");
        var ore = new TilePos(8, 1);
        var mark = new PlayerAction.TagArea(ore, ore);
        PlayerObservation observed = Observe(2, map: built, rooms: [], tick: 1000, creatures: GoldWorkers(),
            owned: [new PlayerRoomSummary(RoomTypeId.Treasury, 9)]);

        Assert.DoesNotContain(mark, builder.Decide(observed).Actions);
        Assert.Contains(mark, WithClosedLayout(GoldPlanner()).Decide(observed).Actions);
    }

    [Fact]
    public void CancellingAnUnbuiltExtensionKeepsTheOriginalPurchasedWallProtected()
    {
        string[] map = ReadyWalledRooms();
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        CampaignPlayer builder = ClosedPlayer(options => options with { GoldPerTreasuryTile = 3000, HeartGold = 16000 });
        builder.Apply(builder.Strategy with { Rooms = [RoomTypeId.Treasury], ExtraRooms = [], TakeRooms = [], Sites = RoomSites.All, Dig = DigMode.GoldFirst });
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Treasury)];
        PlayerAction.BuildRoom purchase = Assert.Single(builder.Decide(Observe(map: map, rooms: rooms, guidance: [hint])).Actions.OfType<PlayerAction.BuildRoom>());
        string[] built = PaintKnowledgeRoom(map, purchase, 'T');
        builder.Decide(Observe(2, map: built, rooms: rooms, owned: TreasuryBalances(5000), tick: 1000));
        PlayerDecision growth = builder.Decide(Observe(3, map: built, rooms: rooms, owned: TreasuryBalances(20000), gold: 36000, tick: 1004));
        Assert.Contains(growth.Actions.OfType<PlayerAction.TagArea>(), tag => tag.From.X <= purchase.From.X && tag.From.Y <= purchase.From.Y
            && tag.To.X >= purchase.To.X && tag.To.Y >= purchase.To.Y && (tag.From != purchase.From || tag.To != purchase.To));

        builder.Apply(builder.Strategy with { Rooms = [] });
        var ore = new TilePos(8, 1);
        built[ore.Y] = built[ore.Y].Remove(ore.X, 1).Insert(ore.X, "$");
        PlayerObservation observed = Observe(4, map: built, rooms: [], tick: 1040, creatures: GoldWorkers(), owned: TreasuryBalances(5000));
        var mark = new PlayerAction.TagArea(ore, ore);

        Assert.DoesNotContain(mark, builder.Decide(observed).Actions);
        Assert.Contains(mark, WithClosedLayout(GoldPlanner()).Decide(observed).Actions);
    }

    [Fact]
    public void AnAdmittedConnectorMarkIsCancelledWhenANewerRoomReservesItsWall()
    {
        var oldMark = new TilePos(9, 5);
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [], Dig = DigMode.Toward, DigTarget = oldMark });
        Assert.Contains(new PlayerAction.TagArea(oldMark, oldMark), player.Decide(Observe(map: RoomRock, rooms: [], tick: 0)).Actions);
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair] });
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        PlayerDecision reserve = player.Decide(Observe(2, map: RoomRock, rooms: [Offer(RoomTypeId.Lair)], tick: 4,
            guidance: [hint], receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));
        Assert.Contains(new PlayerAction.TagArea(hint.Min, hint.Max), reserve.Actions);
        string[] admitted = [.. RoomRock];
        admitted[5] = "R########x######R";
        PlayerDecision cancel = player.Decide(Observe(3, map: admitted, rooms: [Offer(RoomTypeId.Lair)], tick: 8, guidance: [hint]));

        Assert.Contains(new PlayerAction.TagArea(oldMark, oldMark, Untag: true), cancel.Actions);
    }

    [Fact]
    public void RevealingAHintContinuesItsExactInteriorAfterItsCentreIsOwned()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 6; y++)
        {
            for (int x = 2; x <= 4; x++) { cells[y][x] = '?'; }
        }
        cells[4][3] = '.';
        cells[3][3] = '#'; cells[5][3] = '#'; cells[4][2] = '#'; cells[4][4] = '#';
        cells[4][5] = '.'; cells[4][6] = '.'; cells[5][6] = '.'; cells[6][6] = '.';
        string[] map = [.. cells.Select(row => new string(row))];
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6));
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { PlanGoldRoutes = false });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));

        Assert.Contains(new PlayerAction.TagArea(hint.Min, hint.Max), decision.Actions);
    }

    [Fact]
    public void APartlyFoggedHintWithTwoKnownRingGapsIsRejectedBeforeExcavation()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 6; y++)
        {
            for (int x = 2; x <= 4; x++) { cells[y][x] = '?'; }
        }
        cells[3][5] = '.'; cells[5][1] = '.';
        string[] map = [.. cells.Select(row => new string(row))];
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6));
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));

        Assert.DoesNotContain(decision.Thoughts, thought => thought.Routine == "dig purpose"
            && thought.Note.Contains("room site at (2,2)", StringComparison.Ordinal));
        Assert.Contains(decision.Actions, action => action is PlayerAction.TagArea);
    }

    [Fact]
    public void DefinitionKnownRecruitmentCapacitySizesTheFirstLair()
    {
        PlayerDecision decision = RecruitmentRoomPlanner().Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark =>
            (mark.To.X - mark.From.X + 1) * (mark.To.Y - mark.From.Y + 1) == 15);
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(0, true)]
    [InlineData(0, false)]
    public void ObservedPortalCapacityOverridesTheDefinitionExpectation(int observedCapacity, bool takePortals)
    {
        CampaignPlayer player = RecruitmentRoomPlanner();
        player.Apply(player.Strategy with { TakeRooms = takePortals ? [RoomTypeId.Portal] : [] });
        PlayerDecision decision = player.Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)],
            owned: [new PlayerRoomSummary(RoomTypeId.Portal, 9, Capacity: observedCapacity)]));

        PlayerAction.BuildRoom build = Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(9, (build.To.X - build.From.X + 1) * (build.To.Y - build.From.Y + 1));
    }

    [Fact]
    public void OwnedPortalCapacityStillSizesTheLairWhenFurtherPortalCaptureIsDisabled()
    {
        CampaignPlayer player = RecruitmentRoomPlanner();
        player.Apply(player.Strategy with { TakeRooms = [] });
        PlayerDecision decision = player.Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair)],
            owned: [new PlayerRoomSummary(RoomTypeId.Portal, 9, Capacity: 15)]));

        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark =>
            (mark.To.X - mark.From.X + 1) * (mark.To.Y - mark.From.Y + 1) == 15);
    }

    [Fact]
    public void DefinitionExpectationDoesNotActWhenPortalCaptureIsDisabled()
    {
        CampaignPlayer player = RecruitmentRoomPlanner();
        player.Apply(player.Strategy with { TakeRooms = [] });
        PlayerAction.BuildRoom build = Assert.Single(player.Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)])).Actions.OfType<PlayerAction.BuildRoom>());

        Assert.Equal(9, (build.To.X - build.From.X + 1) * (build.To.Y - build.From.Y + 1));
    }

    [Fact]
    public void AGenericProspectiveRoomReservesItsRingBeforeAnyHighlightAppears()
    {
        string[] map = [.. RoomRock.Select(row => row.Replace('#', '?'))];
        char[] row = map[7].ToCharArray(); row[6] = '.'; row[5] = '#'; map[7] = new string(row);
        row = map[5].ToCharArray(); row[6] = '#'; row[7] = '#'; map[5] = new string(row);
        CampaignPlayer player = RecruitmentRoomPlanner();
        player.Apply(player.Strategy with { Dig = DigMode.Toward, DigTarget = new TilePos(6, 5) });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, new TilePos(5, 7)));
        Assert.Contains(decision.Thoughts, thought => thought.Routine == "room"
            && thought.Note.Contains("reserve Lair 3x5 at (3,5)", StringComparison.Ordinal));
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, new TilePos(6, 5)));
    }

    [Fact]
    public void ProspectiveReservationPrecedesUncommittedGoldSurveySelection()
    {
        string[] map = [.. RoomRock.Select(row => row.Replace('#', '?'))];
        char[] row = map[7].ToCharArray(); row[6] = '.'; row[5] = '#'; map[7] = new string(row);
        row = map[5].ToCharArray(); row[6] = '#'; row[7] = '#'; map[5] = new string(row);
        PlayerDecision decision = RecruitmentRoomPlanner().Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.Contains(decision.Thoughts, thought => thought.Routine == "room"
            && thought.Note.Contains("reserve Lair 3x5 at (3,5)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 0, 0)]
    [InlineData(true, 2, 1)]
    public void KeptRingFogDoesNotOutrankEqualInteriorWork(bool rotate, int offsetX, int offsetY)
    {
        char[][] source = [.. Enumerable.Range(0, 25).Select(_ => new string('?', 25).ToCharArray())];
        for (int i = 0; i < 25; i++) { source[0][i] = 'R'; source[24][i] = 'R'; source[i][0] = 'R'; source[i][24] = 'R'; }
        for (int y = 10; y <= 14; y++)
        {
            for (int x = 10; x <= 14; x++) { source[y][x] = '.'; }
        }
        source[12][12] = 'H'; source[12][9] = '.'; source[12][8] = '#';
        for (int x = 9; x <= 15; x++) { source[15][x] = '#'; }
        source[15][12] = '.'; source[16][12] = '#';
        char[][] transformed = [.. Enumerable.Range(0, 25 + offsetY).Select(_ => new string('?', 25 + offsetX).ToCharArray())];
        for (int y = 0; y < 25; y++)
        {
            for (int x = 0; x < 25; x++)
            {
                TilePos at = Transform(new TilePos(x, y));
                transformed[at.Y][at.X] = source[y][x];
            }
        }
        CampaignPlayer player = RecruitmentRoomPlanner();
        player.Apply(player.Strategy with { PlanGoldRoutes = false });
        PlayerDecision decision = player.Decide(Observe(map: [.. transformed.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Lair)]));

        TilePos expected = Transform(new TilePos(8, 12));
        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, expected));

        TilePos Transform(TilePos at)
        {
            return rotate ? new TilePos(24 - at.Y + offsetX, at.X + offsetY) : new TilePos(at.X + offsetX, at.Y + offsetY);
        }
    }

    [Fact]
    public void RouteQuotaRecoveryKeepsTheFarRowsOfARectangularRoomSite()
    {
        CampaignPlayer player = RoomPlanner();
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6));
        player.Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 6; y++)
        {
            for (int x = 2; x <= 4; x++) { cells[y][x] = 'x'; }
        }
        cells[6][5] = '.'; cells[6][6] = '.'; cells[3][13] = 'x';
        player.Apply(player.Strategy with { TakeAt = [new TilePos(14, 7)], MaxOutstandingTags = 1, FrontierScouting = false });
        PlayerDecision decision = player.Decide(Observe(2, map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));

        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), mark => mark.Untag
            && mark.From.X >= 2 && mark.From.X <= 4 && mark.From.Y >= 5 && mark.From.Y <= 6);
    }

    private static CampaignPlayer RectangleLibraryPlanner()
    {
        var knowledge = new KeeperKnowledge(
        [
            new RoomFacts(room: RoomTypeId.Library, costPerTile: 50, sizes: [], capsCreatures: true,
                rectangles: [new RoomRectangleFacts(width: 3, height: 4, floorSlots: 2, capacity: 5, attraction: 5, gold: 0)]),
        ]);
        CampaignPlayer player = ClosedPlayer(options => options with
        {
            Knowledge = knowledge, AttractionTargets = new Dictionary<RoomTypeId, int> { [RoomTypeId.Library] = 5 },
        });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Library, RoomTypeId.Lair], ExtraRooms = [] });
        return player;
    }

    [Fact]
    public void RectangleOnlyKnowledgeForAnUnavailableRoomDoesNotBlockTheNextOffer()
    {
        PlayerDecision decision = RectangleLibraryPlanner().Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)]));

        Assert.Equal(RoomTypeId.Lair, Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>()).Room);
    }

    [Theory]
    [InlineData(600, false)]
    [InlineData(599, true)]
    public void WaitingForAClaimUsesTheActualRectanglePrice(int gold, bool saving)
    {
        string[] map = KnowledgeChamber(3, 4);
        char[] row = map[3].ToCharArray(); row[3] = 'n'; map[3] = new string(row);
        CampaignPlayer player = RectangleLibraryPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Library] });
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Library)], gold: gold));

        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.BuildRoom);
        Assert.Equal(saving, decision.Thoughts.Single(thought => thought.Routine == "room").Note.Contains("saving gold for Library", StringComparison.Ordinal));
    }

    [Fact]
    public void RequiredOfferedRoomsKeepTheirWallsWhileTheFirstRoomIsExcavated()
    {
        string[] map = [.. RoomRock];
        char[] row = map[5].ToCharArray(); row[0] = '.'; map[5] = new string(row);
        CampaignPlayer player = RecruitmentRoomPlanner();
        var wall = new TilePos(1, 5);
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair, RoomTypeId.Hatchery], Dig = DigMode.Toward, DigTarget = wall });
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 6), new TilePos(4, 8));
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair), Offer(RoomTypeId.Hatchery)], guidance: [hint]));

        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark =>
            (mark.To.X - mark.From.X + 1) * (mark.To.Y - mark.From.Y + 1) == 15);
        Assert.DoesNotContain(new PlayerAction.TagArea(wall, wall), decision.Actions);
    }

    [Fact]
    public void OneFoggedHighlightCannotReserveTheSameInteriorForTwoRoomKinds()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 6; y++)
        {
            for (int x = 2; x <= 4; x++) { cells[y][x] = '?'; }
        }
        cells[4][3] = '#'; cells[4][5] = '.'; cells[4][6] = '.'; cells[5][6] = '.'; cells[6][6] = '.';
        CampaignPlayer player = RecruitmentRoomPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair, RoomTypeId.Hatchery], PlanGoldRoutes = false });
        PlayerDecision decision = player.Decide(Observe(map: [.. cells.Select(row => new string(row))],
            rooms: [Offer(RoomTypeId.Lair), Offer(RoomTypeId.Hatchery)],
            guidance: [new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6))]));

        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, new TilePos(3, 4)));
    }

    [Fact]
    public void ACompletedInitialHatcheryGetsTheExistingHungerSettlingWindow()
    {
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Hatchery] });
        PlayerCreatureSummary[] creatures = [.. Enumerable.Range(0, 4).Select(_ => new PlayerCreatureSummary(Goblin, new TilePos(8, 6), false))];
        PlayerAction.BuildRoom build = Assert.Single(player.Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Hatchery)], creatures: creatures, tick: 0)).Actions.OfType<PlayerAction.BuildRoom>());
        string[] built = PaintKnowledgeRoom(ReadyWalledRooms(), build, 'A');
        creatures[0] = creatures[0] with { Hungry = true }; creatures[1] = creatures[1] with { Hungry = true };
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.Hatchery, 9)];
        PlayerDecision settling = player.Decide(Observe(2, map: built, rooms: [Offer(RoomTypeId.Hatchery)], owned: owned, creatures: creatures, tick: 4));

        Assert.DoesNotContain(settling.Actions, action => action is PlayerAction.TagArea or PlayerAction.BuildRoom);
        PlayerDecision persistent = player.Decide(Observe(3, map: built, rooms: [Offer(RoomTypeId.Hatchery)], owned: owned, creatures: creatures, tick: 1204));
        Assert.Contains(persistent.Actions, action => action is PlayerAction.TagArea);
    }

    [Fact]
    public void PopulationDensityGrowthDoesNotWaitForANewHatcheryToSettle()
    {
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Hatchery] });
        PlayerAction.BuildRoom build = Assert.Single(player.Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Hatchery)], tick: 0)).Actions.OfType<PlayerAction.BuildRoom>());
        string[] built = PaintKnowledgeRoom(ReadyWalledRooms(), build, 'A');
        PlayerCreatureSummary[] creatures = [.. Enumerable.Range(0, 20).Select(_ => new PlayerCreatureSummary(Goblin, new TilePos(8, 6), false))];
        PlayerDecision crowded = player.Decide(Observe(2, map: built, rooms: [Offer(RoomTypeId.Hatchery)],
            owned: [new PlayerRoomSummary(RoomTypeId.Hatchery, 9)], creatures: creatures, tick: 4));

        Assert.Contains(crowded.Actions, action => action is PlayerAction.TagArea);
    }

    [Fact]
    public void ARoomConnectorCanUseAnExistingOwnUnlockedDoor()
    {
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)],
            doors: [new PlayerVisibleDoor(new TilePos(8, 6), 1, Me, Locked: false)]));

        Assert.Equal(new TilePos(7, 2), Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>()).From);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ARoomConnectorRejectsAnEnemyOrLockedDoor(bool enemy, bool locked)
    {
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)],
            doors: [new PlayerVisibleDoor(new TilePos(8, 6), 1, enemy ? Heroes : Me, locked)]));

        Assert.NotEqual(new TilePos(7, 2), Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>()).From);
    }

    [Fact]
    public void AnOwnUnlockedDoorStillCannotBeBuiltOverInsideARoom()
    {
        PlayerDecision decision = RoomPlanner().Decide(Observe(map: ReadyWalledRooms(), rooms: [Offer(RoomTypeId.Lair)],
            doors: [new PlayerVisibleDoor(new TilePos(8, 3), 1, Me, Locked: false)]));

        Assert.NotEqual(new TilePos(7, 2), Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>()).From);
    }

    [Fact]
    public void AnAcceptedGrowthRectangleIsFinishedAfterItsPressureTemporarilyFalls()
    {
        string[] initial = KnowledgeChamber(4, 3, 'A');
        for (int y = 3; y <= 5; y++)
        {
            char[] row = initial[y].ToCharArray(); row[6] = '#'; initial[y] = new string(row);
        }
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Hatchery] });
        PlayerCreatureSummary[] creatures = [.. Enumerable.Range(0, 4).Select(_ => new PlayerCreatureSummary(Goblin, new TilePos(13, 11), false))];
        creatures[0] = creatures[0] with { Hungry = true }; creatures[1] = creatures[1] with { Hungry = true };
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.Hatchery, 9)];
        PlayerDecision excavate = player.Decide(Observe(map: initial, rooms: [Offer(RoomTypeId.Hatchery)], owned: owned, creatures: creatures));
        Assert.Contains(new PlayerAction.TagArea(new TilePos(3, 3), new TilePos(6, 5)), excavate.Actions);
        creatures[0] = creatures[0] with { Hungry = false }; creatures[1] = creatures[1] with { Hungry = false };
        PlayerDecision finish = player.Decide(Observe(2, map: KnowledgeChamber(4, 3, 'A'), rooms: [Offer(RoomTypeId.Hatchery)], owned: owned, creatures: creatures,
            receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));

        PlayerAction.BuildRoom build = Assert.Single(finish.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal((new TilePos(3, 3), new TilePos(6, 5)), (build.From, build.To));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATemporaryThreatDoesNotPermanentlyDiscardAnExcavatedRoom(bool required)
    {
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = required ? [RoomTypeId.Lair] : [], ExtraRooms = required ? [] : [RoomTypeId.Lair] });
        string[] chamber = RoomRock;
        PlayerDecision initial = player.Decide(Observe(map: chamber, rooms: [Offer(RoomTypeId.Lair)]));
        PlayerAction.TagArea mark = initial.Actions.OfType<PlayerAction.TagArea>().First(action => action.To.X > action.From.X && action.To.Y > action.From.Y);
        char[][] cells = [.. chamber.Select(row => row.ToCharArray())];
        foreach (PlayerAction.TagArea excavation in initial.Actions.OfType<PlayerAction.TagArea>())
        {
            for (int y = excavation.From.Y; y <= excavation.To.Y; y++)
            {
                for (int x = excavation.From.X; x <= excavation.To.X; x++) { cells[y][x] = '.'; }
            }
        }
        string[] ready = [.. cells.Select(row => new string(row))];
        var enemy = new PlayerVisibleThing(Handle(90, 2), PlayerThingKind.Creature, mark.From, Heroes, PlayerThingActions.None, Goblin);
        PlayerDecision unsafeNow = player.Decide(Observe(2, map: ready, rooms: [Offer(RoomTypeId.Lair)], things: [enemy]));
        Assert.DoesNotContain(unsafeNow.Actions, action => action is PlayerAction.BuildRoom);
        PlayerDecision safeAgain = player.Decide(Observe(3, map: ready, rooms: [Offer(RoomTypeId.Lair)]));

        Assert.True(safeAgain.Actions.OfType<PlayerAction.BuildRoom>().Any(), string.Join(";", safeAgain.Thoughts));
        PlayerAction.BuildRoom build = Assert.Single(safeAgain.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal((mark.From, mark.To), (build.From, build.To));
    }

    [Theory]
    [InlineData('H', false)]
    [InlineData('U', false)]
    [InlineData('.', true)]
    public void ExistingHeartAndPortalWallsAreProtectedFromUnrelatedExcavation(char glyph, bool accepted)
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 7; x <= 9; x++) { cells[y][x] = glyph; }
        }
        cells[5][8] = '.';
        var wall = new TilePos(9, 5);
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [], Dig = DigMode.Toward, DigTarget = wall });
        PlayerDecision decision = player.Decide(Observe(map: [.. cells.Select(row => new string(row))], rooms: []));

        Assert.Equal(accepted, decision.Actions.Contains(new PlayerAction.TagArea(wall, wall)));
    }

    [Fact]
    public void APreparedProspectiveRoomRevealsItsKeptRingFromItsOwnInterior()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 6; x <= 10; x++)
            {
                if (y is 1 or 5 || x is 6 or 10) { cells[y][x] = '?'; }
            }
        }
        cells[5][8] = '#';
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { PlanGoldRoutes = false, TakeRooms = [], Scouts = 0 });
        player.Decide(Observe(map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 7; x <= 9; x++) { cells[y][x] = '.'; }
        }
        cells[5][8] = '.';
        var worker = new PlayerVisibleThing(Handle(92, 2), PlayerThingKind.Creature, new TilePos(8, 7), Me, PlayerThingActions.PickUp, Imp);
        string[] prepared = [.. cells.Select(row => new string(row))];
        PlayerDecision look = player.Decide(Observe(2, map: prepared, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint], things: [worker]));
        Assert.Contains(new PlayerAction.PickUp(worker.Handle), look.Actions);
        Assert.DoesNotContain(look.Actions, action => action is PlayerAction.TagArea or PlayerAction.BuildRoom);
        PlayerDecision deliver = player.Decide(Observe(3, map: prepared, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint], hand: 1));

        PlayerAction.DropAt drop = Assert.Single(deliver.Actions.OfType<PlayerAction.DropAt>());
        Assert.InRange(drop.Tile.X, 7, 9);
        Assert.InRange(drop.Tile.Y, 2, 4);
    }

    [Fact]
    public void TheNearestAdequatePartlyOpenRoomWinsOverASmallerFartherRectangle()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 4; y++) { for (int x = 2; x <= 4; x++) { cells[y][x] = '.'; } }
        cells[3][5] = '.';
        for (int y = 3; y <= 6; y++) { cells[y][6] = '.'; }
        for (int y = 5; y <= 8; y++) { for (int x = 11; x <= 14; x++) { cells[y][x] = '.'; } }
        cells[7][9] = '.'; cells[7][10] = '.';
        var knowledge = new KeeperKnowledge([
            new RoomFacts(room: RoomTypeId.Lair, costPerTile: 50, sizes: [], capsCreatures: false, rectangles:
            [
                new RoomRectangleFacts(width: 3, height: 3, floorSlots: 1, capacity: 9, attraction: 9, gold: 0),
                new RoomRectangleFacts(width: 4, height: 4, floorSlots: 4, capacity: 16, attraction: 16, gold: 0),
            ]),
        ]);
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = knowledge });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair], ExtraRooms = [], Sites = RoomSites.All });
        PlayerAction.BuildRoom build = Assert.Single(player.Decide(Observe(map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Lair)])).Actions.OfType<PlayerAction.BuildRoom>());

        Assert.Equal((new TilePos(11, 5), new TilePos(14, 8)), (build.From, build.To));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void OccludedExteriorCornersStayUnknownBehindTwoKnownKeptSideWalls(bool corner, bool open, bool builds)
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 4; y++) { for (int x = 7; x <= 9; x++) { cells[y][x] = '.'; } }
        cells[5][8] = '.';
        TilePos unseen = corner ? new TilePos(6, 1) : new TilePos(7, 1);
        cells[unseen.Y][unseen.X] = open ? '.' : '?';
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Sites = RoomSites.None, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerObservation observation = Observe(map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Lair)],
            guidance: [new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4))]);
        PlayerDecision decision = player.Decide(observation);

        Assert.Equal(builds, decision.Actions.OfType<PlayerAction.BuildRoom>().Any(build => build.From == new TilePos(7, 2) && build.To == new TilePos(9, 4)));
        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.TagArea);
        Assert.Equal(open, observation.Tiles[unseen].IsKnown);
    }

    [Fact]
    public void AnUnissuedGrowthChoiceDoesNotForceExcavationAfterItsNeedDisappears()
    {
        string[] initial = KnowledgeChamber(4, 3, 'A');
        for (int y = 3; y <= 5; y++) { char[] row = initial[y].ToCharArray(); row[6] = '#'; initial[y] = new string(row); }
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Hatchery] });
        PlayerCreatureSummary[] creatures = [.. Enumerable.Range(0, 4).Select(_ => new PlayerCreatureSummary(Goblin, new TilePos(13, 11), false))];
        creatures[0] = creatures[0] with { Hungry = true }; creatures[1] = creatures[1] with { Hungry = true };
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.Hatchery, 9)];
        PlayerObservation observed = Observe(map: initial, rooms: [Offer(RoomTypeId.Hatchery)], owned: owned, creatures: creatures);
        var unavailable = new PlayerObservation
        {
            Stamp = observed.Stamp, Phase = observed.Phase, Gold = observed.Gold, Tiles = observed.Tiles,
            Rooms = observed.Rooms, Creatures = observed.Creatures,
            Offers = new PlayerOffers { Actions = PlayerActionKinds.BuildRoom | PlayerActionKinds.SelectPanel, Rooms = observed.Offers.Rooms },
        };
        PlayerDecision unissued = player.Decide(unavailable);
        Assert.DoesNotContain(unissued.Actions, action => action is PlayerAction.TagArea or PlayerAction.BuildRoom);
        creatures[0] = creatures[0] with { Hungry = false }; creatures[1] = creatures[1] with { Hungry = false };
        PlayerDecision unnecessary = player.Decide(Observe(2, map: initial, rooms: [Offer(RoomTypeId.Hatchery)], owned: owned, creatures: creatures));

        Assert.DoesNotContain(unnecessary.Actions, action => action is PlayerAction.TagArea or PlayerAction.BuildRoom);
    }

    [Fact]
    public void AFoggedHintedSquareIsDraggedWholeAtOnce()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 1; y <= 7; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                if (x is 1 or 5 || y is 1 or 7) { cells[y][x] = '?'; }
            }
        }
        cells[4][5] = '.'; cells[4][6] = '.'; cells[5][6] = '.'; cells[6][6] = '.';
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6));
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { PlanGoldRoutes = false, TakeRooms = [], Scouts = 0 });
        PlayerDecision probe = player.Decide(Observe(map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));

        // The owner drags the whole square, fog included (2026-12-08); the site is still checked as tiles come into view.
        Assert.Contains(new PlayerAction.TagArea(hint.Min, hint.Max), probe.Actions);
    }

    [Fact]
    public void ASelectedNeighborGetsOneAdditionalSharedWallApertureWithoutWideningIt()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 6; y <= 8; y++) { for (int x = 7; x <= 9; x++) { cells[y][x] = '#'; } }
        for (int y = 2; y <= 4; y++) { for (int x = 7; x <= 9; x++) { cells[y][x] = 'L'; } }
        cells[3][6] = '.';
        for (int y = 3; y <= 10; y++) { cells[y][5] = '.'; }
        for (int x = 5; x <= 14; x++) { cells[10][x] = '.'; }
        cells[10][13] = 'H';
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Hatchery], Dig = DigMode.Toward, DigTarget = new TilePos(8, 5), PlanGoldRoutes = false });
        PlayerDecision decision = player.Decide(Observe(map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Hatchery)],
            owned: [new PlayerRoomSummary(RoomTypeId.Lair, 9)], guidance: [new PlayerGuidanceRectangle(new TilePos(7, 6), new TilePos(9, 8))]));

        Assert.Contains(new PlayerAction.TagArea(new TilePos(7, 5), new TilePos(7, 5)), decision.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(8, 5), new TilePos(8, 5)), decision.Actions);
    }

    [Theory]
    [InlineData(RoomTypeId.DungeonHeart)]
    [InlineData(RoomTypeId.Portal)]
    public void AClosedNativeRoomCanOpenOneNamedSideGatewayWithoutWideningIt(RoomTypeId room)
    {
        PlayerObservation initial = Observe(map: RoomRock, rooms: []);
        var tiles = new PlayerTile[initial.Tiles.Width * initial.Tiles.Height];
        for (int y = 0; y < initial.Tiles.Height; y++)
        {
            for (int x = 0; x < initial.Tiles.Width; x++)
            {
                var at = new TilePos(x, y);
                tiles[y * initial.Tiles.Width + x] = x >= 7 && x <= 9 && y >= 2 && y <= 4
                    ? new PlayerTile(PlayerTileFlags.Known, Me, room) : initial.Tiles[at];
            }
        }
        var observation = new PlayerObservation
        {
            Stamp = initial.Stamp, Phase = initial.Phase, Gold = initial.Gold, Offers = initial.Offers,
            Tiles = new PlayerTileGrid(initial.Tiles.Width, initial.Tiles.Height, tiles),
        };
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = [], Dig = DigMode.Toward, DigTarget = new TilePos(10, 3) });
        PlayerDecision gateway = player.Decide(observation);
        Assert.Contains(new PlayerAction.TagArea(new TilePos(10, 3), new TilePos(10, 3)), gateway.Actions);
        tiles[3 * initial.Tiles.Width + 10] = new PlayerTile(PlayerTileFlags.Known, Me, default);
        var opened = new PlayerObservation
        {
            Stamp = new PlayerStamp(Run, Me, new GameTick(8), new PlayerRevision(2)), Phase = initial.Phase, Gold = initial.Gold, Offers = initial.Offers,
            Tiles = new PlayerTileGrid(initial.Tiles.Width, initial.Tiles.Height, tiles),
        };
        player.Apply(player.Strategy with { DigTarget = new TilePos(10, 2) });
        PlayerDecision widening = player.Decide(opened);
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(10, 2), new TilePos(10, 2)), widening.Actions);
        player.Apply(player.Strategy with { DigTarget = new TilePos(10, 1) });
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(10, 1), new TilePos(10, 1)), player.Decide(observation).Actions);
    }

    [Fact]
    public void ARecruitingRoomFinishesItsAdmittedExcavationBeforeWaitingForAnotherRecruitingPass()
    {
        CampaignPlayer player = Recruiter(strategy => strategy with { Layout = PlayerLayout.Closed, Rooms = [], ExtraRooms = [], Sites = RoomSites.All, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerRoomSummary[] owned = CoreOwned(more: new PlayerRoomSummary(RoomTypeId.Portal, 9));
        PlayerDecision initial = player.Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.GuardRoom)], owned: owned, gold: 50_000, tick: 1300));
        PlayerAction.TagArea area = initial.Actions.OfType<PlayerAction.TagArea>().First(mark => mark.From != mark.To);
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        foreach (PlayerAction.TagArea mark in initial.Actions.OfType<PlayerAction.TagArea>())
        {
            for (int y = mark.From.Y; y <= mark.To.Y; y++) { for (int x = mark.From.X; x <= mark.To.X; x++) { cells[y][x] = '.'; } }
        }
        PlayerDecision finish = player.Decide(Observe(2, map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.GuardRoom)], owned: owned, gold: 50_000, tick: 1304,
            receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));

        PlayerAction.BuildRoom build = Assert.Single(finish.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal((area.From, area.To), (build.From, build.To));
        string[] prepared = [.. cells.Select(row => new string(row))];
        char[] partialRow = prepared[area.From.Y].ToCharArray(); partialRow[area.From.X] = 'J'; prepared[area.From.Y] = new string(partialRow);
        PlayerDecision partial = player.Decide(Observe(3, map: prepared, rooms: [Offer(RoomTypeId.GuardRoom)],
            owned: [.. owned, new PlayerRoomSummary(RoomTypeId.GuardRoom, 1)], gold: 50_000, tick: 1500));
        Assert.DoesNotContain(partial.Actions, action => action is PlayerAction.BuildRoom or PlayerAction.TagArea);
        string[] complete = PaintKnowledgeRoom(prepared, build, 'J');
        PlayerRoomSummary[] completed = [.. owned, new PlayerRoomSummary(RoomTypeId.GuardRoom, 9)];
        player.Decide(Observe(4, map: complete, rooms: [Offer(RoomTypeId.GuardRoom)], owned: completed, gold: 50_000, tick: 2000));
        PlayerDecision settling = player.Decide(Observe(5, map: complete, rooms: [Offer(RoomTypeId.GuardRoom)], owned: completed, gold: 50_000, tick: 2604));
        Assert.DoesNotContain(settling.Actions, action => action is PlayerAction.BuildRoom or PlayerAction.TagArea);
        PlayerDecision nextPass = player.Decide(Observe(6, map: complete, rooms: [Offer(RoomTypeId.GuardRoom)], owned: completed, gold: 50_000, tick: 3200));
        Assert.Contains(nextPass.Actions, action => action is PlayerAction.BuildRoom or PlayerAction.TagArea);
    }

    [Fact]
    public void AQueuedUnsafeRoomKeepsItsRectangleWhileAnotherRequiredRoomWorks()
    {
        CampaignPlayer player = ClosedPlayer(options => options with { EngagedTiles = 2 });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair, RoomTypeId.Hatchery], ExtraRooms = [], Sites = RoomSites.All, PlanGoldRoutes = false });
        player.Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair), Offer(RoomTypeId.Hatchery)]));
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 4; y++) { for (int x = 7; x <= 9; x++) { cells[y][x] = '.'; } }
        cells[5][7] = '.';
        var enemy = new PlayerVisibleThing(Handle(93, 2), PlayerThingKind.Creature, new TilePos(7, 2), Heroes, PlayerThingActions.None, Goblin);
        PlayerDecision other = player.Decide(Observe(2, map: [.. cells.Select(row => new string(row))],
            rooms: [Offer(RoomTypeId.Lair), Offer(RoomTypeId.Hatchery)], things: [enemy]));

        Assert.Contains(other.Thoughts, thought => thought.Routine == "dig purpose" && thought.Note.StartsWith("Hatchery room site", StringComparison.Ordinal));
        Assert.DoesNotContain(other.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && mark.From.X <= 9 && mark.To.X >= 7 && mark.From.Y <= 4 && mark.To.Y >= 2);
    }

    [Fact]
    public void AThreatenedConnectorSuspendsTheSameAdditionalRoomUntilSafe()
    {
        string[] map = ReadyWalledRooms();
        for (int y = 10; y <= 12; y++) { map[y] = map[y].Remove(6, 5).Insert(6, "RLLLR"); }
        map[9] = map[9].Remove(6, 5).Insert(6, "RR.RR");
        map[13] = map[13].Remove(6, 5).Insert(6, "RRRRR");
        for (int y = 2; y <= 4; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "###"); }
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 2), new TilePos(9, 4));
        var planned = new PlayerAction.TagArea(hint.Min, hint.Max);
        CampaignPlayer player = ClosedPlayer(options => options with { EngagedTiles = 1 });
        player.Apply(player.Strategy with
        {
            Rooms = [RoomTypeId.Lair], ExtraRooms = [], Sites = RoomSites.All, PlanGoldRoutes = false,
            TileTargets = new Dictionary<RoomTypeId, int> { [RoomTypeId.Lair] = 18 },
        });
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Lair)];
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.Lair, 9)];
        PlayerDecision first = player.Decide(Observe(map: map, rooms: rooms, owned: owned, guidance: [hint], tick: 100));
        Assert.Contains(planned, first.Actions);
        var threat = new PlayerVisibleThing(Handle(93, 2), PlayerThingKind.Creature, new TilePos(8, 8), Heroes, PlayerThingActions.None, Goblin);

        for (int look = 0; look < 3; look++)
        {
            PlayerDecision unsafeNow = player.Decide(Observe(2 + look, map: map, rooms: rooms, owned: owned, things: [threat], tick: 104 + 4 * look));
            Assert.Empty(unsafeNow.Actions.OfType<PlayerAction.BuildRoom>());
            Assert.DoesNotContain(unsafeNow.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag);
        }
        for (int y = 2; y <= 4; y++) { map[y] = map[y].Remove(7, 3).Insert(7, "..."); }

        PlayerDecision recovered = player.Decide(Observe(5, map: map, rooms: rooms, owned: owned, tick: 116));

        PlayerAction.BuildRoom build = Assert.Single(recovered.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal((RoomTypeId.Lair, hint.Min, hint.Max), (build.Room, build.From, build.To));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALibraryWithAnUnsafeLairConnectorRetainsTheSiteAndItsProgressAfterResuming(bool completes)
    {
        string[] map = ReadyWalledRooms();
        map[1] = map[1].Remove(7, 3).Insert(7, "#.#");
        map[6] = map[6].Remove(8, 1).Insert(8, "L");
        var hint = new PlayerGuidanceRectangle(new TilePos(7, 1), new TilePos(9, 4));
        var roomMark = new PlayerAction.TagArea(hint.Min, hint.Max);
        CampaignPlayer player = ClosedPlayer(options => options with { EngagedTiles = 1, StallWindowTicks = 10_000 });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Library], ExtraRooms = [], Sites = RoomSites.All, PlanGoldRoutes = false });
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.Library)];
        var enemy = new PlayerVisibleThing(Handle(93, 2), PlayerThingKind.Creature, new TilePos(8, 8), Heroes, PlayerThingActions.None, Goblin);

        PlayerObservation Look(int revision, long tick, bool threatened = false)
        {
            return Observe(revision, map: map, rooms: rooms, guidance: [hint], tick: tick, things: threatened ? [enemy] : []);
        }

        Assert.Contains(roomMark, player.Decide(Look(1, 100)).Actions);
        map[1] = map[1].Remove(7, 3).Insert(7, "x.x");
        player.Decide(Look(2, 104));
        Assert.DoesNotContain(player.Decide(Look(3, 2496, threatened: true)).Actions.OfType<PlayerAction.TagArea>(), tag => !tag.Untag);
        map[1] = map[1].Remove(7, 3).Insert(7, "#.#");
        foreach (int tick in new[] { 2500, 2504 })
        {
            PlayerDecision suspended = player.Decide(Look(tick / 4, tick, threatened: true));
            Assert.Empty(suspended.Actions.OfType<PlayerAction.BuildRoom>());
            Assert.DoesNotContain(suspended.Actions.OfType<PlayerAction.TagArea>(), tag => !tag.Untag);
        }

        if (completes) { map[1] = map[1].Remove(7, 3).Insert(7, "..."); }
        PlayerDecision resumed = player.Decide(Look(627, 2508));
        if (completes)
        {
            PlayerAction.BuildRoom library = Assert.Single(resumed.Actions.OfType<PlayerAction.BuildRoom>());
            Assert.Equal((hint.Min, hint.Max), (library.From, library.To));
        }
        else
        {
            Assert.Contains(roomMark, resumed.Actions);
            PlayerAction.BuildRoom replacement = Assert.Single(player.Decide(Look(630, 2520)).Actions.OfType<PlayerAction.BuildRoom>());
            Assert.NotEqual(hint.Min, replacement.From);
        }
    }

    [Fact]
    public void RevealingAProspectiveExtensionPreservesItsOriginalRoomAndGrowthBounds()
    {
        string[] initial = [.. KnowledgeChamber(4, 3, 'L').Select(row => row.Replace('#', 'R'))];
        char[] top = initial[3].ToCharArray(); top[6] = '?'; initial[3] = new string(top);
        char[] bottom = initial[5].ToCharArray(); bottom[6] = '?'; initial[5] = new string(bottom);
        var knowledge = new KeeperKnowledge([
            new RoomFacts(room: RoomTypeId.Lair, costPerTile: 50, sizes: [], capsCreatures: false, rectangles:
            [
                new RoomRectangleFacts(width: 3, height: 3, floorSlots: 1, capacity: 9, attraction: 9, gold: 0),
                new RoomRectangleFacts(width: 4, height: 3, floorSlots: 2, capacity: 12, attraction: 12, gold: 0),
            ]),
        ]);
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = knowledge });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair], ExtraRooms = [], Sites = RoomSites.All, PlanGoldRoutes = false });
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.Lair, 9, Capacity: 9)];
        player.Decide(Observe(map: initial, rooms: [Offer(RoomTypeId.Lair)], owned: owned, creatures: Goblins(10)));
        string[] ready = KnowledgeChamber(4, 3, 'L');
        PlayerDecision revealed = player.Decide(Observe(2, map: ready, rooms: [Offer(RoomTypeId.Lair)], owned: owned, creatures: Goblins(10)));

        PlayerAction.BuildRoom build = Assert.Single(revealed.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal((new TilePos(3, 3), new TilePos(6, 5)), (build.From, build.To));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TrapConstructionKeepsAnActiveRoomStripAndItsEntranceClear(bool planningRoom)
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 2; y <= 5; y++) { cells[y][8] = '.'; }
        string[] map = [.. cells.Select(row => new string(row))];
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { Rooms = planningRoom ? [RoomTypeId.Lair] : [], PlanGoldRoutes = false, TakeRooms = [] });
        var enemy = new PlayerVisibleThing(Handle(94), PlayerThingKind.Creature, new TilePos(8, 2), Heroes, PlayerThingActions.None, Goblin);
        player.Decide(Observe(map: map, rooms: [], things: [enemy], tick: 0));
        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: planningRoom ? [Offer(RoomTypeId.Lair)] : [], workshop: [Boulder], gold: 10_000, tick: 4));

        if (planningRoom) { Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.PlaceTrap); }
        else { Assert.Contains(decision.Actions, action => action is PlayerAction.PlaceTrap); }
    }

    [Theory]
    [InlineData(19_000, 0, false)]
    [InlineData(50_000, 10_000, false)]
    [InlineData(50_000, 1_000, true)]
    public void ContinuingARecruitingRoomRechecksItsCurrentGoldAndSixPaydayRule(int gold, int wages, bool buys)
    {
        CampaignPlayer player = Recruiter(strategy => strategy with { Layout = PlayerLayout.Closed, Rooms = [], ExtraRooms = [], Sites = RoomSites.All, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerRoomSummary[] owned = CoreOwned(more: new PlayerRoomSummary(RoomTypeId.Portal, 9));
        PlayerDecision initial = player.Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.GuardRoom)], owned: owned, gold: 50_000, tick: 1300));
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        foreach (PlayerAction.TagArea mark in initial.Actions.OfType<PlayerAction.TagArea>())
        {
            for (int y = mark.From.Y; y <= mark.To.Y; y++) { for (int x = mark.From.X; x <= mark.To.X; x++) { cells[y][x] = '.'; } }
        }
        PlayerDecision continuation = player.Decide(Observe(2, map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.GuardRoom)], owned: owned,
            gold: gold, wageBill: wages, tick: 1304, receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));

        Assert.Equal(buys, continuation.Actions.OfType<PlayerAction.BuildRoom>().Any());
    }

    [Theory]
    [InlineData(19_000, 0, false)]
    [InlineData(50_000, 10_000, false)]
    [InlineData(50_000, 1_000, true)]
    public void RepairingAPartialRecruitingRoomRechecksTheRecruitBudget(int gold, int wages, bool buys)
    {
        string[] map = ReadyWalledRooms();
        CampaignPlayer player = Recruiter(strategy => strategy with { Layout = PlayerLayout.Closed, Rooms = [], ExtraRooms = [], Sites = RoomSites.All, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerRoomOffer[] rooms = [Offer(RoomTypeId.GuardRoom)];
        var portal = new PlayerRoomSummary(RoomTypeId.Portal, 9);
        PlayerAction.BuildRoom first = Assert.Single(player.Decide(Observe(map: map, rooms: rooms, owned: CoreOwned(more: portal),
            gold: 50_000, tick: 1300)).Actions.OfType<PlayerAction.BuildRoom>());
        map[first.From.Y] = map[first.From.Y].Remove(first.From.X, 1).Insert(first.From.X, "J");
        PlayerRoomSummary[] partial = CoreOwned(more: [portal, new PlayerRoomSummary(RoomTypeId.GuardRoom, 1)]);
        Assert.Null(Built(player.Decide(Observe(2, map: map, rooms: rooms, owned: partial, gold: 50_000, tick: 1304)), RoomTypeId.GuardRoom));

        PlayerDecision budget = player.Decide(Observe(3, map: map, rooms: rooms, owned: partial, gold: gold, wageBill: wages, tick: 1800));

        Assert.Equal(buys, Built(budget, RoomTypeId.GuardRoom) is not null);
        if (buys) { return; }
        PlayerDecision restored = player.Decide(Observe(4, map: map, rooms: rooms, owned: partial, gold: 65_000, wageBill: 1000, tick: 1804));
        PlayerAction.BuildRoom repair = Assert.Single(restored.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(first, repair);
    }

    [Fact]
    public void ARoomInspectionWorkerLandsBesideAdmittedWorkBeforeLookingAtFutureWalls()
    {
        char[][] cells = [.. RoomRock.Select(row => row.ToCharArray())];
        for (int y = 1; y <= 7; y++)
        {
            for (int x = 1; x <= 5; x++) { if (x is 1 or 5 || y is 1 or 7) { cells[y][x] = '?'; } }
        }
        cells[4][5] = '.'; cells[4][6] = '.'; cells[5][6] = '.'; cells[6][6] = '.';
        var hint = new PlayerGuidanceRectangle(new TilePos(2, 2), new TilePos(4, 6));
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { PlanGoldRoutes = false, TakeRooms = [], Scouts = 0 });
        player.Decide(Observe(map: [.. cells.Select(row => new string(row))], rooms: [Offer(RoomTypeId.Lair)], guidance: [hint]));
        for (int y = 2; y <= 5; y++) { cells[y][2] = '.'; }
        cells[4][3] = '.'; cells[5][3] = '.'; cells[5][4] = '.'; cells[4][4] = 'x';
        string[] prepared = [.. cells.Select(row => new string(row))];
        var worker = new PlayerVisibleThing(Handle(95, 2), PlayerThingKind.Creature, new TilePos(8, 7), Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision look = player.Decide(Observe(2, map: prepared, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint], things: [worker],
            receipts: [new PlayerReceipt(new PlayerActionId(1), PlayerReceiptStatus.Queued)]));
        Assert.Contains(new PlayerAction.PickUp(worker.Handle), look.Actions);
        PlayerDecision deliver = player.Decide(Observe(3, map: prepared, rooms: [Offer(RoomTypeId.Lair)], guidance: [hint], hand: 1));

        PlayerAction.DropAt drop = Assert.Single(deliver.Actions.OfType<PlayerAction.DropAt>());
        Assert.Equal(1, Math.Abs(drop.Tile.X - 4) + Math.Abs(drop.Tile.Y - 4));
        Assert.InRange(drop.Tile.X, 2, 4);
        Assert.InRange(drop.Tile.Y, 2, 6);
    }

    [Theory]
    [InlineData(0, 15, false)]
    [InlineData(2, 18, false)]
    [InlineData(0, 15, true)]
    [InlineData(2, 18, true)]
    public void ExpectedPortalArrivalsAddToTheObservedPlacedPopulationWithoutAnotherBedMargin(int placed, int expectedArea, bool ownedPortal)
    {
        var knowledge = new KeeperKnowledge(rooms:
        [
            new RoomFacts(room: RoomTypeId.Lair, costPerTile: 50, sizes: [], capsCreatures: false, rectangles:
            [
                new RoomRectangleFacts(width: 3, height: 5, floorSlots: 3, capacity: 15, attraction: 15, gold: 0),
                new RoomRectangleFacts(width: 3, height: 6, floorSlots: 4, capacity: 18, attraction: 18, gold: 0),
            ]),
        ], firstPortalCapacity: 15, additionalPortalCapacity: 5);
        CampaignPlayer player = ClosedPlayer(options => options with { Knowledge = knowledge });
        player.Apply(player.Strategy with { Rooms = [RoomTypeId.Lair], ExtraRooms = [], Sites = RoomSites.All, TakeRooms = ownedPortal ? [] : [RoomTypeId.Portal] });
        PlayerDecision decision = player.Decide(Observe(map: RoomRock, rooms: [Offer(RoomTypeId.Lair)], creatures: Goblins(placed),
            owned: ownedPortal ? [new PlayerRoomSummary(RoomTypeId.Portal, 9, Capacity: 15)] : []));
        PlayerAction.TagArea area = decision.Actions.OfType<PlayerAction.TagArea>().First(mark => mark.From != mark.To);

        Assert.Equal(expectedArea, (area.To.X - area.From.X + 1) * (area.To.Y - area.From.Y + 1));
    }


    private static CampaignPlayer ClosedPlayer(Func<CampaignPlayerOptions, CampaignPlayerOptions>? tune = null)
    {
        return WithClosedLayout(Player(tune));
    }

    private static CampaignPlayer WithClosedLayout(CampaignPlayer player)
    {
        player.Apply(player.Strategy with { Layout = PlayerLayout.Closed });
        return player;
    }
}
