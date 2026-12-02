// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>The first attack uses a party that meets the minimum, with a qualified fearless group preferred.</summary>
public partial class CampaignPlayerTests
{
    private static readonly CreatureTypeId Skeleton = new CreatureTypeId(9);
    private static readonly TilePos Objective = new TilePos(9, 1);
    private static readonly CreatureTypeId Lord = new CreatureTypeId(29);

    /// <summary>Fit fighters of <paramref name="types"/> along rows 7 and 8, each seen and in the creature panel at level 3.</summary>
    private static (PlayerVisibleThing[] Things, PlayerCreatureSummary[] Creatures) Army(params CreatureTypeId[] types)
    {
        return ArmyAt(1, types);
    }

    private static (PlayerVisibleThing[] Things, PlayerCreatureSummary[] Creatures) ArmyAt(long revision, params CreatureTypeId[] types)
    {
        var things = new PlayerVisibleThing[types.Length];
        var creatures = new PlayerCreatureSummary[types.Length];
        for (int i = 0; i < types.Length; i++)
        {
            var at = new TilePos(2 + i % 4, 7 + i / 4);
            things[i] = new PlayerVisibleThing(Handle(10 + i, revision), PlayerThingKind.Creature, at, Me, PlayerThingActions.PickUp, types[i]);
            creatures[i] = new PlayerCreatureSummary(types[i], at, false, Handle(10 + i, revision), Level: 3, Petals: 6);
        }
        return (things, creatures);
    }

    private static CampaignPlayer Attacker(int party = 4)
    {
        return new CampaignPlayer(new CampaignPlayerOptions(Run, Me, [Imp]) { Fearless = [Skeleton] })
            .Also(p => p.Apply(p.Strategy with { AttackAt = Objective, AttackParty = party, CreateImps = 0 }));
    }

    private static PlayerDecision Attack(CampaignPlayer player, int gold = 50_000, int wageBill = 0, params CreatureTypeId[] types)
    {
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(types);
        return player.Decide(Observe(map: Dungeon, rooms: [], gold: gold, wageBill: wageBill, things: things, creatures: creatures));
    }

    private static string AttackNote(PlayerDecision decision)
    {
        return decision.Thoughts.Single(t => t.Routine == "hand").Note;
    }

    [Fact]
    public void ASmallFearlessGroupFightsWithTheRestOfTheParty()
    {
        PlayerDecision waiting = Attack(Attacker(party: 4), types: [Goblin, Goblin, Skeleton]);
        Assert.Empty(waiting.Actions.OfType<PlayerAction.PickUp>());

        PlayerDecision ready = Attack(Attacker(party: 4), types: [Goblin, Goblin, Skeleton, Goblin]);
        Assert.Equal(4, ready.Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.Contains(new PlayerAction.PickUp(Handle(12)), ready.Actions);
        Assert.Contains("the army is ready", AttackNote(ready));
    }

    [Fact]
    public void ShortGoldCannotWaiveTheFirstPartySize()
    {
        // A bill of 5000: 12000 covers fewer than three paydays.
        PlayerDecision poor = Attack(Attacker(party: 10), gold: 12_000, wageBill: 5_000, types: [Goblin, Goblin, Goblin, Goblin]);
        Assert.Empty(poor.Actions.OfType<PlayerAction.PickUp>());
        Assert.Empty(Attack(Attacker(party: 10), gold: 16_000, wageBill: 5_000, types: [Goblin, Goblin, Goblin, Goblin])
            .Actions.OfType<PlayerAction.PickUp>());
    }
    [Fact]
    public void TheFirstPartyCannotBorrowLevelsFromFightersItCannotLift()
    {
        CampaignPlayer player = Attacker();
        player.Apply(player.Strategy with { AttackLevels = 15 });
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin, Goblin);
        things[4] = new PlayerVisibleThing(Handle(14), PlayerThingKind.Creature, things[4].Tile, Me, PlayerThingActions.None, Goblin);
        Assert.Empty(player.Decide(Observe(map: Dungeon, rooms: [], things: things, creatures: creatures)).Actions.OfType<PlayerAction.PickUp>());
    }

