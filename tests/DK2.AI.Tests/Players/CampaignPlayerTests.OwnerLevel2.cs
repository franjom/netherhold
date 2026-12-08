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
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void TheArmyGoesOnceMostOfItIsTrained(int lagging, bool goes)
    {
        string[] map = [.. HeartAndFloor];
        map[2] = "R...HHH................#R";
        var way = new TilePos(23, 2);
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { ReadyLevel = 4, PlanGoldRoutes = false, TakeRooms = [] });
        PlayerCreatureSummary[] goblins = [.. Enumerable.Range(0, 8).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(8 + i, 1), false,
            Handle(60 + i), Level: i < lagging ? 1 : 4, Petals: 6))];

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: goblins, tick: 3000,
            guidance: [new PlayerGuidanceRectangle(way, way)]));

        Assert.Equal(goes, decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => !mark.Untag && Covers(mark, way)));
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
