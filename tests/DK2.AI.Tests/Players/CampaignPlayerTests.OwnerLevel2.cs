// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;
using Xunit;

namespace DK2.AI.Tests.Players;

/// <summary>The owner's corrections from watching the closed-layout bot play Level 2 (2026-12-07 and 2026-12-08):
/// loose gold, readiness (R90), research first, the game's highlights (R89, Level 1's room highlights) and the flashing
/// way to the enemy.</summary>
public sealed partial class CampaignPlayerTests
{
    private static readonly ObjectTypeId LooseGold = new ObjectTypeId(1);
    private static readonly CreatureTypeId Warlock = new CreatureTypeId(5);

    private static readonly string[] HeartAndFloor =
    [
        "RRRRRRRRRRRRRRRRRRRRRRRRR",
        "R...HHH.................R",
        "R...HHH.................R",
        "R...HHH.................R",
        "RRRRRRRRRRRRRRRRRRRRRRRRR",
    ];

    [Fact]
    public void LooseGoldIsLiftedForTheHeartEvenWhenTheStoreIsFull()
    {
        var gold = new PlayerVisibleThing(Handle(40), PlayerThingKind.Object, new TilePos(1, 2), Me, PlayerThingActions.PickUp, objectType: LooseGold);
        CampaignPlayer player = ClosedPlayer(options => options with { GoldObjects = [LooseGold], HeartGold = 16000 });

        PlayerDecision decision = player.Decide(Observe(map: HeartAndFloor, rooms: [], things: [gold], gold: 16000, tick: 1000));

        Assert.Contains(new PlayerAction.PickUp(gold.Handle), decision.Actions);
    }

    [Fact]
    public void LooseGoldWaitsWhileAHeroIsInView()
    {
        var gold = new PlayerVisibleThing(Handle(40), PlayerThingKind.Object, new TilePos(1, 2), Me, PlayerThingActions.PickUp, objectType: LooseGold);
        var hero = new PlayerVisibleThing(Handle(41), PlayerThingKind.Creature, new TilePos(22, 2), Heroes, PlayerThingActions.None, Dwarf);
        CampaignPlayer player = ClosedPlayer(options => options with { GoldObjects = [LooseGold], HeartGold = 16000, Heroes = [Dwarf] });

        PlayerDecision decision = player.Decide(Observe(map: HeartAndFloor, rooms: [], things: [gold, hero], gold: 5000, tick: 1000));

        Assert.DoesNotContain(new PlayerAction.PickUp(gold.Handle), decision.Actions);
    }

