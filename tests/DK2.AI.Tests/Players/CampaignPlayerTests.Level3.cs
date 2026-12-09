// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Simulation.Commands;
using DK2.Simulation.Players;
using Xunit;

namespace DK2.AI.Tests.Players;

/// <summary>The owner's Level 3 wins (2026-12-08 and 12-09): the first Sentry trap on the tile the game flashes (R101) and
/// Wooden Doors beside the traps on the way the enemy comes (R102).</summary>
public sealed partial class CampaignPlayerTests
{
    private static readonly PlayerWorkshopOffer SentryTrap = new PlayerWorkshopOffer(PlayerWorkshopKind.Trap, 3, "Sentry Trap", new GoldAmount(500), true, false);
    private static readonly PlayerWorkshopOffer WoodenDoor = new PlayerWorkshopOffer(PlayerWorkshopKind.Door, 1, "Wooden Door", new GoldAmount(250), true, false);

    // A corridor from the Heart to hero ground, rock on both sides.
    private static readonly string[] HeroCorridor =
    [
        "RRRRRRRRRRRRRRRRR",
        "R...HHH.......hhR",
        "RRRRRRRRRRRRRRRRR",
    ];

    [Fact]
    public void TheFirstSentryTrapIsSelectedThenPlacedOnTheTileTheGameFlashes()
    {
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], PlanGoldRoutes = false, TakeRooms = [] });
        var flash = new TilePos(8, 1);

        PlayerDecision ask = player.Decide(Observe(map: HeroCorridor, rooms: [], workshop: [SentryTrap], gold: 20_000, tick: 100));
        PlayerDecision place = player.Decide(Observe(2, map: HeroCorridor, rooms: [], workshop: [SentryTrap], gold: 20_000, tick: 140,
            guidance: [new PlayerGuidanceRectangle(flash, flash)]));

        Assert.Contains(new PlayerAction.SelectPanel(GuiButtonTarget.Trap(3)), ask.Actions);
        Assert.DoesNotContain(ask.Actions, action => action is PlayerAction.PlaceTrap);
        Assert.Contains(new PlayerAction.PlaceTrap(3, flash), place.Actions);
    }

    [Fact]
    public void AWoodenDoorGoesBesideAnOwnTrapOnTheWayTheEnemyComes()
    {
        string[] map = [.. HeroCorridor];
        map[1] = "R...HHH.k.....hhR";
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], PlanGoldRoutes = false, TakeRooms = [] });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], workshop: [WoodenDoor], gold: 20_000, tick: 1000));

        PlayerAction.PlaceDoor door = Assert.Single(decision.Actions.OfType<PlayerAction.PlaceDoor>());
        Assert.True(Math.Abs(door.Tile.X - 8) == 1 && door.Tile.Y == 1 || door.Tile.X > 8, $"{door.Tile}");
        Assert.Contains(new PlayerAction.SelectPanel(GuiButtonTarget.Door(1)), decision.Actions);
    }
}
