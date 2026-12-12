// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;
using Xunit;

namespace DK2.AI.Tests.Players;

/// <summary>The owner's Level 4 win (2026-12-09): with nothing in view to go for, the ready army's dungeon tunnels toward the
/// unseen enemy (R104), and a trap the party can land beside is fought before a nearer one across the moat.</summary>
public sealed partial class CampaignPlayerTests
{
    [Fact]
    public void AReadyClosedDungeonTunnelsTowardTheFogBesideEnemyGround()
    {
        string[] map =
        [
            "????????????",
            "??????????e?",
            "????????????",
            "????????????",
            "############",
            "#....H.....#",
            "RRRRRRRRRRRR",
        ];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], PlanGoldRoutes = false, TakeRooms = [] });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], creatures: OneFighter, gold: 20_000, tick: 100));

        Assert.Contains(decision.Thoughts, thought => thought.Routine == "explore");
        PlayerAction.TagArea mark = Assert.Single(decision.Actions.OfType<PlayerAction.TagArea>());
        // The rock under the fog beside the enemy's floor at (10,1), not under the fog's middle near x 5.
        Assert.Equal(4, mark.From.Y);
        Assert.InRange(mark.From.X, 9, 11);
    }

    private static readonly PlayerCreatureSummary[] OneFighter = [new PlayerCreatureSummary(Goblin, new TilePos(3, 5), false, null, Level: 2, Petals: 6)];

    [Fact]
    public void ADungeonWithoutAFighterDoesNotGoLooking()
    {
        string[] map =
        [
            "????????????",
            "????????????",
            "????????????",
            "????????????",
            "############",
            "#....H.....#",
            "RRRRRRRRRRRR",
        ];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], PlanGoldRoutes = false, TakeRooms = [] });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], gold: 20_000, tick: 100));

        Assert.DoesNotContain(decision.Thoughts, thought => thought.Routine == "explore");
        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.TagArea tag && tag.From.Y == 4);
    }

    [Fact]
    public void TheTrapAssaultGoesForATrapItCanLandBesideBeforeANearerOneAcrossTheMoat()
    {
        string[] map =
        [
            "RRRRRRRRRRRR",
            "R..........R",
            "R.H........R",
            "Rwwwwwwwww.R",
            "Rwwwwwwwww#R",
            "Rwwwwwwwww#R",
            "R##########R",
            "RRRRRRRRRRRR",
        ];
        // Both cover own floor; the one at (3,6) is nearer the Heart but four tiles of water from any own floor.
        var acrossTheMoat = new PlayerVisibleTrap(new TilePos(3, 6), 14, Heroes, ReachTiles: 4);
        var besideTheTunnel = new PlayerVisibleTrap(new TilePos(10, 4), 14, Heroes, ReachTiles: 3);
        PlayerVisibleThing[] four = [Creature(0, 4, 1, Goblin), Creature(1, 5, 1, Goblin), Creature(2, 6, 1, Goblin), Creature(3, 7, 1, Goblin)];
        PlayerCreatureSummary[] fit = [.. four.Select(t => new PlayerCreatureSummary(Goblin, t.Tile, false, t.Handle, Level: 2, Petals: 6,
            Mood: PlayerCreatureMood.Happy))];

        PlayerDecision lift = Player().Decide(Observe(map: map, things: four, creatures: fit, gold: 0, enemyTraps: [acrossTheMoat, besideTheTunnel]));

        Assert.Equal(4, lift.Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.StartsWith("lift 4 fighters against the 14 trap at (10,4)", lift.Thoughts.Single(t => t.Routine == "assault").Note);
    }

    [Fact]
    public void ADoorNeverLeansOnGoldOrOnATileMarkedForDigging()
    {
        var site = new TilePos(1, 1);
        Assert.True(PlayerTrapRoutines.DoorSiteSound(Map("RRR", "R.R", "R.R"), site));
        Assert.False(PlayerTrapRoutines.DoorSiteSound(Map("R$R", "R.R", "R.R"), site));   // a gold seam above
        Assert.False(PlayerTrapRoutines.DoorSiteSound(Map("RRR", "x.R", "R.R"), site));   // rock marked for digging beside
        Assert.False(PlayerTrapRoutines.DoorSiteSound(Map("RRR", "R.R", "RSR"), site));   // marked gold below
        Assert.True(PlayerTrapRoutines.DoorSiteSound(Map("$RR", "R.R", "R.R"), site));    // a diagonal seam is no wall of it
    }

    [Fact]
    public void ACorridorChokePointIsLeftForTheDoorWhileOneIsWanted()
    {
        string[] map = [.. HeroCorridor];
        map[1] = "R...HHH.....k.hhR";
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], PlanGoldRoutes = false, TakeRooms = [] });

        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], workshop: [SentryTrap, WoodenDoor], gold: 20_000, tick: 1000));

        Assert.DoesNotContain(decision.Actions, action => action is PlayerAction.PlaceTrap);
        Assert.Single(decision.Actions.OfType<PlayerAction.PlaceDoor>());

        // With no door offered the choke point is the trap's.
        CampaignPlayer trapsOnly = ClosedPlayer();
        trapsOnly.Apply(trapsOnly.Strategy with { Rooms = [], PlanGoldRoutes = false, TakeRooms = [] });
        PlayerDecision control = trapsOnly.Decide(Observe(map: map, rooms: [], workshop: [SentryTrap], gold: 20_000, tick: 1000));
        Assert.Single(control.Actions.OfType<PlayerAction.PlaceTrap>());
    }

    [Fact]
    public void WithGoldLowTheClosedDungeonTunnelsThenBridgesToAFieldAcrossTheWater()
    {
        // R105: the gold at (8,1) is across water from the Portal's floor; fog round it makes it worth the crossing.
        string[] tunnel =
        [
            "RRRRRR????",
            "RHU..#ww$?",
            "RRRRRR????",
        ];
        PlayerRoomOffer[] bridge = [new PlayerRoomOffer(RoomTypeId.WoodenBridge, new GoldAmount(20), true)];
        CampaignPlayer player = ClosedPlayer();
        player.Apply(player.Strategy with { Rooms = [], PlanGoldRoutes = true, TakeRooms = [] });

        PlayerRoomSummary[] portal = [new PlayerRoomSummary(RoomTypeId.DungeonHeart, 1), new PlayerRoomSummary(RoomTypeId.Portal, 1)];
        PlayerDecision dig = player.Decide(Observe(map: tunnel, rooms: bridge, owned: portal, gold: 500, tick: 100));

        Assert.True(dig.Actions.Contains(new PlayerAction.TagArea(new TilePos(5, 1), new TilePos(5, 1))), string.Join(" | ", dig.Thoughts.Select(t => t.Routine + ": " + t.Note)));

        string[] shore = [.. tunnel];
        shore[1] = "RHU...ww$?";
        PlayerCreatureSummary[] four = [.. Enumerable.Range(1, 4).Select(i => new PlayerCreatureSummary(Goblin, new TilePos(1, 1), false, null, Level: 2, Petals: 6))];
        PlayerDecision lay = player.Decide(Observe(2, map: shore, rooms: bridge, owned: portal, creatures: four, gold: 500, tick: 200));

        PlayerAction.BuildRoom span = Assert.Single(lay.Actions.OfType<PlayerAction.BuildRoom>());
        Assert.Equal((RoomTypeId.WoodenBridge, new TilePos(6, 1)), (span.Room, span.From));
    }
}
