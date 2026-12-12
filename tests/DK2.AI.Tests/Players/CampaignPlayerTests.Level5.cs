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
}
