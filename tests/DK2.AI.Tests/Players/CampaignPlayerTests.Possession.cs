// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>The door breaker (PlayerStrategy.PossessDoors): the strongest fit fighter near an enemy door a party has not
/// broken is possessed, walked up to it, strikes it, and leaves.</summary>
public partial class CampaignPlayerTests
{
    private static readonly PlayerSpellOffer PossessionOffer = new PlayerSpellOffer(2, "Possession", new ManaAmount(500), Affordable: true, OnCreature: true);

    /// <summary>The door at (9,3) in the east wall, own floor (8,3) beside it, and the objective (9,0) beyond.</summary>
    private static readonly PlayerVisibleDoor EastDoor = new PlayerVisibleDoor(new TilePos(9, 3), 1, Heroes, Locked: true);

    private static PlayerPossession Possessing(TilePos at, bool settled = true, int health = 800)
    {
        return new PlayerPossession(1, Goblin, 3, at, at.X * 4096 + 2048, at.Y * 4096 + 2048, 0, health, 1000, new GoldAmount(0), settled, true, 100);
    }

    private static PlayerCreatureSummary[] Fit(IEnumerable<PlayerVisibleThing> things)
    {
        return [.. things.Select(t => new PlayerCreatureSummary(Goblin, t.Tile, false, t.Handle, Level: t.Level, Petals: 6, Mood: PlayerCreatureMood.Happy))];
    }

    /// <summary>A player that has sent a party at <see cref="EastDoor"/> at tick 100, with the door breaker on or off.</summary>
    private static CampaignPlayer SentAtTheDoor(int possessDoors = 1, int manaReserve = 0)
    {
        PlayerVisibleThing[] five = [.. Enumerable.Range(0, 5).Select(i => Creature(i, 2 + i, 6, Goblin) with { Level = 5 - i })];
        CampaignPlayer player = Player();
        player.Apply(player.Strategy with { AttackAt = new TilePos(9, 0), ManaReserve = manaReserve, PossessDoors = possessDoors });
        Assert.Contains(player.Decide(Observe(things: five, creatures: Fit(five), doors: [EastDoor], gold: 0, tick: 100)).Actions,
            a => a is PlayerAction.PickUp);
        return player;
    }

    /// <summary>The party landed beside the door; the strongest of it (level 4) at (7,4).</summary>
    private static readonly PlayerVisibleThing[] AtTheDoor = [Creature(1, 8, 2, Goblin) with { Level = 1 }, Creature(2, 7, 4, Goblin) with { Level = 4 },
        Creature(3, 8, 4, Goblin) with { Level = 2 }];

    private static PlayerObservation AtTheDoorAt(long revision, long tick, int mana = 5000, IReadOnlyList<PlayerVisibleThing>? more = null,
        IReadOnlyList<PlayerCreatureSummary>? flowers = null)
    {
        return Observe(revision, things: [.. AtTheDoor, .. more ?? []], creatures: flowers ?? Fit(AtTheDoor), doors: [EastDoor], gold: 0, tick: tick,
            spells: [PossessionOffer], mana: mana);
    }

    [Fact]
    public void ADoorAPartyHasNotBrokenGetsTheStrongestFitFighterPossessedWhoWalksUpStrikesAndLeaves()
    {
        CampaignPlayer player = SentAtTheDoor();
        // Too soon: the party is given its time.
        Assert.DoesNotContain(player.Decide(AtTheDoorAt(2, 140)).Actions, a => a is PlayerAction.CastSpell);
        PlayerDecision cast = player.Decide(AtTheDoorAt(3, 164));
        Assert.Contains(new PlayerAction.CastSpell(2, Target: Handle(2)), cast.Actions);
        Assert.Contains("to break the enemy door at (9,3)", cast.Thoughts.Single(t => t.Routine == "possess").Note);

        // The fly-in: nothing but waiting.
        Assert.Empty(player.Decide(Observe(4, doors: [EastDoor], gold: 0, tick: 168, possession: Possessing(new TilePos(7, 4), settled: false))).Actions);
        // Settled at (7,4): walk to (8,3), the tile beside the door nearest it; the steer is held, not sent again.
        PlayerDecision walk = player.Decide(Observe(5, doors: [EastDoor], gold: 0, tick: 200, possession: Possessing(new TilePos(7, 4))));
        Assert.Equal([new PlayerAction.PossessedSteer(new TilePos(8, 3))], walk.Actions);
        Assert.Empty(player.Decide(Observe(6, doors: [EastDoor], gold: 0, tick: 202, possession: Possessing(new TilePos(7, 3)))).Actions);
        // Beside the door: strike it, and again only after the strike has had its time.
        Assert.Equal([new PlayerAction.PossessedAttack(new TilePos(9, 3))],
            player.Decide(Observe(7, doors: [EastDoor], gold: 0, tick: 210, possession: Possessing(new TilePos(8, 3)))).Actions);
        Assert.Empty(player.Decide(Observe(8, doors: [EastDoor], gold: 0, tick: 212, possession: Possessing(new TilePos(8, 3)))).Actions);
        Assert.Equal([new PlayerAction.PossessedAttack(new TilePos(9, 3))],
            player.Decide(Observe(9, doors: [EastDoor], gold: 0, tick: 218, possession: Possessing(new TilePos(8, 3)))).Actions);
        // The door is gone: leave.
        PlayerDecision leave = player.Decide(Observe(10, gold: 0, tick: 240, possession: Possessing(new TilePos(8, 3))));
        Assert.Equal([new PlayerAction.LeavePossession()], leave.Actions);
        Assert.Contains("the enemy door at (9,3) is gone", leave.Thoughts.Single(t => t.Routine == "possess").Note);
    }

