// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;
using Xunit;

namespace DK2.AI.Tests.Players;

/// <summary>Level 5 (2026-12-12): the closed dungeon's way out to the gold across the water.</summary>
public sealed partial class CampaignPlayerTests
{
    [Fact]
    public void ARouteOutIsNotHiddenByACheaperPathThroughTheDungeonsOwnRoom()
    {
        // The cheapest path from the gold at (2,1) comes in over the open floor at (2,3) and across the Portal, where no route
        // may start; the way out is the floor at (1,4) onto the water. Level 5 seed 3 found "no way" to the north gold so.
        string[] map =
        [
            "???????",
            "??$?RRR",
            "?w#?RRR",
            "RwnRRRR",
            "R.U.HRR",
            "RRRRRRR",
        ];
        PlayerRoomOffer[] bridge = [new PlayerRoomOffer(RoomTypeId.WoodenBridge, new GoldAmount(20), true)];
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Portal, 1)];
        PlayerCreatureSummary[] four = [.. Enumerable.Range(1, 4).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(3, 4), false, null, Level: 2, Petals: 6))];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], TakeRooms = [], PlanGoldRoutes = false });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: bridge, owned: owned, creatures: four, gold: 1000, tick: 100));

        string thoughts = string.Join(" | ", decision.Thoughts.Select(t => t.Routine + ": " + t.Note));
        PlayerAction.BuildRoom span = Assert.Single(decision.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.True((RoomTypeId.WoodenBridge, new TilePos(1, 3)) == (span.Room, span.From), thoughts);
        // The same span is laid without the fix by the "nothing left to dig" bridge; the notes tell the route apart.
        Assert.Contains("bridge: toward (2,1)", thoughts, StringComparison.Ordinal);
        Assert.DoesNotContain("no way found", thoughts, StringComparison.Ordinal);
    }

    [Fact]
    public void WithNoKnownGoldTheClosedDungeonGoesForTheNearestFieldThePlaybookNames()
    {
        // No gold is in view; the playbook names fields at (8,1) and (9,1), both still in the fog.
        string[] map = ["RRRRRR????", "RHU..#ww??", "RRRRRR????"];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], TakeRooms = [], PlanGoldRoutes = false, GoldAt = [new TilePos(9, 1), new TilePos(8, 1)] });
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Portal, 1)];

        PlayerDecision decision = player.Decide(Observe(map: map, owned: owned, gold: 1000, tick: 100));

        Assert.Contains(decision.Thoughts, t => t.Note == "gold across the water: the playbook's field at (8,1)");
    }

    [Fact]
    public void ANamedFieldTheDungeonComesNoNearerToIsSetAsideForTheNext()
    {
        string[] map = ["RRRRRR????", "RHU..#ww??", "RRRRRR????"];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], TakeRooms = [], PlanGoldRoutes = false, GoldAt = [new TilePos(9, 1), new TilePos(8, 1)] });
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Portal, 1)];
        var notes = new List<string>();
        var earlyNotes = new List<string>();

        // The ground never moves: after 1600 ticks without coming nearer, (8,1) gives way to (9,1).
        for (int tick = 100; tick <= 1800; tick += 50)
        {
            notes.AddRange(player.Decide(Observe(tick / 50, map: map, owned: owned, gold: 1000, tick: tick)).Thoughts.Select(t => t.Note));
            if (tick == 1650) { earlyNotes.AddRange(notes); }
        }

        Assert.Contains(notes, n => n.StartsWith("set aside the playbook's field at (8,1)", StringComparison.Ordinal));
        Assert.DoesNotContain(earlyNotes, n => n.StartsWith("set aside", StringComparison.Ordinal));
        Assert.Contains("gold across the water: the playbook's field at (9,1)", notes);
    }

    [Fact]
    public void ARoomIsNotSitedWhereItsWallsWouldCloseTheWayOutToTheTakeTarget()
    {
        // The only way to the take target at (8,20) is the diggable channel x 6..9 below the Heart, between rock that cannot
        // be dug; a walled Lair anywhere in it spans the channel with its ring. The nearest site is just below the Heart; the
        // Lair goes north instead. Level 5's rooms walled the Heart off from the hero Prison (hash 606, seeds 3 and 5).
        string[] map =
        [
            "RRRRRRRRRRRRRRRRR",
            "R###############R",
            "R###############R",
            "R###############R",
            "R###############R",
            "RRRRRRRR#RRRRRRRR",
            "RRRRRRRR#RRRRRRRR",
            "RRRRRR#...#RRRRRR",
            "RRRRRR#.H.#RRRRRR",
            "RRRRRR#...#RRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRR####RRRRRRR",
            "RRRRRRRRRRRRRRRRR",
        ];
        CampaignPlayer player = RoomPlanner();
        player.Apply(player.Strategy with { TakeAt = [new TilePos(8, 20)], TakeRooms = [], PlanGoldRoutes = false });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [Offer(RoomTypeId.Lair)]));

        string thoughts = string.Join(" | ", decision.Thoughts.Select(t => t.Routine + ": " + t.Note));
        PlayerAction.TagArea[] squares = [.. decision.Actions.OfType<PlayerAction.TagArea>().Where(mark => mark.To.X - mark.From.X >= 2 && mark.To.Y - mark.From.Y >= 2)];
        Assert.True(squares.Length > 0, thoughts);
        Assert.All(squares, mark => Assert.True(mark.To.Y < 6, thoughts));
        Assert.Contains("would close the way out toward (8,20)", thoughts, StringComparison.Ordinal);
    }

    [Fact]
    public void AClosedDungeonsWayToTheTakeTargetStartsOutOfTheHeartThroughItsWall()
    {
        // The Heart and its walls are the whole dungeon: no corridor floor touches the outside. The way to the hero Prison at
        // (3,8) leaves the Heart's floor through its south wall at (3,5), and that wall is marked to dig. Level 5 seed 5 found
        // "no way" so at tick 1769 (hash 606).
        string[] map =
        [
            "RRRRRRR",
            "R%%%%%R",
            "R%qqq%R",
            "R%qHq%R",
            "R%qqq%R",
            "R%%%%%R",
            "R#####R",
            "R#####R",
            "RRRpRRR",
        ];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], TakeRooms = [], PlanGoldRoutes = false, TakeAt = [new TilePos(3, 8)], RouteTake = 1 });
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 9)];

        PlayerDecision decision = player.Decide(Observe(map: map, owned: owned, gold: 1000, tick: 100));

        string thoughts = string.Join(" | ", decision.Thoughts.Select(t => t.Routine + ": " + t.Note));
        Assert.DoesNotContain("no way found toward (3,8)", thoughts, StringComparison.Ordinal);
        Assert.Contains(decision.Thoughts, t => t.Routine == "route-plan" && t.Note.Contains(">(3,5):", StringComparison.Ordinal));
        Assert.True(decision.Actions.OfType<PlayerAction.TagArea>().Any(mark => mark.From.X <= 3 && mark.To.X >= 3 && mark.From.Y <= 5 && mark.To.Y >= 5), thoughts);
    }

    [Theory]
    [InlineData('q', RoomTypeId.DungeonHeart)]
    [InlineData('U', RoomTypeId.Portal)]
    public void AClosedDungeonWithNoCorridorDigsOutThroughTheHeartsOrThePortalsWall(char floor, RoomTypeId room)
    {
        // Only walls lie between the room's floor and the floor to take at (3,7): no corridor floor to start from. Level 5's
        // Portal lies so above the Heart, and the dungeon stood idle until tick 2000, "no way found toward (16,21)" (2026-12-15).
        string[] map =
        [
            "RRRRRRRRRRR",
            "R%%%%%RRRRR",
            "R%qqq%RRHRR",
            "R%qqq%RRRRR",
            "R%qqq%RRRRR",
            "R%%%%%RRRRR",
            "R#####RRRRR",
            "RRRnRRRRRRR",
        ];
        map = [.. map.Select(row => row.Replace('q', floor))];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], TakeRooms = [], PlanGoldRoutes = false, TakeAt = [new TilePos(3, 7)], RouteTake = 0 });
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(room, 9)];

        PlayerDecision decision = player.Decide(Observe(map: map, owned: owned, gold: 1000, tick: 100));

        string thoughts = string.Join(" | ", decision.Thoughts.Select(t => t.Routine + ": " + t.Note));
        Assert.DoesNotContain("no way found", thoughts, StringComparison.Ordinal);
        Assert.Contains(decision.Actions.OfType<PlayerAction.TagArea>(), mark => mark.From == new TilePos(3, 5));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheBridgeToAGoldFieldIsLaidBeforeThePaydayIsCovered(bool goldField)
    {
        // 1000 gold against a payday need of 6000. The span leads to the gold at (2,1), or, without gold there, to the same
        // tile as the playbook's take target. Level 5 seed 12 held 1737 against 4116, laid no span and went broke.
        string[] map =
        [
            "???????",
            goldField ? "??$?RRR" : "??#?RRR",
            "?w#?RRR",
            "RwnRRRR",
            "R.U.HRR",
            "RRRRRRR",
        ];
        PlayerRoomOffer[] bridge = [new PlayerRoomOffer(RoomTypeId.WoodenBridge, new GoldAmount(20), true)];
        PlayerRoomSummary[] owned = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Portal, 1)];
        PlayerCreatureSummary[] four = [.. Enumerable.Range(1, 4).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(3, 4), false, null, Level: 2, Petals: 6))];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], TakeRooms = [], PlanGoldRoutes = false, TakeAt = goldField ? [] : [new TilePos(2, 1)] });

        PlayerDecision Decide(int wageBill)
        {
            CampaignPlayer fresh = ClosedPlayer();
            fresh.Apply(player.Strategy);
            return fresh.Decide(Observe(map: map, rooms: bridge, owned: owned, creatures: four, gold: 1000, wageBill: wageBill, tick: 100));
        }

        Assert.Single(Decide(wageBill: 0).Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal(goldField ? 1 : 0, Decide(wageBill: 5000).Actions.OfType<PlayerAction.BuildRoom>().Count());
    }
}
