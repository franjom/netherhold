// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

public partial class CampaignPlayerTests
{
    [Theory]
    [InlineData(10, true)]
    [InlineData(13, false)]
    public void AnInterruptedPursuitReleasesTheHeldPartyOnlyWhenItCanMatchTheVisibleEscort(int escort, bool releases)
    {
        CampaignPlayer player = Pursuer();
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin);
        Assert.Equal(4, player.Decide(Observe(map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 101))
            .Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.Equal(4, player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, tick: 105))
            .Actions.OfType<PlayerAction.DropAt>().Count());

        (things, creatures) = ArmyAt(3, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin);
        var chase = new TilePos(2, 2);
        PlayerVisibleThing lord = EnemyLord(3, chase) with { Level = 10 };
        Assert.Equal(4, player.Decide(Observe(3, map: Dungeon, rooms: [], things: [.. things, lord], creatures: creatures, tick: 153))
            .Actions.OfType<PlayerAction.PickUp>().Count());

        var moved = new TilePos(4, 2);
        PlayerDecision interrupted = player.Decide(Observe(4, map: Dungeon, rooms: [], hand: 4,
            things: [EnemyLord(4, moved) with { Level = escort }], tick: 157));
        Assert.Equal(releases ? 4 : 0, interrupted.Actions.OfType<PlayerAction.DropAt>().Count(drop => drop.Tile == moved));
    }
}