    [Fact]
    public void NoFighterIsPossessedWithTheBreakerOffBelowTheManaReserveWithEnemiesNearTheDoorOrNoneFit()
    {
        Assert.DoesNotContain(SentAtTheDoor(possessDoors: 0).Decide(AtTheDoorAt(2, 164)).Actions, a => a is PlayerAction.CastSpell);

        PlayerDecision poor = SentAtTheDoor(manaReserve: 15000).Decide(AtTheDoorAt(2, 164, mana: 5000));
        Assert.DoesNotContain(poor.Actions, a => a is PlayerAction.CastSpell);
        Assert.Contains("below the reserve 15000", poor.Thoughts.Single(t => t.Routine == "possess").Note);

        // A hero behind a door far from home, in view (Level 6a seed 2: a door broken with them behind it let them in). The
        // dungeon is widened east so the hero is near the door at (19,3) but more than the near distance (8) from home (5,5).
        // Row 3 runs on east as own floor to (18,3); the door stands in the rock at (19,3).
        string[] wide = [.. Dungeon.Select((row, y) => y == 3 ? row[..9] + "." + "........." + "#R" : row[..^1] + "RRRRRRRRRRR")];
        var far = new PlayerVisibleDoor(new TilePos(19, 3), 1, Heroes, Locked: true);
        PlayerVisibleThing[] five = [.. Enumerable.Range(0, 5).Select(i => Creature(i, 12 + i, 3, Goblin) with { Level = 5 - i })];
        CampaignPlayer wary = Player();
        wary.Apply(wary.Strategy with { AttackAt = new TilePos(20, 9), ManaReserve = 0, PossessDoors = 1 });
        Assert.Contains(wary.Decide(Observe(map: wide, things: five, creatures: Fit(five), doors: [far], gold: 0, tick: 100)).Actions,
            a => a is PlayerAction.PickUp);
        PlayerVisibleThing[] there = [Creature(1, 18, 3, Goblin) with { Level = 3 }, Creature(9, 20, 2, Goblin, Heroes)];
        PlayerDecision guarded = wary.Decide(Observe(2, map: wide, things: there, creatures: Fit(there[..1]), doors: [far], gold: 0, tick: 164,
            spells: [PossessionOffer], mana: 5000));
        Assert.DoesNotContain(guarded.Actions, a => a is PlayerAction.CastSpell);
        Assert.Contains("enemies are near it", guarded.Thoughts.Single(t => t.Routine == "possess").Note);

        // Flowers showing four petals: none fit to go.
        PlayerCreatureSummary[] tired = [.. Fit(AtTheDoor).Select(c => c with { Petals = 4 })];
        Assert.DoesNotContain(SentAtTheDoor().Decide(AtTheDoorAt(2, 164, flowers: tired)).Actions, a => a is PlayerAction.CastSpell);
    }

    [Fact]
    public void APossessedCreatureLeavesWhenHurtWhenEnemiesComeNearOrWhenItsTimeIsUpAndAnUnplannedPossessionAtOnce()
    {
        Assert.Equal([new PlayerAction.LeavePossession()], Player().Decide(Observe(possession: Possessing(new TilePos(3, 3)))).Actions);

        CampaignPlayer Cast()
        {
            CampaignPlayer player = SentAtTheDoor();
            Assert.Contains(player.Decide(AtTheDoorAt(2, 164)).Actions, a => a is PlayerAction.CastSpell);
            return player;
        }
        PlayerDecision hurt = Cast().Decide(Observe(3, doors: [EastDoor], gold: 0, tick: 200, possession: Possessing(new TilePos(8, 3), health: 400)));
        Assert.Equal([new PlayerAction.LeavePossession()], hurt.Actions);
        Assert.Contains("is hurt", hurt.Thoughts.Single(t => t.Routine == "possess").Note);

        PlayerDecision raid = Cast().Decide(Observe(3, things: [Creature(9, 9, 4, Goblin, Heroes)], doors: [EastDoor], gold: 0, tick: 200,
            possession: Possessing(new TilePos(8, 3))));
        Assert.Equal([new PlayerAction.LeavePossession()], raid.Actions);
        Assert.Contains("near", raid.Thoughts.Single(t => t.Routine == "possess").Note);

        PlayerDecision late = Cast().Decide(Observe(3, doors: [EastDoor], gold: 0, tick: 164 + 240, possession: Possessing(new TilePos(8, 3))));
        Assert.Equal([new PlayerAction.LeavePossession()], late.Actions);
        Assert.Contains("240 ticks", late.Thoughts.Single(t => t.Routine == "possess").Note);
    }
}
