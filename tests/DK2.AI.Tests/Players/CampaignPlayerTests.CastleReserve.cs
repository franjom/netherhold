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
    [Fact]
    public void TheCastleWaveLeavesThreeFitChasersFree()
    {
        CampaignPlayer player = RoadKeeper();
        CreatureTypeId[] types = [Goblin, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin];
        (PlayerVisibleThing[] fighters, PlayerCreatureSummary[] summaries) = ArmyAt(1, types);
        for (int i = 0; i < 3; i++)
        {
            fighters[i] = fighters[i] with { Level = 8 };
            summaries[i] = summaries[i] with { Level = 8 };
        }
        var guard = new PlayerVisibleThing(Handle(90), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        var flower = new PlayerCreatureSummary(Skeleton, RoadPost, false, guard.Handle, Level: 10, Petals: 6);
        PlayerDecision wave = player.Decide(Observe(map: Dungeon, rooms: [], things: [guard, .. fighters],
            creatures: [flower, .. summaries], tick: 101));

        PlayerAction.PickUp[] lifts = [.. wave.Actions.OfType<PlayerAction.PickUp>()];
        Assert.NotEmpty(lifts);
        Assert.DoesNotContain(lifts, lift => fighters.Take(3).Any(chaser => chaser.Handle == lift.Thing));
        Assert.Contains("of 5", AttackNote(wave));
    }

    [Fact]
    public void TheRemainingCastlePartyReturnsHomeIfTheGuardLeavesAfterTheFirstDrop()
    {
        CampaignPlayer player = RoadKeeper();
        (PlayerVisibleThing[] fighters, PlayerCreatureSummary[] summaries) =
            Army(Goblin, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin, Goblin);
        var guard = new PlayerVisibleThing(Handle(90), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        var flower = new PlayerCreatureSummary(Skeleton, RoadPost, false, guard.Handle, Level: 10, Petals: 6);
        player.Decide(Observe(map: Dungeon, rooms: [], things: [guard, .. fighters],
            creatures: [flower, .. summaries], tick: 101));
        guard = new PlayerVisibleThing(Handle(90, 2), PlayerThingKind.Creature, RoadPost, Me, PlayerThingActions.PickUp, Skeleton);
        PlayerDecision first = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 5, things: [guard],
            creatures: [flower with { Handle = guard.Handle }], tick: 105));
        TilePos castleLanding = first.Actions.OfType<PlayerAction.DropAt>().First().Tile;
        Assert.Equal(4, first.Actions.OfType<PlayerAction.DropAt>().Count());

        PlayerDecision interrupted = player.Decide(Observe(3, map: Dungeon, rooms: [], hand: 1, tick: 109));

        Assert.NotEqual(castleLanding, Assert.Single(interrupted.Actions.OfType<PlayerAction.DropAt>()).Tile);
    }
}