    [Fact]
    public void AFollowUpAttackGathersTheWholeFitGroupBeforeDropping()
    {
        CampaignPlayer player = Attacker();
        player.Apply(player.Strategy with { AttackAt = new TilePos(5, 5), AttackThen = [Objective] });
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Skeleton, Skeleton, Skeleton, Skeleton, Goblin);
        PlayerDecision first = player.Decide(Observe(map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 101));
        Assert.Equal(4, first.Actions.OfType<PlayerAction.PickUp>().Count());
        var last = new PlayerVisibleThing(Handle(14, 2), PlayerThingKind.Creature, things[4].Tile, Me, PlayerThingActions.PickUp, Goblin);
        PlayerCreatureSummary available = creatures[4] with { Handle = Handle(14, 2) };
        PlayerDecision gather = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, things: [last], creatures: [available], tick: 105));
        Assert.Contains(new PlayerAction.PickUp(Handle(14, 2)), gather.Actions);
        Assert.Empty(gather.Actions.OfType<PlayerAction.DropAt>());
        PlayerDecision release = player.Decide(Observe(3, map: Dungeon, rooms: [], hand: 5, tick: 109));
        Assert.Equal(4, release.Actions.OfType<PlayerAction.DropAt>().Count());
        Assert.Equal(1, release.AdvanceTicks);
        TilePos target = release.Actions.OfType<PlayerAction.DropAt>().First().Tile;
        PlayerDecision finish = player.Decide(Observe(4, map: Dungeon, rooms: [], hand: 1, tick: 110));
        Assert.Equal(new PlayerAction.DropAt(target), Assert.Single(finish.Actions.OfType<PlayerAction.DropAt>()));
    }

    [Fact]
    public void AFollowUpWaveFollowsTheSeenTargetUntilTheFirstDrop()
    {
        CampaignPlayer player = Pursuer();
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin, Goblin);
        var firstTile = new TilePos(2, 2);
        PlayerDecision lift = player.Decide(Observe(map: Dungeon, rooms: [], things: [.. things, EnemyLord(1, firstTile)], creatures: creatures, tick: 101));
        Assert.Equal(4, lift.Actions.OfType<PlayerAction.PickUp>().Count());

        var last = new PlayerVisibleThing(Handle(14, 2), PlayerThingKind.Creature, things[4].Tile, Me, PlayerThingActions.PickUp, Goblin);
        var nextTile = new TilePos(4, 2);
        PlayerDecision gather = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, things: [last, EnemyLord(2, nextTile)],
            creatures: [creatures[4] with { Handle = Handle(14, 2) }], tick: 105));
        Assert.Contains(new PlayerAction.PickUp(last.Handle), gather.Actions);
        PlayerDecision release = player.Decide(Observe(3, map: Dungeon, rooms: [], hand: 5, things: [EnemyLord(3, nextTile)], tick: 109));
        PlayerAction.DropAt[] drops = [.. release.Actions.OfType<PlayerAction.DropAt>()];
        Assert.Equal(4, drops.Length);
        Assert.All(drops, action => Assert.Equal(nextTile, action.Tile));

        PlayerDecision finish = player.Decide(Observe(4, map: Dungeon, rooms: [], hand: 1, things: [EnemyLord(4, new TilePos(5, 2))], tick: 110));
        Assert.Equal(new PlayerAction.DropAt(nextTile), Assert.Single(finish.Actions.OfType<PlayerAction.DropAt>()));
    }

    [Fact]
    public void ASeenFollowUpTargetGetsReinforcementsBeforeTheNormalCooldown()
    {
        CampaignPlayer player = Pursuer();
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin);
        Assert.Equal(4, player.Decide(Observe(map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 101))
            .Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.Equal(4, player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, tick: 105))
            .Actions.OfType<PlayerAction.DropAt>().Count());
        (things, creatures) = ArmyAt(3, Goblin, Goblin, Goblin, Goblin);
        Assert.Empty(player.Decide(Observe(3, map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 153))
            .Actions.OfType<PlayerAction.PickUp>());
        (things, creatures) = ArmyAt(4, Goblin, Goblin, Goblin, Goblin);
        PlayerDecision pursue = player.Decide(Observe(4, map: Dungeon, rooms: [], things: [.. things, EnemyLord(4, new TilePos(2, 2))],
            creatures: creatures, tick: 157));
        Assert.Equal(4, pursue.Actions.OfType<PlayerAction.PickUp>().Count());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void PursuitUsesTheFitFightersAlreadyAtTheLandingAndRechecksThemBeforeDropping(bool keepSupport, bool seeTarget)
    {
        CampaignPlayer player = Pursuer();
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin);
        Assert.Equal(4, player.Decide(Observe(map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 101))
            .Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.Equal(4, player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, tick: 105))
            .Actions.OfType<PlayerAction.DropAt>().Count());
        player.Decide(Observe(3, map: Dungeon, rooms: [], tick: 153));

        var target = new TilePos(2, 2);
        var ally = new PlayerVisibleThing(Handle(91, 4), PlayerThingKind.Creature, new TilePos(3, 2), Me, PlayerThingActions.PickUp, Skeleton);
        var escort = new PlayerVisibleThing(Handle(92, 4), PlayerThingKind.Creature, new TilePos(2, 1), Heroes, PlayerThingActions.None, Goblin)
            { Level = 10, Petals = 6 };
        var support = new PlayerCreatureSummary(Skeleton, ally.Tile, false, ally.Handle, Level: 10, Petals: 6);
        (things, creatures) = ArmyAt(4, Goblin, Goblin, Goblin, Goblin);
        PlayerDecision lift = player.Decide(Observe(4, map: Dungeon, rooms: [], things: [.. things, ally, EnemyLord(4, target), escort],
            creatures: [.. creatures, support], tick: 157));
        Assert.Equal(4, lift.Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.DoesNotContain(new PlayerAction.PickUp(ally.Handle), lift.Actions);

        var escortAtRelease = new PlayerVisibleThing(Handle(92, 5), escort.Kind, escort.Tile, escort.Owner, escort.Actions, escort.CreatureType)
            { Level = 10, Petals = 6 };
        var allyAtRelease = new PlayerVisibleThing(Handle(91, 5), ally.Kind, ally.Tile, ally.Owner, ally.Actions, ally.CreatureType);
        List<PlayerVisibleThing> visible = keepSupport ? [escortAtRelease, allyAtRelease] : [escortAtRelease];
        if (seeTarget)
        {
            visible.Add(EnemyLord(5, target));
        }
        PlayerDecision release = player.Decide(Observe(5, map: Dungeon, rooms: [], hand: 4, tick: 161,
            things: visible,
            creatures: keepSupport ? [support with { Handle = allyAtRelease.Handle }] : []));

        Assert.Equal(keepSupport ? 4 : 0, release.Actions.OfType<PlayerAction.DropAt>().Count(drop => drop.Tile == target));
    }

    [Fact]
    public void AnUnreachableFollowUpTargetDoesNotDisplaceHomeDefence()
    {
        CampaignPlayer player = Pursuer();
        player.Apply(player.Strategy with { HomeGuardTiles = 8 });
        string[] map = [.. Dungeon, "R#########R", "RheeeeeeeeR", "RRRRRRRRRRR"];
        map[9] = "R#e##$####R";
        var guard = new PlayerVisibleThing(Handle(91), PlayerThingKind.Creature, new TilePos(2, 9), Heroes, PlayerThingActions.None, Goblin)
        {
            Level = 3,
            Petals = 6,
        };
        PlayerDecision decision = player.Decide(Observe(map: map, rooms: [], hand: 1,
            things: [guard, EnemyLord(1, new TilePos(2, 12))], tick: 101));
        Assert.Contains("against the enemy at (2,9)", AttackNote(decision));
    }

    [Fact]
    public void AnAssembledFollowUpWaveDoesNotChaseIntoAStrongerEscort()
    {
        CampaignPlayer player = Pursuer();
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = Army(Goblin, Goblin, Goblin, Goblin);
        PlayerDecision lift = player.Decide(Observe(map: Dungeon, rooms: [], things: [.. things, EnemyLord(1, new TilePos(2, 2))],
            creatures: creatures, tick: 101));
        Assert.Equal(4, lift.Actions.OfType<PlayerAction.PickUp>().Count());

        var nextTile = new TilePos(4, 2);
        var escort = new PlayerVisibleThing(Handle(91, 2), PlayerThingKind.Creature, new TilePos(4, 1), Heroes, PlayerThingActions.None, Goblin)
        {
            Level = 10,
            Petals = 6,
        };
        PlayerDecision release = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, things: [EnemyLord(2, nextTile), escort], tick: 105));
        Assert.DoesNotContain(new PlayerAction.DropAt(nextTile), release.Actions);
        Assert.Contains("near home", AttackNote(release));
    }

    private static CampaignPlayer Pursuer()
    {
        CampaignPlayer player = Attacker();
        player.Apply(player.Strategy with
        {
            AttackAt = new TilePos(5, 5),
            AttackThen = [Objective],
            FollowUpPursuit = Lord,
            Fight = FightMode.HoldHome,
            HomeGuardTiles = 1,
        });
        return player;
    }

    private static PlayerVisibleThing EnemyLord(long revision, TilePos tile)
    {
        return new PlayerVisibleThing(Handle(90, revision), PlayerThingKind.Creature, tile, Heroes, PlayerThingActions.None, Lord) { Level = 4, Petals = 6 };
    }

    [Fact]
    public void AnIncompleteFirstPartyDoesNotDropAtTheObjective()
    {
        CampaignPlayer player = Attacker(party: 5);
        Assert.Equal(4, Attack(player, types: [Goblin, Goblin, Goblin, Goblin, Goblin]).Actions.OfType<PlayerAction.PickUp>().Count());
        PlayerDecision decision = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, tick: 110));
        Assert.DoesNotContain(decision.Actions.OfType<PlayerAction.DropAt>(),
            action => Math.Max(Math.Abs(action.Tile.X - Objective.X), Math.Abs(action.Tile.Y - Objective.Y)) <= 2);
    }
    [Fact]
    public void TheAttackRetriesARefusedFinalDropWithTheAssembledParty()
    {
        CampaignPlayer player = Attacker();
        Assert.Equal(4, Attack(player, types: [Goblin, Goblin, Goblin, Goblin]).Actions.OfType<PlayerAction.PickUp>().Count());
        PlayerDecision refused = player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, tick: 105));
        TilePos blocked = refused.Actions.OfType<PlayerAction.DropAt>().First().Tile;
        PlayerDecision retry = player.Decide(Observe(3, map: Dungeon, rooms: [], hand: 4, tick: 109));
        PlayerAction.DropAt[] drops = [.. retry.Actions.OfType<PlayerAction.DropAt>()];
        Assert.Equal(4, drops.Length);
        Assert.All(drops, action =>
        {
            Assert.NotEqual(blocked, action.Tile);
            Assert.True(Math.Max(Math.Abs(action.Tile.X - Objective.X), Math.Abs(action.Tile.Y - Objective.Y)) <= 2);
        });
    }
    [Fact]
    public void AnIncompleteReinforcementDoesNotSendOneFighter()
    {
        CampaignPlayer player = Attacker();
        Attack(player, types: [Goblin, Goblin, Goblin, Goblin]);
        Assert.Equal(4, player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, tick: 105)).Actions.OfType<PlayerAction.DropAt>().Count());
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = ArmyAt(3, Goblin, Goblin, Goblin, Goblin);
        Assert.Equal(4, player.Decide(Observe(3, map: Dungeon, rooms: [], things: things, creatures: creatures, tick: 505))
            .Actions.OfType<PlayerAction.PickUp>().Count());
        PlayerDecision retry = player.Decide(Observe(4, map: Dungeon, rooms: [], hand: 1, tick: 509));
        Assert.DoesNotContain(retry.Actions.OfType<PlayerAction.DropAt>(),
            action => Math.Max(Math.Abs(action.Tile.X - Objective.X), Math.Abs(action.Tile.Y - Objective.Y)) <= 2);
    }
    [Fact]
    public void ARefusedAttackDivertedToDefenceStillNeedsATrainedFirstWave()
    {
        CampaignPlayer player = Attacker();
        player.Apply(player.Strategy with { AttackLevels = 12 });
        Assert.Equal(4, Attack(player, types: [Goblin, Goblin, Goblin, Goblin]).Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.Equal(4, player.Decide(Observe(2, map: Dungeon, rooms: [], hand: 4, tick: 105)).Actions.OfType<PlayerAction.DropAt>().Count());
        var invader = new PlayerVisibleThing(Handle(0, 3), PlayerThingKind.Creature, new TilePos(5, 6), Heroes,
            PlayerThingActions.None, Goblin) { Level = 3, Petals = 6 };
        PlayerDecision defence = player.Decide(Observe(3, map: Dungeon, rooms: [], things: [invader], hand: 4, tick: 109));
        Assert.Single(defence.Actions.OfType<PlayerAction.DropAt>());
        (PlayerVisibleThing[] things, PlayerCreatureSummary[] creatures) = ArmyAt(4, Goblin, Goblin, Goblin, Goblin);
        PlayerCreatureSummary[] recruits = [.. creatures.Select(creature => creature with { Level = 1 })];
        PlayerDecision regroup = player.Decide(Observe(4, map: Dungeon, rooms: [], things: things, creatures: recruits, tick: 509));
        Assert.Empty(regroup.Actions.OfType<PlayerAction.PickUp>());
    }

    [Fact]
    public void NoObjectiveNoAttack()
    {
        CampaignPlayer none = new CampaignPlayer(new CampaignPlayerOptions(Run, Me, [Imp])).Also(p => p.Apply(p.Strategy with { CreateImps = 0 }));
        Assert.Empty(Attack(none, types: [Goblin, Goblin, Goblin, Goblin, Goblin]).Actions.OfType<PlayerAction.PickUp>());
    }

    private static readonly PlayerSpellOffer Bolt = new PlayerSpellOffer(6, "Thunderbolt", new ManaAmount(1000), Affordable: true, OnCreature: true);

    [Fact]
    public void ThunderboltHitsTheStrongestEnemyInAFightOnOwnGroundWhileTheManaHolds()
    {
        PlayerVisibleThing Hero(int ordinal, TilePos at, int level)
        {
            return new PlayerVisibleThing(Handle(ordinal), PlayerThingKind.Creature, at, Heroes, PlayerThingActions.None, Goblin) { Level = level, Petals = 6 };
        }

        PlayerVisibleThing weak = Hero(3, new TilePos(4, 3), 2), strong = Hero(4, new TilePos(5, 3), 5), onRock = Hero(6, new TilePos(5, 1), 9);
        var fighter = new PlayerVisibleThing(Handle(5), PlayerThingKind.Creature, new TilePos(5, 4), Me, PlayerThingActions.None, Goblin);
        PlayerDecision Cast(int mana, params PlayerVisibleThing[] things)
        {
            return Player(o => o with { FightStyles = new Dictionary<CreatureTypeId, FightStyle>() }).Also(p => p.Apply(p.Strategy with { EnemyNearTiles = 0 }))
                .Decide(Observe(map: Dungeon, rooms: [], mana: mana, spells: [Bolt], things: things));
        }

        Assert.Contains(new PlayerAction.CastSpell(6, Target: Handle(4)), Cast(50_000, weak, strong, fighter).Actions);
        // The level 9 on rock is out of reach: Thunderbolt lands only on the caster's own ground.
        Assert.Contains(new PlayerAction.CastSpell(6, Target: Handle(4)), Cast(50_000, weak, strong, onRock, fighter).Actions);
        // No own creature near them: no fight, no strike.
        Assert.DoesNotContain(Cast(50_000, weak, strong).Actions, a => a is PlayerAction.CastSpell);
        // The reserve (15000) holds.
        Assert.DoesNotContain(Cast(15_500, weak, strong, fighter).Actions, a => a is PlayerAction.CastSpell);
    }

    [Fact]
    public void AnImpCarryingABodyIsNotLiftedForAnother()
    {
        // The Imp at (7,7) shares its tile with a body: it carries it. Only the free Imp at (2,8) goes.
        var carried = new PlayerVisibleThing(Handle(3), PlayerThingKind.Creature, new TilePos(7, 7), Heroes, PlayerThingActions.None, Goblin) { Level = 2, Petals = 1 };
        var free = new PlayerVisibleThing(Handle(4), PlayerThingKind.Creature, new TilePos(2, 8), Me, PlayerThingActions.PickUp, Imp);
        PlayerDecision decision = Player().Decide(Observe(map: Dungeon, rooms: [], owned: [OwnPrison],
            things: [Body(new TilePos(6, 6)), OwnImp(new TilePos(7, 7)), carried, free]));
        Assert.Equal(new PlayerAction.PickUp(Handle(4)), Assert.Single(decision.Actions.OfType<PlayerAction.PickUp>()));
    }
}
