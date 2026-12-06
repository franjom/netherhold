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
    private static readonly string[] MarkedRaidMap =
    [
        "RRRRRRRRRRRRRRR",
        "R...........RRR",
        "R.H....x..h.RRR",
        "R............RR",
        "RRRRRRRRRRRRRRR",
    ];

    [Fact]
    public void RepeatedImpCasualtiesAtAMarkSendAFitPartyAndPauseDigging()
    {
        CampaignPlayer player = DigRaidPlayer();
        var mark = new TilePos(7, 2);
        player.Decide(DigRaidView(1, 1000, 1));
        PlayerDecision raid = player.Decide(DigRaidView(2, 1004, 2));

        Assert.Contains(new PlayerAction.TagArea(mark, mark, Untag: true), raid.Actions);
        Assert.Equal(3, raid.Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.DoesNotContain(new PlayerAction.PickUp(Handle(8, 2)), raid.Actions);

        PlayerDecision land = player.Decide(DigRaidView(3, 1008, 2, hand: 3, marked: false));
        PlayerAction.DropAt[] party = [.. land.Actions.OfType<PlayerAction.DropAt>()];
        Assert.Equal(3, party.Length);
        Assert.All(party, drop => Assert.True(Math.Max(Math.Abs(drop.Tile.X - 10), Math.Abs(drop.Tile.Y - 2)) >= 3));
        Assert.DoesNotContain(new PlayerAction.TagArea(mark, mark), land.Actions);
    }

    [Fact]
    public void OneDyingImpOnlyCountsOnceAndAnEmptyFrontierDoesNotTriggerARaid()
    {
        CampaignPlayer player = DigRaidPlayer();
        player.Decide(DigRaidView(1, 1000, 1));
        PlayerDecision repeat = player.Decide(DigRaidView(2, 1004, 1));
        PlayerDecision away = player.Decide(DigRaidView(3, 1008, 2, marked: false));

        Assert.DoesNotContain(repeat.Actions, action => action is PlayerAction.TagArea { Untag: true } or PlayerAction.PickUp);
        Assert.DoesNotContain(away.Actions, action => action is PlayerAction.TagArea { Untag: true } or PlayerAction.PickUp);
    }

    [Fact]
    public void DefenderDownLetsTheMarkedApproachResume()
    {
        CampaignPlayer player = DigRaidPlayer();
        var mark = new TilePos(7, 2);
        player.Decide(DigRaidView(1, 1000, 1));
        player.Decide(DigRaidView(2, 1004, 2));
        PlayerDecision active = player.Decide(DigRaidView(3, 1008, 2, marked: false));
        PlayerDecision down = player.Decide(DigRaidView(4, 1012, 2, marked: false, raiderPetals: 1));

        Assert.DoesNotContain(new PlayerAction.TagArea(mark, mark), active.Actions);
        Assert.Contains(new PlayerAction.TagArea(mark, mark), down.Actions);
    }

    [Fact]
    public void RepeatedRosterLossesAtAnExposedMarkKeepItPausedAcrossLostSight()
    {
        CampaignPlayer player = DigRaidPlayer();
        var mark = new TilePos(7, 2);
        player.Decide(DigRaidView(1, 1000, 0, workers: 3));
        PlayerDecision first = player.Decide(DigRaidView(2, 1004, 0, workers: 2));
        PlayerDecision second = player.Decide(DigRaidView(3, 1008, 0, workers: 1));
        PlayerDecision hidden = player.Decide(DigRaidView(4, 1012, 0, marked: false, raiderVisible: false));
        Assert.DoesNotContain(new PlayerAction.TagArea(mark, mark, Untag: true), first.Actions);
        Assert.Contains(new PlayerAction.TagArea(mark, mark, Untag: true), second.Actions);
        Assert.DoesNotContain(new PlayerAction.TagArea(mark, mark), hidden.Actions);
    }

    [Fact]
    public void AnUnrelatedFallenEnemyDoesNotClearTheRaid()
    {
        CampaignPlayer player = DigRaidPlayer();
        var mark = new TilePos(7, 2);
        player.Decide(DigRaidView(1, 1000, 1));
        player.Decide(DigRaidView(2, 1004, 2));
        PlayerDecision hidden = player.Decide(DigRaidView(3, 1008, 0,
            marked: false, raiderVisible: false, unrelatedDown: true));
        Assert.DoesNotContain(new PlayerAction.TagArea(mark, mark), hidden.Actions);
    }

    [Fact]
    public void ANearbyRoomSiteCannotTagAcrossThePausedDig()
    {
        var target = new Dictionary<RoomTypeId, int> { [RoomTypeId.Library] = 5 };
        CampaignPlayer player = Player(options => options with { Knowledge = Facts, AttractionTargets = target });
        string[] marked = [.. Dungeon];
        marked[2] = "R#.....x.#R";
        player.Decide(DigRaidView(1, 1000, 1, mapOverride: marked));
        player.Decide(DigRaidView(2, 1004, 2, mapOverride: marked));
        PlayerObservation room = Observe(3, rooms: [Offer(RoomTypeId.Library)], owned: CoreOwned(), tick: 1008);

        var rectangle = new PlayerAction.TagArea(new TilePos(3, 1), new TilePos(6, 4));
        CampaignPlayer fresh = Player(options => options with { Knowledge = Facts, AttractionTargets = target });
        Assert.Contains(rectangle, fresh.Decide(room).Actions);
        Assert.DoesNotContain(rectangle, player.Decide(room).Actions);
    }

    private static CampaignPlayer DigRaidPlayer()
    {
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with
        {
            Fight = FightMode.HoldHome,
            HomeGuardTiles = 3,
            AssaultParty = 3,
            MaxOutstandingTags = 1,
        });
        return player;
    }

    private static PlayerObservation DigRaidView(
        long revision, int tick, int fallen, int hand = 0, bool marked = true, int raiderPetals = 6,
        int workers = 0, bool raiderVisible = true, bool unrelatedDown = false, string[]? mapOverride = null)
    {
        string[] map = [.. mapOverride ?? MarkedRaidMap];
        if (!marked)
        {
            map[2] = map[2].Replace('x', '#');
        }

        var raider = new PlayerVisibleThing(Handle(0, revision), PlayerThingKind.Creature, new TilePos(10, 2),
            Heroes, PlayerThingActions.None, new CreatureTypeId(18)) { Level = 3, Petals = raiderPetals };
        List<PlayerVisibleThing> things = raiderVisible ? [raider] : [];
        if (unrelatedDown)
        {
            things.Add(new PlayerVisibleThing(Handle(15, revision), PlayerThingKind.Creature, raider.Tile,
                Heroes, PlayerThingActions.None, new CreatureTypeId(25)) { Level = 3, Petals = 1 });
        }
        List<PlayerCreatureSummary> fighters = [];
        for (int i = 0; i < fallen; i++)
        {
            things.Add(new PlayerVisibleThing(Handle(8 + i, revision), PlayerThingKind.Creature, new TilePos(8 + i, 2),
                Me, PlayerThingActions.None, Imp) { Level = 1, Petals = 1 });
        }
        for (int i = 0; i < workers; i++)
        {
            var worker = new PlayerVisibleThing(Handle(11 + i, revision), PlayerThingKind.Creature, new TilePos(8 + i, 1),
                Me, PlayerThingActions.PickUp, Imp) { Level = 1, Petals = 6 };
            things.Add(worker);
            fighters.Add(new PlayerCreatureSummary(Imp, worker.Tile, false, worker.Handle, worker.Level, worker.Petals));
        }
        if (hand == 0)
        {
            for (int i = 0; i < 3; i++)
            {
                var ready = new PlayerVisibleThing(Handle(i + 1, revision), PlayerThingKind.Creature, new TilePos(1, 1 + i),
                    Me, PlayerThingActions.PickUp, Goblin) { Level = 3, Petals = 6 };
                things.Add(ready);
                fighters.Add(new PlayerCreatureSummary(Goblin, ready.Tile, false, ready.Handle, ready.Level, ready.Petals));
            }
        }

        return Observe(revision, map, rooms: [], things: things, creatures: fighters, hand: hand, tick: tick);
    }
}
