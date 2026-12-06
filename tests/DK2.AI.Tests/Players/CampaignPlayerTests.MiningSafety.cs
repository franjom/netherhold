// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

public partial class CampaignPlayerTests
{
    [Fact]
    public void NewlyVisibleGoldLeavesTheWholeHeldDefencePartyItsDropBudget()
    {
        string[] beforeGold = [.. Hall.Select(row => row.Replace('#', 'R').Replace('$', 'R'))];
        string[] withGold = [.. beforeGold];
        withGold[14] = "RRRRR$RRRRR";
        PlayerVisibleThing[] raiders = [.. Enumerable.Range(0, 3)
            .Select(i => Captive(30 + i, new TilePos(4 + i, 2), Goblin, 2, 6, liftable: false))];
        (PlayerVisibleThing[] army, PlayerCreatureSummary[] flowers) = Army(Goblin, Skeleton, Goblin, Skeleton);
        army = [.. army.Select((fighter, i) => new PlayerVisibleThing(fighter.Handle, PlayerThingKind.Creature,
            new TilePos(2 + i, 13), Me, PlayerThingActions.PickUp, fighter.CreatureType))];
        flowers = [.. army.Select(fighter => new PlayerCreatureSummary(fighter.CreatureType!.Value,
            fighter.Tile, false, fighter.Handle, Level: 3, Petals: 6))];
        CampaignPlayer player = Player();

        PlayerDecision gather = player.Decide(Observe(map: beforeGold, rooms: [], things: [.. raiders, .. army],
            creatures: flowers, tick: 100));
        Assert.Equal(4, gather.Actions.OfType<PlayerAction.PickUp>().Count());

        PlayerDecision release = player.Decide(Observe(2, map: withGold, rooms: [], hand: 4, things: raiders,
            creatures: GoldWorkers(), tick: 132));
        Assert.Equal(4, release.Actions.OfType<PlayerAction.DropAt>().Count());
        Assert.IsType<PlayerAction.DropAt>(release.Actions[0]);
        Assert.DoesNotContain(release.Actions, action => action is PlayerAction.TagArea);
    }

