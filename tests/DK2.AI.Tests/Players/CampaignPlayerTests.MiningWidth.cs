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
    [InlineData('$', false, false, true)]
    [InlineData('#', false, false, true)]
    [InlineData('$', true, false, false)]
    [InlineData('#', false, true, false)]
    public void ANativeTreasuryCanOpenASafeNarrowMiningGateway(char terrain, bool threatened, bool lockedDoor, bool opens)
    {
        string[] map = ["RRRR?RRRR", $"RRRR{terrain}RRRR", "RRRTTTRRR", "RRRTTTRRR", "RH.TTTRRR", "RRRRRRRRR"];
        var gateway = new TilePos(4, 1);
        var enemy = new PlayerVisibleThing(Handle(90, 2), PlayerThingKind.Creature, gateway, Heroes, PlayerThingActions.None, Goblin);
        PlayerDecision decision = WithClosedLayout(GoldPlanner()).Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000,
            things: threatened ? [enemy] : [], doors: lockedDoor ? [new PlayerVisibleDoor(gateway, 1, Me, Locked: true)] : []));

        Assert.Equal(opens, decision.Actions.Contains(new PlayerAction.TagArea(gateway, gateway)));
    }

    [Fact]
    public void ASurveySkipsAWideningRimAndUsesAnotherNarrowRim()
    {
        string[] map = ["RRRRRRRRRRR", "RR..#???RRR", "RH....RRRRR", "RRRRR#RRRRR", "RRRRR?RRRRR"];

        PlayerDecision decision = WithClosedLayout(GoldPlanner()).Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(4, 1), new TilePos(4, 1)), decision.Actions);
        Assert.Contains(new PlayerAction.TagArea(new TilePos(5, 3), new TilePos(5, 3)), decision.Actions);
    }

    [Fact]
    public void AGoldApproachDoesNotWidenAKnownPassage()
    {
        string[] map = ["RRRRRRRRR", "RR..#$RRR", "RH...RRRR", "RRRRRRRRR"];

        PlayerDecision decision = WithClosedLayout(GoldPlanner()).Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        Assert.Empty(decision.Actions.OfType<PlayerAction.TagArea>());
    }

    [Fact]
    public void ASeamCanBeMinedBesideAKnownOpenSquare()
    {
        string[] map = ["RRRRRRRRR", "RR..$RRRR", "RH....RRR", "RRRRRRRRR"];

        PlayerDecision decision = WithClosedLayout(GoldPlanner()).Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        Assert.Contains(new PlayerAction.TagArea(new TilePos(4, 1), new TilePos(4, 1)), decision.Actions);
    }

    [Fact]
    public void AVisiblePendingDigCountsWhenKeepingASurveyNarrow()
    {
        string[] map = ["RRRRRRRRRRR", "RR.x#???RRR", "RH....RRRRR", "RRRRR#RRRRR", "RRRRR?RRRRR"];

        PlayerDecision decision = WithClosedLayout(GoldPlanner()).Decide(Observe(map: map, rooms: [], creatures: GoldWorkers(), tick: 1000));

        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(4, 1), new TilePos(4, 1)), decision.Actions);
        Assert.Contains(new PlayerAction.TagArea(new TilePos(5, 3), new TilePos(5, 3)), decision.Actions);
    }

    [Fact]
    public void ASurveyIsRevalidatedWhenNewlyOpenFloorWouldMakeItWidenThePassage()
    {
        string[] before = ["RRRRRRRRRRR", "RRR.#???RRR", "RH..RRRRRRR", "RRRRRRRRRRR"];
        var target = new TilePos(4, 1);
        CampaignPlayer player = WithClosedLayout(GoldPlanner());
        PlayerDecision opening = player.Decide(Observe(map: before, rooms: [], creatures: GoldWorkers(), tick: 1000));
        Assert.Contains(new PlayerAction.TagArea(target, target), opening.Actions);
        string[] after = ["RRRRRRRRRRR", "RRR.x???RRR", "RH...RRRRRR", "RRRRRRRRRRR"];

        PlayerDecision changed = player.Decide(Observe(2, map: after, rooms: [], creatures: GoldWorkers(), tick: 1004));

        Assert.Contains(new PlayerAction.TagArea(target, target, Untag: true), changed.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(target, target), changed.Actions);
    }
}
