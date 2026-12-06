// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>The body bridge (R65, Level 5 plan step 3): a creature collapsed in water lies on nobody's ground, so a Wooden
/// Bridge is laid under it from own floor; then it lies on own ground for the capture or the rescue.</summary>
public partial class CampaignPlayerTests
{
    /// <summary>Water at x 2..4 on row 2, own floor below it and to its right.</summary>
    private static readonly string[] Pool =
    [
        "RRRRRRRRRRR",
        "R#########R",
        "R#www....#R",
        "R#.......#R",
        "R#.......#R",
        "R#...H...#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R####$####R",
        "RRRRRRRRRRR",
    ];

    private static readonly PlayerRoomOffer WaterBridgeOffer = new PlayerRoomOffer(RoomTypeId.WoodenBridge, new GoldAmount(50), true);

    private static PlayerAction.BuildRoom? Bridged(IReadOnlyList<PlayerRoomSummary> owned, params PlayerVisibleThing[] things)
    {
        return Player().Decide(Observe(map: Pool, rooms: [WaterBridgeOffer], owned: owned, things: things))
            .Actions.OfType<PlayerAction.BuildRoom>().FirstOrDefault(b => b.Room == RoomTypeId.WoodenBridge);
    }

    [Fact]
    public void AnEnemyCollapsedInWaterGetsTheShortestBridgeUnderIt()
    {
        // (3,2) has own floor right below it: one tile, not the two from the east.
        Assert.Equal(new PlayerAction.BuildRoom(RoomTypeId.WoodenBridge, new TilePos(3, 2), new TilePos(3, 2)),
            Bridged([OwnPrison], Body(new TilePos(3, 2))));
        // An own creature down in water, with a Lair to be carried to.
        Assert.NotNull(Bridged([OwnLair], OwnDown(new TilePos(3, 2))));
    }

    [Fact]
    public void ALongerSpanRunsFromBesideOwnFloorToTheBodyWithinThreeTilesAndTheGold()
    {
        // Water at x 2..4 on rows 2 and 3: from (2,2) the span is two tiles down from own floor at (2,4) (three east).
        string[] deep = [.. Pool];
        deep[3] = "R#www....#R";
        PlayerAction.BuildRoom? Laid(int gold, params PlayerVisibleThing[] things)
        {
            return Player().Decide(Observe(map: deep, gold: gold, rooms: [WaterBridgeOffer], owned: [OwnPrison], things: things))
                .Actions.OfType<PlayerAction.BuildRoom>().FirstOrDefault(b => b.Room == RoomTypeId.WoodenBridge);
        }

        Assert.Equal(new PlayerAction.BuildRoom(RoomTypeId.WoodenBridge, new TilePos(2, 3), new TilePos(2, 2)), Laid(5000, Body(new TilePos(2, 2))));
        // Two tiles at 50 each: 60 gold cannot pay.
        Assert.Null(Laid(60, Body(new TilePos(2, 2))));
        // A standing creature of another owner on the short span refuses it (0x0044F800): the span goes the long way.
        var neutral = new PlayerVisibleThing(Handle(7), PlayerThingKind.Creature, new TilePos(2, 3), new PlayerId(PlayerIds.Neutral),
            PlayerThingActions.None, Goblin) { Level = 1, Petals = 6 };
        Assert.Equal(new PlayerAction.BuildRoom(RoomTypeId.WoodenBridge, new TilePos(4, 2), new TilePos(2, 2)), Laid(5000, Body(new TilePos(2, 2)), neutral));
    }

    [Fact]
    public void NoBridgeWithNowhereToTakeTheBodyOrAnEnemyStandingByIt()
    {
        Assert.Null(Bridged([], Body(new TilePos(3, 2))));                                 // no Prison
        Assert.Null(Bridged([OwnLair], Body(new TilePos(3, 2))));                          // a Lair takes no enemy
        Assert.Null(Bridged([OwnPrison], Body(new TilePos(3, 2), petals: 4)));             // standing, not down
        Assert.Null(Bridged([OwnPrison], Body(new TilePos(3, 2)), Raider(new TilePos(4, 3))));
    }
}