    [Fact]
    public void NewlyVisibleGoldCannotTakeTheOnlyActionFromAHeldCreatureDrop()
    {
        CampaignPlayer player = Player(options => options with { MaxActionsPerDecision = 1 });

        PlayerDecision release = player.Decide(Observe(map: Dungeon, rooms: [], hand: 1,
            creatures: GoldWorkers(), tick: 100));

        Assert.IsType<PlayerAction.DropAt>(Assert.Single(release.Actions));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    public void ADeliveredWorkerWalkingAwayIsNotLiftedAgainDuringItsDeliveryCommitment(int cashIncrease)
    {
        CampaignPlayer player = Player();
        PlayerVisibleThing worker = OwnImp(new TilePos(7, 7));
        PlayerCreatureSummary[] workers = [new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle)];
        PlayerDecision supply = player.Decide(Observe(map: Dungeon, rooms: [], gold: 0, wageBill: 5000,
            things: [worker], creatures: workers, tick: 100));
        Assert.Equal(new PlayerAction.PickUp(worker.Handle), Assert.Single(supply.Actions.OfType<PlayerAction.PickUp>()));

        PlayerDecision delivered = player.Decide(Observe(2, map: Dungeon, rooms: [], gold: 0, wageBill: 5000,
            hand: 1, tick: 104));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(5, 8)), Assert.Single(delivered.Actions.OfType<PlayerAction.DropAt>()));

        for (int step = 0; step < 2; step++)
        {
            var at = new TilePos(7 + step, 8);
            var walking = new PlayerVisibleThing(Handle(2, 3 + step), PlayerThingKind.Creature, at, Me,
                PlayerThingActions.PickUp, Imp);
            PlayerDecision earning = player.Decide(Observe(3 + step, map: Dungeon, rooms: [],
                gold: cashIncrease * (step + 1), wageBill: 5000, things: [walking],
                creatures: [new PlayerCreatureSummary(Imp, at, false, walking.Handle)], tick: 124 + 24 * step));
            Assert.DoesNotContain(earning.Actions, action => action is PlayerAction.PickUp);
        }

        var absent = new PlayerVisibleThing(Handle(2, 5), PlayerThingKind.Creature, new TilePos(8, 8), Me,
            PlayerThingActions.PickUp, Imp);
        PlayerDecision afterCommitment = player.Decide(Observe(5, map: Dungeon, rooms: [],
            gold: cashIncrease * 3, wageBill: 5000, things: [absent],
            creatures: [new PlayerCreatureSummary(Imp, absent.Tile, false, absent.Handle)], tick: 304));
        if (cashIncrease == 0)
        {
            Assert.Equal(new PlayerAction.PickUp(absent.Handle), Assert.Single(afterCommitment.Actions.OfType<PlayerAction.PickUp>()));
        }
        else
        {
            Assert.DoesNotContain(afterCommitment.Actions, action => action is PlayerAction.PickUp);
        }
    }

    [Fact]
    public void AWealthyWalletStaffsANewGoldFieldOnceWithoutRepeatedWorkerTransfers()
    {
        CampaignPlayer player = Player();
        PlayerVisibleThing worker = OwnImp(new TilePos(7, 7));
        PlayerDecision initial = player.Decide(Observe(map: Dungeon, rooms: [], gold: 100000,
            wageBill: 5000, things: [worker],
            creatures: [new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle)], tick: 100));
        Assert.Equal(new PlayerAction.PickUp(worker.Handle), Assert.Single(initial.Actions.OfType<PlayerAction.PickUp>()));

        PlayerDecision delivered = player.Decide(Observe(2, map: Dungeon, rooms: [], gold: 100000,
            wageBill: 5000, hand: 1, tick: 104));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(5, 8)), Assert.Single(delivered.Actions.OfType<PlayerAction.DropAt>()));

        for (int step = 0; step < 2; step++)
        {
            var at = new TilePos(7 + step, 7);
            var walking = new PlayerVisibleThing(Handle(2, 3 + step), PlayerThingKind.Creature, at, Me,
                PlayerThingActions.PickUp, Imp);
            PlayerDecision wealthy = player.Decide(Observe(3 + step, map: Dungeon, rooms: [], gold: 100000,
                wageBill: 5000, things: [walking],
                creatures: [new PlayerCreatureSummary(Imp, at, false, walking.Handle)], tick: step == 0 ? 124 : 304));
            Assert.DoesNotContain(wealthy.Actions, action => action is PlayerAction.PickUp);
        }
    }

    [Fact]
    public void AStaffedGoldFrontLeavesASpareWorkerFreeToSurveyAnotherUnknownRim()
    {
        string[] map =
        [
            "RRRRRRRRRRRRRRRR",
            "RRRRRRRRRRRRRRRR",
            "R?##....H....SRR",
            "RRRRRRRRRRRRRRRR",
        ];
        PlayerVisibleThing[] workers = [Creature(0, 12, 2, Imp), Creature(1, 11, 2, Imp), Creature(2, 8, 2, Imp)];
        PlayerCreatureSummary[] summaries = [.. workers.Select(worker =>
            new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle))];
        CampaignPlayer player = GoldPlanner();

        PlayerDecision survey = player.Decide(Observe(map: map, rooms: [], gold: 5000,
            things: workers, creatures: summaries, tick: 100));

        // The unknown rim's target is behind another solid slab, beyond the ordinary frontier at (3,2).
        Assert.Contains(new PlayerAction.TagArea(new TilePos(2, 2), new TilePos(2, 2)), survey.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(new TilePos(13, 2), new TilePos(13, 2), Untag: true), survey.Actions);
        Assert.Equal(workers[2].Handle, Assert.Single(survey.Actions.OfType<PlayerAction.PickUp>()).Thing);
        PlayerDecision drop = player.Decide(Observe(2, map: map, rooms: [], gold: 5000,
            hand: 1, creatures: summaries, tick: 104));
        Assert.Contains(new PlayerAction.DropAt(new TilePos(4, 2)), drop.Actions);
    }

    [Fact]
    public void RisingCashDoesNotCancelEitherValidStaffedGoldFront()
    {
        string[] map = ["RRRRRRRRRRRRR", "RRRRRRRRRRRRR", "RS....H....SR", "RRRRRRRRRRRRR"];
        PlayerVisibleThing[] workers =
        [
            Creature(0, 2, 2, Imp), Creature(1, 3, 2, Imp),
            Creature(2, 9, 2, Imp), Creature(3, 10, 2, Imp),
        ];
        PlayerCreatureSummary[] summaries = [.. workers.Select(worker =>
            new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle))];
        CampaignPlayer player = GoldPlanner();
        var first = new TilePos(1, 2);
        var second = new TilePos(11, 2);

        PlayerDecision established = player.Decide(Observe(map: map, rooms: [], gold: 100,
            things: workers, creatures: summaries, tick: 100));
        Assert.DoesNotContain(new PlayerAction.TagArea(first, first, Untag: true), established.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(second, second, Untag: true), established.Actions);

        PlayerDecision earning = player.Decide(Observe(2, map: map, rooms: [], gold: 10000,
            things: workers, creatures: summaries, tick: 124));

        Assert.DoesNotContain(new PlayerAction.TagArea(first, first, Untag: true), earning.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(second, second, Untag: true), earning.Actions);
    }

    [Fact]
    public void ANewGoldFieldBeyondADepletedFieldGetsItsOwnInitialWorkerDelivery()
    {
        string[] oldField = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R..H.$RRRRR", "RRRRRRRRRRR"];
        string[] replacement = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R..H..###$R", "RRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerVisibleThing worker = OwnImp(new TilePos(1, 2));
        PlayerDecision initial = player.Decide(Observe(map: oldField, rooms: [], gold: 100000,
            things: [worker], creatures: [new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle)], tick: 100));
        Assert.Equal(new PlayerAction.PickUp(worker.Handle), Assert.Single(initial.Actions.OfType<PlayerAction.PickUp>()));

        PlayerDecision delivered = player.Decide(Observe(2, map: oldField, rooms: [], gold: 100000,
            hand: 1, tick: 104));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(4, 2)), Assert.Single(delivered.Actions.OfType<PlayerAction.DropAt>()));

        var walking = new PlayerVisibleThing(Handle(2, 3), PlayerThingKind.Creature, worker.Tile, Me,
            PlayerThingActions.PickUp, Imp);
        PlayerDecision newField = player.Decide(Observe(3, map: replacement, rooms: [], gold: 100000,
            things: [walking], creatures: [new PlayerCreatureSummary(Imp, walking.Tile, false, walking.Handle)], tick: 132));

        // The new route crosses (5,2), now floor: the old field has no gold left to share a delivery commitment.
        Assert.Equal(new PlayerAction.PickUp(walking.Handle), Assert.Single(newField.Actions.OfType<PlayerAction.PickUp>()));
        PlayerDecision replacementDrop = player.Decide(Observe(4, map: replacement, rooms: [], gold: 100000,
            hand: 1, tick: 136));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(5, 2)), Assert.Single(replacementDrop.Actions.OfType<PlayerAction.DropAt>()));
    }

    [Fact]
    public void MiningOneSlabDoesNotForgetDeliveryToItsRemainingConnectedGoldField()
    {
        string[] oldField = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R..H.$$RRRR", "RRRRRRRRRRR"];
        string[] remaining = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R..H..$RRRR", "RRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerVisibleThing worker = OwnImp(new TilePos(1, 2));
        PlayerDecision initial = player.Decide(Observe(map: oldField, rooms: [], gold: 100000,
            things: [worker], creatures: [new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle)], tick: 100));
        Assert.Equal(new PlayerAction.PickUp(worker.Handle), Assert.Single(initial.Actions.OfType<PlayerAction.PickUp>()));
        PlayerDecision delivered = player.Decide(Observe(2, map: oldField, rooms: [], gold: 100000,
            hand: 1, tick: 104));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(4, 2)), Assert.Single(delivered.Actions.OfType<PlayerAction.DropAt>()));

        var walking = new PlayerVisibleThing(Handle(2, 3), PlayerThingKind.Creature, worker.Tile, Me,
            PlayerThingActions.PickUp, Imp);
        PlayerDecision stillSameField = player.Decide(Observe(3, map: remaining, rooms: [], gold: 100000,
            things: [walking], creatures: [new PlayerCreatureSummary(Imp, walking.Tile, false, walking.Handle)], tick: 132));

        Assert.DoesNotContain(stillSameField.Actions, action => action is PlayerAction.PickUp);
    }

    [Fact]
    public void AnUnchangedEarthSurveyKeepsItsWorkerDeliveryCommitment()
    {
        string[] map = ["RRRRRRRRRRR", "RRRRRRRRRRR", "R..H..##?RR", "RRRRRRRRRRR"];
        CampaignPlayer player = GoldPlanner();
        PlayerVisibleThing worker = OwnImp(new TilePos(1, 2));
        PlayerDecision initial = player.Decide(Observe(map: map, rooms: [], gold: 100000,
            things: [worker], creatures: [new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle)], tick: 100));
        Assert.Equal(new PlayerAction.PickUp(worker.Handle), Assert.Single(initial.Actions.OfType<PlayerAction.PickUp>()));
        PlayerDecision delivered = player.Decide(Observe(2, map: map, rooms: [], gold: 100000,
            hand: 1, tick: 104));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(5, 2)), Assert.Single(delivered.Actions.OfType<PlayerAction.DropAt>()));

        var walking = new PlayerVisibleThing(Handle(2, 3), PlayerThingKind.Creature, worker.Tile, Me,
            PlayerThingActions.PickUp, Imp);
        PlayerDecision unchanged = player.Decide(Observe(3, map: map, rooms: [], gold: 100000,
            things: [walking], creatures: [new PlayerCreatureSummary(Imp, walking.Tile, false, walking.Handle)], tick: 132));

        Assert.DoesNotContain(unchanged.Actions, action => action is PlayerAction.PickUp);
    }

}
