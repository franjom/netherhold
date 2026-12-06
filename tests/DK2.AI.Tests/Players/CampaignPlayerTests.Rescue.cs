// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>Creatures are assets (R69, owner 2026-11-18): an own creature down is rescued by a dropped Imp once no enemy
/// stands by it (R70), before any capture; a hurt fighter is healed or lifted out of its fight (R67).</summary>
public partial class CampaignPlayerTests
{
    private static readonly PlayerRoomSummary OwnLair = new PlayerRoomSummary(RoomTypeId.Lair, 9);

    private static PlayerVisibleThing OwnDown(TilePos at, int level = 3)
    {
        return new PlayerVisibleThing(Handle(5), PlayerThingKind.Creature, at, Me, PlayerThingActions.None, Goblin) { Level = level, Petals = 1 };
    }

    private static PlayerVisibleThing Raider(TilePos at, int ordinal = 6)
    {
        return new PlayerVisibleThing(Handle(ordinal), PlayerThingKind.Creature, at, Heroes, PlayerThingActions.None, Goblin) { Level = 2, Petals = 6 };
    }

    private static string HandNote(PlayerDecision decision)
    {
        return decision.Thoughts.Single(t => t.Routine == "hand").Note;
    }

    [Fact]
    public void AnOwnCreatureDownGetsAnImpDroppedOnItBeforeAnyCapture()
    {
        CampaignPlayer player = Player();
        // An enemy body nearer the Imp, and a Prison to take it to: the own creature still comes first.
        PlayerDecision lift = player.Decide(Observe(map: Dungeon, rooms: [], owned: [OwnPrison, OwnLair],
            things: [Body(new TilePos(7, 6)), OwnDown(new TilePos(3, 3)), OwnImp(new TilePos(7, 7))]));
        Assert.Equal(new PlayerAction.PickUp(Handle(2)), Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>()));
        Assert.Contains("rescue", HandNote(lift));
        Assert.Contains("(3,3)", HandNote(lift));

        PlayerDecision drop = player.Decide(Observe(revision: 2, map: Dungeon, rooms: [], owned: [OwnPrison, OwnLair], hand: 1,
            things: [Body(new TilePos(7, 6)), OwnDown(new TilePos(3, 3))]));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(3, 3)), drop.Actions.OfType<PlayerAction.DropAt>().First());
    }

    [Fact]
    public void NoRescueWhileAnEnemyStandsByTheBodyOrWithoutALairOrWithAnImpThere()
    {
        string[] withoutGold = [.. Dungeon.Select(row => row.Replace('$', '#'))];
        PlayerAction.PickUp? Lifted(IReadOnlyList<PlayerRoomSummary> owned, params PlayerVisibleThing[] things)
        {
            return Player().Decide(Observe(map: withoutGold, rooms: [], owned: owned, things: things))
                .Actions.OfType<PlayerAction.PickUp>().FirstOrDefault();
        }

        Assert.NotNull(Lifted([OwnLair], OwnDown(new TilePos(3, 3)), OwnImp(new TilePos(7, 7))));
        Assert.Null(Lifted([], OwnDown(new TilePos(3, 3)), OwnImp(new TilePos(7, 7))));                    // no Lair
        Assert.Null(Lifted([OwnLair], OwnDown(new TilePos(3, 3)), OwnImp(new TilePos(3, 3))));             // an Imp is there
        // Down on enemy ground: an Imp takes no body from a tile its keeper does not own (0x0046D810).
        string[] enemyFloor = [.. withoutGold];
        enemyFloor[3] = "R#ee.....#R";
        Assert.Null(Player().Decide(Observe(map: enemyFloor, rooms: [], owned: [OwnLair], things: [OwnDown(new TilePos(2, 3)), OwnImp(new TilePos(7, 7))]))
            .Actions.OfType<PlayerAction.PickUp>().FirstOrDefault());
        // Not safe yet: a standing enemy two tiles off would catch the Imp (and the hand lifts no Imp toward it).
        Assert.DoesNotContain("rescue", HandNote(Player().Decide(Observe(map: withoutGold, rooms: [], owned: [OwnLair],
            things: [OwnDown(new TilePos(3, 3)), Raider(new TilePos(3, 2)), OwnImp(new TilePos(7, 7))]))));
    }

    [Fact]
    public void AHurtFighterInAFightIsHealedOrLiftedOut()
    {
        // The fight at (2..3,2), away from the Heart; a Hatchery tile at (8,8), out of it.
        var hurt = new PlayerVisibleThing(Handle(4), PlayerThingKind.Creature, new TilePos(2, 2), Me, PlayerThingActions.PickUp, Goblin)
            { Level = 4, Petals = 2 };
        string[] withHatchery = [.. Dungeon];
        withHatchery[8] = "R#......A#R";
        IReadOnlyList<PlayerRoomSummary> rooms = [OwnLair, new PlayerRoomSummary(RoomTypeId.Hatchery, 1)];
        var heal = new PlayerSpellOffer(10, "Heal", new ManaAmount(500), Affordable: true, OnCreature: true);

        PlayerDecision lifted = Player().Decide(Observe(map: withHatchery, rooms: [], owned: rooms, things: [hurt, Raider(new TilePos(3, 2))]));
        Assert.Equal(new PlayerAction.PickUp(Handle(4)), Assert.Single(lifted.Actions.OfType<PlayerAction.PickUp>()));
        Assert.Contains("out of its fight", HandNote(lifted));

        PlayerDecision healed = Player().Decide(Observe(map: withHatchery, rooms: [], owned: rooms, spells: [heal], mana: 5000,
            things: [hurt, Raider(new TilePos(3, 2))]));
        Assert.Contains(new PlayerAction.CastSpell(10, Target: Handle(4)), healed.Actions);

        // Lifted once, not again for 200 ticks wherever it is dropped (no lift, drop, lift over and over).
        CampaignPlayer player = Player();
        Assert.Single(player.Decide(Observe(map: withHatchery, rooms: [], owned: rooms, things: [hurt, Raider(new TilePos(3, 2))]))
            .Actions.OfType<PlayerAction.PickUp>());
        Assert.Empty(player.Decide(Observe(revision: 2, tick: 100, map: withHatchery, rooms: [], owned: rooms, things: [hurt, Raider(new TilePos(3, 2))]))
            .Actions.OfType<PlayerAction.PickUp>());
        Assert.Single(player.Decide(Observe(revision: 3, tick: 300, map: withHatchery, rooms: [], owned: rooms, things: [hurt, Raider(new TilePos(3, 2))]))
            .Actions.OfType<PlayerAction.PickUp>());

        // No enemy: nothing to take it out of.
        Assert.Empty(Player().Decide(Observe(map: withHatchery, rooms: [], owned: rooms, things: [hurt])).Actions.OfType<PlayerAction.PickUp>());
    }
}