    [Theory]
    [InlineData(1, 2, true)]
    [InlineData(2, 3, true)]
    [InlineData(3, 3, false)]
    [InlineData(1, 1, false)]
    public void TheArmyGoesOnceThreeQuartersOfTheFrontLineAreTrainedAndAllAreAtLeastLevelTwo(int lagging, int laggardLevel, bool goes)
    {
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { ReadyLevel = 4, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerCreatureSummary[] goblins = [.. Enumerable.Range(0, 8).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(8 + i, 1), false,
            Handle(60 + i), Level: i < lagging ? laggardLevel : 4, Petals: 6))];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: goblins, tick: 3000,
            guidance: [new PlayerGuidanceRectangle(way, way)]));

        Assert.Equal(goes, decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag && Covers(mark, way)));
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(1, false)]
    public void ASupportCreatureNeedsOnlyLevelTwo(int warlockLevel, bool goes)
    {
        // R90 (owner, 2026-12-08): the front line trains to the cap, everyone to at least level 2; a Warlock is Support.
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer(options => options with
        {
            FightStyles = new Dictionary<CreatureTypeId, FightStyle> { [Goblin] = FightStyle.Flanker, [Warlock] = FightStyle.Support },
        });
        player.Apply(player.Strategy with { ReadyLevel = 4, PlanGoldRoutes = false, TakeRooms = [] });
        // Two Goblins and a Warlock: the old rule (a quarter of all fighters may lag) would hold the army for the Warlock.
        PlayerCreatureSummary[] army =
        [
            .. Enumerable.Range(0, 2).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(8 + i, 1), false, Handle(60 + i), Level: 4, Petals: 6)),
            new PlayerCreatureSummary(Warlock, new TilePos(14, 1), false, Handle(70), Level: warlockLevel, Petals: 6),
        ];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: army, tick: 3000,
            guidance: [new PlayerGuidanceRectangle(way, way)]));

        Assert.Equal(goes, decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag && Covers(mark, way)));
    }

    [Theory]
    [InlineData(240, 1000, 1000, true, true)]
    [InlineData(200, 1000, 1000, true, false)]
    [InlineData(240, 1000, 1500, true, false)]
    [InlineData(240, 3000, 1000, true, false)]
    [InlineData(240, 1000, 1000, false, false)]
    [InlineData(240, 500, 800, true, false)]
    [InlineData(240, 800, 600, true, true)]
    public void TheArmyGoesUntrainedOnceTrainingIsStuckForGold(int ticks, int middleGold, int lastGold, bool trainingRoom, bool goes)
    {
        // R90 (owner, 2026-12-08): training pauses while gold is short, so once gold has stayed below the payday budget a
        // game minute without rising, the army goes with what it has. Gold that is rising (mining after a payday), a look
        // with enough gold, or no Training Room yet keeps it waiting.
        string[] map = [.. HeartAndFloor];
        map[1] = "R...HHH...GGG...........R";
        map[2] = "R...HHH...GGG..........#R";
        map[3] = "R...HHH...GGG...........R";
        var way = new TilePos(23, 2);
        if (!trainingRoom) { for (int y = 1; y <= 3; y++) { map[y] = map[y].Replace('G', '.'); } }
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { ReadyLevel = 4, GoldBudget = 1, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerCreatureSummary[] goblins = [.. Enumerable.Range(0, 4).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(16 + i, 1), false,
            Handle(60 + i), Level: 1, Petals: 6))];
        PlayerGuidanceRectangle[] lit = [new PlayerGuidanceRectangle(way, way)];
        PlayerRoomSummary[] owned = trainingRoom ? [new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9)] : [];

        player.Decide(Observe(map: map, rooms: [], creatures: goblins, tick: 3000, gold: 1000, wageBill: 2000, guidance: lit, owned: owned));
        player.Decide(Observe(2, map: map, rooms: [], creatures: goblins, tick: 3100, gold: middleGold, wageBill: 2000, guidance: lit, owned: owned));
        PlayerDecision decision = player.Decide(Observe(3, map: map, rooms: [], creatures: goblins, tick: 3000 + ticks, gold: lastGold,
            wageBill: 2000, guidance: lit, owned: owned));

        Assert.True(goes == decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag && Covers(mark, way)),
            string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 1)]
    public void ALoneIntruderAtHomeMeetsAPartyOfThree(bool closed, int lifted)
    {
        // R96 (owner, 2026-12-08: "let them reach dungeon heart, instead of throwing creatures on top of them"): in the
        // closed layout an enemy inside the home guard is met by twice the intruders and one more, lifted together.
        var dwarf = new PlayerVisibleThing(Handle(41), PlayerThingKind.Creature, new TilePos(10, 2), Heroes, PlayerThingActions.None, Dwarf);
        PlayerVisibleThing[] goblins = [.. Enumerable.Range(0, 4).Select(i =>
            new PlayerVisibleThing(Handle(60 + i), PlayerThingKind.Creature, new TilePos(18 + i, 1), Me, PlayerThingActions.PickUp, Goblin))];
        PlayerCreatureSummary[] flowers = [.. goblins.Select(goblin => new PlayerCreatureSummary(Goblin, goblin.Tile, false, goblin.Handle, Level: 2, Petals: 6))];
        CampaignPlayer player = closed ? ClosedPlayer(options => options with { Heroes = [Dwarf] }) : Player(options => options with { Heroes = [Dwarf] });

        PlayerDecision decision = player.Decide(Observe(map: HeartAndFloor, rooms: [], things: [dwarf, .. goblins], creatures: flowers, tick: 2000));

        Assert.True(lifted == decision.Actions.OfType<PlayerAction.PickUp>().Count(),
            string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Fact]
    public void AnOrdinaryDropDoesNotDelayTheDefence()
    {
        // R96: only a drop into a fight starts the drop cooldown in the closed layout (Level 2 seed 1, 2026-12-08: work
        // drops kept restarting it while the Dwarves walked to the Heart).
        var dwarf = new PlayerVisibleThing(Handle(41), PlayerThingKind.Creature, new TilePos(10, 2), Heroes, PlayerThingActions.None, Dwarf);
        PlayerVisibleThing[] goblins = [.. Enumerable.Range(0, 4).Select(i =>
            new PlayerVisibleThing(Handle(60 + i), PlayerThingKind.Creature, new TilePos(18 + i, 1), Me, PlayerThingActions.PickUp, Goblin))];
        PlayerCreatureSummary[] flowers = [.. goblins.Select(goblin => new PlayerCreatureSummary(Goblin, goblin.Tile, false, goblin.Handle, Level: 2, Petals: 6))];
        CampaignPlayer player = ClosedPlayer(options => options with { Heroes = [Dwarf] });

        PlayerDecision drop = player.Decide(Observe(map: HeartAndFloor, rooms: [], hand: 1, things: goblins, creatures: flowers, tick: 2000));
        PlayerDecision answer = player.Decide(Observe(2, map: HeartAndFloor, rooms: [], things: [dwarf, .. goblins], creatures: flowers, tick: 2004));

        Assert.Contains(drop.Actions, action => action is PlayerAction.DropAt);
        Assert.True(answer.Actions.OfType<PlayerAction.PickUp>().Count() == 3,
            string.Join(" | ", answer.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Fact]
    public void ADropIntoTheFightStartsTheCooldown()
    {
        // R96's positive control: the party dropped on an intruder is followed by no second party within the cooldown.
        var dwarf = new PlayerVisibleThing(Handle(41), PlayerThingKind.Creature, new TilePos(10, 2), Heroes, PlayerThingActions.None, Dwarf);
        PlayerVisibleThing[] goblins = [.. Enumerable.Range(0, 6).Select(i =>
            new PlayerVisibleThing(Handle(60 + i), PlayerThingKind.Creature, new TilePos(15 + i, 1), Me, PlayerThingActions.PickUp, Goblin))];
        PlayerCreatureSummary[] flowers = [.. goblins.Select(goblin => new PlayerCreatureSummary(Goblin, goblin.Tile, false, goblin.Handle, Level: 2, Petals: 6))];
        CampaignPlayer player = ClosedPlayer(options => options with { Heroes = [Dwarf] });

        PlayerDecision lift = player.Decide(Observe(map: HeartAndFloor, rooms: [], things: [dwarf, .. goblins], creatures: flowers, tick: 2000));
        PlayerDecision drop = player.Decide(Observe(2, map: HeartAndFloor, rooms: [], hand: 3, things: [dwarf, .. goblins.Skip(3)], creatures: flowers, tick: 2004));
        PlayerDecision after = player.Decide(Observe(3, map: HeartAndFloor, rooms: [], things: [dwarf, .. goblins.Skip(3)], creatures: flowers, tick: 2008));

        Assert.Equal(3, lift.Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.Contains(drop.Actions, action => action is PlayerAction.DropAt);
        Assert.True(!after.Actions.OfType<PlayerAction.PickUp>().Any(),
            string.Join(" | ", after.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Theory]
    [InlineData('%', false)]
    [InlineData('#', true)]
    public void TheBotNeverBreaksItsOwnWallToLookIntoTheFog(char wall, bool surveys)
    {
        // R95 (owner, 2026-12-08: "why TF did it dig this tile???"): fog behind a fortified own wall is no reason to
        // break the wall; fog behind plain rock may be surveyed.
        string[] map = ["RRRRRRRRRR", "R....R???R", "R.H.." + wall + "???R", "R....R???R", "RRRRRRRRRR"];
        CampaignPlayer player = WithClosedLayout(Scouter());
        player.Apply(player.Strategy with { Dig = DigMode.GoldFirst, MaxOutstandingTags = 1, PlanGoldRoutes = true });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], tick: 1000, things: [HomeImp, .. Crew]));

        string thoughts = string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note));
        Assert.True(surveys == thoughts.Contains("gold survey tunnel", StringComparison.Ordinal), thoughts);
    }

    [Theory]
    [InlineData(true, 4)]
    [InlineData(false, 3)]
    public void OnceTheArmyHasGoneEveryFightTakesTheWholeArmy(bool gone, int lifted)
    {
        // R97 (owner, 2026-12-08: "why didn't it throw its entire army at the lord of the land when he appeared?"): a lone
        // hero far from home meets every free fighter once the army has gone (four, the decision's action slots), and a
        // party of three before (R98: never one alone).
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        var lord = new PlayerVisibleThing(Handle(41), PlayerThingKind.Creature, new TilePos(21, 3), Heroes, PlayerThingActions.None, Dwarf);
        PlayerVisibleThing[] goblins = [.. Enumerable.Range(0, 5).Select(i =>
            new PlayerVisibleThing(Handle(60 + i), PlayerThingKind.Creature, new TilePos(8 + i, 1), Me, PlayerThingActions.PickUp, Goblin))];
        PlayerCreatureSummary[] flowers = [.. goblins.Select(goblin => new PlayerCreatureSummary(Goblin, goblin.Tile, false, goblin.Handle, Level: 4, Petals: 6))];
        CampaignPlayer player = ClosedPlayer(options => options with { Heroes = [Dwarf] });
        player.Apply(player.Strategy with { ReadyLevel = 4, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerGuidanceRectangle[] lit = gone ? [new PlayerGuidanceRectangle(way, way)] : [];
        player.Decide(Observe(map: map, rooms: [], things: goblins, creatures: flowers, tick: 3000, guidance: lit));

        PlayerDecision decision = player.Decide(Observe(2, map: map, rooms: [], things: [lord, .. goblins], creatures: flowers, tick: 3004));

        Assert.True(lifted == decision.Actions.OfType<PlayerAction.PickUp>().Count(),
            string.Join(" | ", decision.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Fact]
    public void APlaybookLevelAboveTheTrainingRoomCapIsTheCap()
    {
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer(options => options with { TrainingMaxLevel = 4 });
        player.Apply(player.Strategy with { ReadyLevel = 6, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerCreatureSummary[] goblins = [.. Enumerable.Range(0, 4).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(8 + i, 1), false,
            Handle(60 + i), Level: 4, Petals: 6))];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: goblins, tick: 3000,
            guidance: [new PlayerGuidanceRectangle(way, way)]));

        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, way));
    }

    [Fact]
    public void AnArmyWithNoFrontLineGoesOnceAllAreLevelTwo()
    {
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer(options => options with
        {
            FightStyles = new Dictionary<CreatureTypeId, FightStyle> { [Goblin] = FightStyle.Flanker, [Warlock] = FightStyle.Support },
        });
        player.Apply(player.Strategy with { ReadyLevel = 4, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerCreatureSummary[] warlocks = [.. Enumerable.Range(0, 3).Select(i => new PlayerCreatureSummary(Warlock, new TilePos(8 + i, 1), false,
            Handle(60 + i), Level: 2, Petals: 6))];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: warlocks, tick: 3000,
            guidance: [new PlayerGuidanceRectangle(way, way)]));

        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, way));
    }

    [Theory]
    [InlineData(true, true, 3, false)]
    [InlineData(true, true, 4, true)]
    [InlineData(true, false, 1, true)]
    [InlineData(false, true, 1, true)]
    public void TheArmyTrainsToTheTrainingRoomCapWhereTheLevelHasOne(bool trainingRoom, bool planned, int level, bool goes)
    {
        // R90: with no playbook level, an offered Training Room the bot's rooms include sets the wait to its cap (4); a
        // level without one, or one the bot will not build, does not wait.
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { PlanGoldRoutes = false, TakeRooms = [], Rooms = planned ? [RoomTypeId.TrainingRoom] : [], ExtraRooms = [] });
        PlayerCreatureSummary[] goblins = [new PlayerCreatureSummary(Goblin, new TilePos(8, 1), false, Handle(60), Level: level, Petals: 6)];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: trainingRoom ? [Offer(RoomTypeId.TrainingRoom)] : [], creatures: goblins,
            tick: 3000, guidance: [new PlayerGuidanceRectangle(way, way)]));

        Assert.Equal(goes, decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag && Covers(mark, way)));
    }

    [Fact]
    public void AnUndiggableHighlightedTileIsNotMarked()
    {
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................RR";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { PlanGoldRoutes = false, TakeRooms = [] });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], tick: 3000, guidance: [new PlayerGuidanceRectangle(way, way)]));

        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.TagArea>(), mark => !mark.Untag && Covers(mark, way));
    }

    [Fact]
    public void TheFlashingWayIsRememberedBetweenFlashes()
    {
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { ReadyLevel = 2, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerCreatureSummary[] untrained = [new PlayerCreatureSummary(Goblin, new TilePos(8, 1), false, Handle(60), Level: 1, Petals: 6)];
        PlayerCreatureSummary[] trained = [untrained[0] with { Level = 2 }];

        PlayerDecision lit = player.Decide(Observe(map: map, rooms: [], creatures: untrained, tick: 3000,
            guidance: [new PlayerGuidanceRectangle(way, way)]));
        PlayerDecision dark = player.Decide(Observe(2, map: map, rooms: [], creatures: trained, tick: 3004));

        Assert.DoesNotContain(lit.Actions.OfType<PlayerAction.TagArea>(), mark => Covers(mark, way));
        Assert.True(dark.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag && Covers(mark, way)),
            string.Join(" | ", dark.Thoughts.Select(thought => thought.Routine + ": " + thought.Note)));
    }

    [Fact]
    public void AResearcherStaysInTheLibraryWhileResearchIsLeft()
    {
        string[] map =
        [
            "RRRRRRRRRRRRRRRRRRR",
            "R...HHH...BBB.GGG.R",
            "R...HHH...BBB.GGG.R",
            "R...HHH...BBB.GGG.R",
            "RRRRRRRRRRRRRRRRRRR",
        ];
        var researcher = new PlayerVisibleThing(Handle(70), PlayerThingKind.Creature, new TilePos(11, 2), Me, PlayerThingActions.PickUp, Warlock);
        var idle = new PlayerVisibleThing(Handle(71), PlayerThingKind.Creature, new TilePos(8, 2), Me, PlayerThingActions.PickUp, Goblin);
        PlayerCreatureSummary[] creatures =
        [
            new PlayerCreatureSummary(Warlock, researcher.Tile, false, researcher.Handle, Level: 1, Petals: 6),
            new PlayerCreatureSummary(Goblin, idle.Tile, false, idle.Handle, Level: 1, Petals: 6),
        ];
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 9), new PlayerRoomSummary(RoomTypeId.Library, 9),
            new PlayerRoomSummary(RoomTypeId.TrainingRoom, 9)];
        CampaignPlayer player = ClosedPlayer(options => options with { ResearchItems = 2 });
        player.Apply(player.Strategy with { ReadyLevel = 2, PlanGoldRoutes = false, TakeRooms = [] });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], things: [researcher, idle], creatures: creatures, owned: owned,
            gold: 20000, tick: 2000));

        Assert.DoesNotContain(new PlayerAction.PickUp(researcher.Handle), decision.Actions);
        Assert.Contains(new PlayerAction.PickUp(idle.Handle), decision.Actions);
    }

    [Fact]
    public void TheFirstRoomWaitsForTheGameToHighlightItsSpot()
    {
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { PlanGoldRoutes = false, TakeRooms = [], Scouts = 0, RoomHintWaitTicks = 200 });

        PlayerDecision early = player.Decide(Observe(map: [.. RoomRock], rooms: [Offer(RoomTypeId.Lair)], tick: 50));

        Assert.DoesNotContain(early.Actions, action => action is PlayerAction.TagArea or PlayerAction.BuildRoom);
        Assert.Contains(early.Thoughts, thought => thought.Routine == "room" && thought.Note.Contains("wait for the game to highlight", StringComparison.Ordinal));
    }
}
