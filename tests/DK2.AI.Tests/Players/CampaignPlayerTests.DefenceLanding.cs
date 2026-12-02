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
    private static readonly PlayerRoomSummary[] CareRooms =
    [
        new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1),
        new PlayerRoomSummary(RoomTypeId.Lair, 1),
        new PlayerRoomSummary(RoomTypeId.Hatchery, 1),
        new PlayerRoomSummary(RoomTypeId.Library, 1),
    ];

    [Fact]
    public void DefenceDoesNotLiftWhenEveryOwnLandingIsExposed()
    {
        string[] boxed = ["RRRRRR", "R...RR", "R.H.RR", "R...RR", "RRRRRR"];
        CampaignPlayer player = Player(options => options with { EngagedTiles = 0 });
        PlayerVisibleThing raider = Raider(0, new TilePos(2, 1));
        PlayerVisibleThing fighter = Defender(1, new TilePos(1, 3));

        PlayerDecision decision = player.Decide(Observe(1, map: boxed, rooms: [], gold: 0, things: [raider, fighter]));

        Assert.Empty(decision.Actions.OfType<PlayerAction.PickUp>());
    }

    [Fact]
    public void DefencePartyLandsTogetherOutsideTheThreatsItSeesAtDropTime()
    {
        CampaignPlayer player = Player();
        PlayerVisibleThing[] defenders =
        [
            Defender(3, new TilePos(1, 1)), Defender(4, new TilePos(3, 1)),
            Defender(5, new TilePos(1, 3)), Defender(6, new TilePos(3, 3)),
        ];
        PlayerDecision lift = player.Decide(Observe(1, map: DefenceMap, rooms: [], gold: 0,
            things: [Raider(0, new TilePos(12, 4)), Raider(1, new TilePos(13, 4)), Raider(2, new TilePos(14, 4)), .. defenders],
            creatures: [.. defenders.Select(fighter => Flower(fighter, 6))]));
        Assert.Equal(defenders.Length, lift.Actions.OfType<PlayerAction.PickUp>().Count());

        PlayerVisibleThing[] advanced =
        [
            Raider(0, new TilePos(8, 4)), Raider(1, new TilePos(9, 4)), Raider(2, new TilePos(10, 4)),
        ];
        var trap = new PlayerVisibleTrap(new TilePos(5, 4), 14, Heroes, ReachTiles: 1);
        PlayerDecision release = player.Decide(Observe(2, map: DefenceMap, hand: defenders.Length, rooms: [], gold: 0,
            things: advanced, enemyTraps: [trap]));
        PlayerAction.DropAt[] drops = [.. release.Actions.OfType<PlayerAction.DropAt>()];

        Assert.Equal(defenders.Length, drops.Length);
        TilePos landing = drops[0].Tile;
        Assert.All(drops, drop => Assert.Equal(landing, drop.Tile));
        Assert.False(PlayerActionRoutines.ThreatNear(Observe(2, map: DefenceMap, things: advanced), landing, 2));
        Assert.True(PlayerActionRoutines.DistanceSquared(landing, trap.Tile) > 2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void TheHungryFighterLeavingAWorkroomIsTakenToFood(int roadHoldParty)
    {
        string[] map = [.. Dungeon];
        map[2] = "R#.AL....#R";
        map[8] = "R#......B#R";
        PlayerVisibleThing fighter = Creature(0, 8, 8, Goblin);
        var flower = new PlayerCreatureSummary(Goblin, fighter.Tile, false, fighter.Handle, Level: 3, Petals: 6,
            Mood: PlayerCreatureMood.Unhappy, Hungry: true);
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { RoadHoldParty = roadHoldParty });
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: [], owned: CareRooms, things: [fighter], creatures: [flower], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(fighter.Handle), lift.Actions);

        PlayerDecision release = player.Decide(Observe(2, map: map, rooms: [], owned: CareRooms, hand: 1, tick: 104));

        Assert.Contains(new PlayerAction.DropAt(new TilePos(3, 2)), release.Actions);
    }

    [Fact]
    public void TheCareDropRechecksEnemyReachBeforeReleasingTheFighter()
    {
        string[] map = [.. Dungeon];
        map[2] = "R#.AL....#R";
        map[8] = "R#......B#R";
        PlayerVisibleThing fighter = Creature(0, 8, 8, Goblin);
        var flower = new PlayerCreatureSummary(Goblin, fighter.Tile, false, fighter.Handle, Level: 3, Petals: 6,
            Mood: PlayerCreatureMood.Unhappy, Hungry: true);
        CampaignPlayer player = Player();
        PlayerDecision lift = player.Decide(Observe(map: map, rooms: [], owned: CareRooms, things: [fighter], creatures: [flower], tick: 100));
        Assert.Contains(new PlayerAction.PickUp(fighter.Handle), lift.Actions);

        PlayerObservation threatened = Observe(2, map: map, rooms: [], owned: CareRooms, hand: 1, tick: 104,
            things: [EnemyLord(2, new TilePos(3, 3))]);
        PlayerDecision release = player.Decide(threatened);

        TilePos landing = Assert.Single(release.Actions.OfType<PlayerAction.DropAt>()).Tile;
        Assert.False(PlayerActionRoutines.ThreatNear(threatened, landing, 2));
    }

}
