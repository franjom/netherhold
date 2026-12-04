// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>The reach routine: the way to the room to take, done by hand as the owner did on Level 6b (three Goblins on the
/// door at the end of the way, an Imp on the last own tile to see and claim past it).</summary>
public partial class CampaignPlayerTests
{
    /// <summary>The dungeon with row 3 running east as own floor to (17,3); past it, (18,3) as <paramref name="past"/> and
    /// the room to take beyond at (20,3).</summary>
    private static string[] EastCorridor(char past)
    {
        return [.. Dungeon.Select((row, y) => y == 3 ? row[..9] + "." + "........" + past + "#R" : row[..^1] + "RRRRRRRRRRR")];
    }

    private static readonly TilePos RoomToTake = new TilePos(20, 3);

    private static CampaignPlayer Reaching()
    {
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { TakeAt = [RoomToTake], DoorArmy = 15 });
        return player;
    }

    [Fact]
    public void ADoorAtTheEndOfTheWayGetsTheThreeLeastFightersDroppedBesideItWhateverTheArmy()
    {
        string[] map = EastCorridor('#');
        var door = new PlayerVisibleDoor(new TilePos(18, 3), 1, Heroes, Locked: true);
        PlayerVisibleThing[] five = [.. Enumerable.Range(0, 5).Select(i => Creature(i, 3 + i, 5, Goblin) with { Level = 5 - i })];
        CampaignPlayer player = Reaching();
        PlayerDecision lift = player.Decide(Observe(map: map, things: five, creatures: Fit(five), doors: [door], gold: 0, tick: 100));
        // Levels 1, 2 and 3 (ordinals 4, 3, 2) go; five non-workers are well short of the 15 the door assault waits for.
        Assert.Equal([Handle(4), Handle(3), Handle(2)], lift.Actions.OfType<PlayerAction.PickUp>().Select(p => p.Thing));
        Assert.Equal("lift 3 fighters to break the enemy door at (18,3) on the way to (20,3) (drop at (17,3))",
            lift.Thoughts.Single(t => t.Routine == "reach").Note);
        PlayerDecision drop = player.Decide(Observe(2, map: map, doors: [door], hand: 3, gold: 0, tick: 104));
        Assert.Equal(3, drop.Actions.Count(a => a is PlayerAction.DropAt { Tile: { X: 17, Y: 3 } }));

        // Two fit fighters are not a party: nothing goes.
        PlayerDecision few = Reaching().Decide(Observe(map: map, things: five[..2], creatures: Fit(five[..2]), doors: [door], gold: 0, tick: 100));
        Assert.DoesNotContain(few.Actions, a => a is PlayerAction.PickUp);
        Assert.Contains("2 fit fighters free, 3 wanted", few.Thoughts.Single(t => t.Routine == "reach").Note);
    }

    [Fact]
    public void UnseenGroundPastTheLastOwnTileGetsAnImpDroppedThereUnlessOneIsNearAlready()
    {
        string[] map = [.. EastCorridor('?').Select(row => row.Replace('$', '#'))];
        PlayerVisibleThing farImp = Creature(0, 3, 5, Imp);
        CampaignPlayer player = Reaching();
        PlayerDecision lift = player.Decide(Observe(map: map, things: [farImp], gold: 0, tick: 100));
        Assert.Equal([new PlayerAction.PickUp(Handle(0))], lift.Actions.Where(a => a is PlayerAction.PickUp));
        Assert.StartsWith("lift the Imp at (3,5) to the edge at (17,3)", lift.Thoughts.Single(t => t.Routine == "reach").Note);
        Assert.Contains(new PlayerAction.DropAt(new TilePos(17, 3)), player.Decide(Observe(2, map: map, hand: 1, gold: 0, tick: 104)).Actions);
        // Not again at once for the same edge.
        Assert.DoesNotContain(player.Decide(Observe(3, map: map, things: [farImp], gold: 0, tick: 120)).Actions, a => a is PlayerAction.PickUp);

        // An Imp within two tiles of the edge already sees and claims there.
        PlayerVisibleThing nearImp = Creature(0, 16, 3, Imp);
        Assert.DoesNotContain(Reaching().Decide(Observe(map: map, things: [nearImp, Creature(1, 3, 5, Imp)], gold: 0, tick: 100)).Actions,
            a => a is PlayerAction.PickUp);
    }

    [Fact]
    public void OnlyAPlaceThePlaybookNamesIsReachedForAndNothingGoesPastRockOrIntoAFight()
    {
        // A room taken by type (TakeRooms) is the dig planner's: no Imp goes for it (Level 6a slowed with one).
        string[] fog = [.. EastCorridor('?').Select(row => row.Replace('$', '#'))];
        PlayerVisibleThing imp = Creature(0, 3, 5, Imp);
        CampaignPlayer byType = Player();
        byType.Apply(byType.Strategy with { TakeAt = [], TakeRooms = [RoomTypeId.Prison] });
        string[] prison = [.. fog];
        prison[3] = prison[3][..20] + "p";   // a hero Prison tile at (20,3)
        Assert.DoesNotContain(byType.Decide(Observe(map: prison, things: [imp], gold: 0, tick: 100)).Actions, a => a is PlayerAction.PickUp);

        // Rock past the last own tile: nothing to see or claim there.
        string[] rock = [.. EastCorridor('#').Select(row => row.Replace('$', '#'))];
        Assert.DoesNotContain(Reaching().Decide(Observe(map: rock, things: [imp], gold: 0, tick: 100)).Actions,
            a => a is PlayerAction.PickUp);

        // An enemy beside the edge: no Imp is dropped into the fight.
        PlayerVisibleThing hero = Creature(9, 18, 4, Goblin, Heroes);
        Assert.DoesNotContain(Reaching().Decide(Observe(map: fog, things: [imp, hero], gold: 0, tick: 100)).Actions,
            a => a is PlayerAction.PickUp);
    }

    [Fact]
    public void WhileADoorPartyHasItsTimeNoImpGoesDownAmongItAndNoSecondPartyIsSent()
    {
        string[] map = [.. EastCorridor('#').Select(row => row.Replace('$', '#'))];
        var door = new PlayerVisibleDoor(new TilePos(18, 3), 1, Heroes, Locked: true);
        PlayerVisibleThing[] three = [.. Enumerable.Range(0, 3).Select(i => Creature(i, 3 + i, 5, Goblin) with { Level = 1 })];
        CampaignPlayer player = Reaching();
        Assert.Equal(3, player.Decide(Observe(map: map, things: three, creatures: Fit(three), doors: [door], gold: 0, tick: 100))
            .Actions.Count(a => a is PlayerAction.PickUp));
        player.Decide(Observe(2, map: map, doors: [door], hand: 3, gold: 0, tick: 104));
        // The door stands with the party at it, and an Imp is free far off: neither another party nor the Imp goes.
        PlayerVisibleThing[] later = [.. three.Select((t, i) => Creature(i, 17, 2 + i % 2, Goblin) with { Level = 1 }), Creature(5, 3, 5, Imp)];
        Assert.DoesNotContain(player.Decide(Observe(3, map: map, things: later, creatures: Fit(later[..3]), doors: [door], gold: 0, tick: 200)).Actions,
            a => a is PlayerAction.PickUp);
    }

    [Fact]
    public void TheDoorArmyWaitLeavesTheTrapAssaultAlone()
    {
        // A Sentry at (5,9), in the seam, reaches the own floor at (5,8): four fighters go, far short of an army of 15.
        var trap = new PlayerVisibleTrap(new TilePos(5, 9), 14, Heroes, ReachTiles: 3);
        PlayerVisibleThing[] four = [.. new[] { 2, 3, 4, 6 }.Select((x, i) => Creature(i, x, 2, Goblin) with { Level = 2 })];
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { DoorArmy = 15 });
        PlayerDecision d = player.Decide(Observe(things: four, creatures: Fit(four), gold: 0, enemyTraps: [trap]));
        Assert.True(d.Actions.OfType<PlayerAction.PickUp>().Count() == 4, string.Join(" | ", d.Thoughts.Select(t => t.Routine + ": " + t.Note)));
    }
}
