// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

/// <summary>Torture (owner R10, R71; Level 6 plan step 2) and defence in parties (R19, R67; step 1).</summary>
public partial class CampaignPlayerTests
{
    private static readonly CreatureTypeId Knight = new CreatureTypeId(13), Dwarf = new CreatureTypeId(14);

    /// <summary>A Prison at (2..3,3) and a Torture Chamber at (6..7,3).</summary>
    private static readonly string[] Cells =
    [
        "RRRRRRRRRRR",
        "R#########R",
        "R#.......#R",
        "R#PP..XX.#R",
        "R#.......#R",
        "R#...H...#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R####$####R",
        "RRRRRRRRRRR",
    ];

    private static readonly IReadOnlyList<PlayerRoomSummary> CellRooms = [new PlayerRoomSummary(RoomTypeId.Prison, 2), new PlayerRoomSummary(RoomTypeId.TortureChamber, 2)];

    /// <summary>Four own Goblins in the creature panel: room for three converted heroes under R73's 75%.</summary>
    private static readonly PlayerCreatureSummary[] Evil = [.. Enumerable.Range(0, 4).Select(_ => new PlayerCreatureSummary(Goblin, null, false))];

    private static CampaignPlayer Torturer()
    {
        return new CampaignPlayer(new CampaignPlayerOptions(Run, Me, [Imp]) { Converts = [Knight], Heroes = [Knight, Dwarf, new CreatureTypeId(16)] }).Also(p => p.Apply(p.Strategy with { CreateImps = 0 }));
    }

    private static PlayerVisibleThing Captive(int ordinal, TilePos at, CreatureTypeId type, int level, int petals, bool liftable = true)
    {
        return new PlayerVisibleThing(Handle(ordinal), PlayerThingKind.Creature, at, Heroes, liftable ? PlayerThingActions.PickUp : PlayerThingActions.None, type)
        { Level = level, Petals = petals };
    }

    private static PlayerVisibleThing Device(int ordinal, TilePos at, byte type)
    {
        return new PlayerVisibleThing(Handle(ordinal), PlayerThingKind.Object, at, Me, PlayerThingActions.None, objectType: new ObjectTypeId(type));
    }

    [Fact]
    public void AConvertBeforeAStrongerOtherIsLiftedOntoTheWheelNotTheChair()
    {
        CampaignPlayer player = Torturer();
        // A level 5 Dwarf and a level 1 Knight in the Prison; a free Electric Chair at (6,3) and a free wheel at (7,3).
        PlayerDecision lift = player.Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: Evil,
            things: [Captive(3, new TilePos(3, 3), Dwarf, 5, 6), Captive(4, new TilePos(2, 3), Knight, 1, 4), Device(8, new TilePos(6, 3), 61), Device(9, new TilePos(7, 3), 8)]));
        Assert.Equal(new PlayerAction.PickUp(Handle(4)), Assert.Single(lift.Actions.OfType<PlayerAction.PickUp>()));
        Assert.Contains("to convert", lift.Thoughts.Single(t => t.Routine == "torture").Note);

        PlayerDecision drop = player.Decide(Observe(revision: 2, map: Cells, rooms: [], owned: CellRooms, hand: 1, creatures: Evil,
            things: [Captive(3, new TilePos(3, 3), Dwarf, 5, 6), Device(8, new TilePos(6, 3), 61), Device(9, new TilePos(7, 3), 8)]));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(7, 3)), drop.Actions.OfType<PlayerAction.DropAt>().First());
    }

    [Fact]
    public void APrisonerWaitsWhenTheTortureLimitBeforeTheCastleIsReached()
    {
        CampaignPlayer player = Torturer();
        player.Apply(player.Strategy with { TortureLimit = 1 });

        var wheel = new TilePos(7, 3);
        PlayerDecision lift = player.Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: Evil,
            things: [Captive(4, new TilePos(2, 3), Knight, 1, 4), Device(9, wheel, 8)]));
        Assert.Contains(new PlayerAction.PickUp(Handle(4)), lift.Actions);

        PlayerDecision drop = player.Decide(Observe(revision: 2, map: Cells, rooms: [], owned: CellRooms, hand: 1,
            creatures: Evil, things: [Device(9, wheel, 8)]));
        Assert.Contains(new PlayerAction.DropAt(wheel), drop.Actions);

        // A different prisoner is available and the first prisoner is gone.
        PlayerDecision wait = player.Decide(Observe(revision: 3, map: Cells, rooms: [], owned: CellRooms,
            creatures: Evil, things: [Captive(5, new TilePos(3, 3), Knight, 3, 6), Device(9, wheel, 8)]));
        Assert.DoesNotContain(new PlayerAction.PickUp(Handle(5, 3)), wait.Actions);
        Assert.Contains(wait.Thoughts, thought => thought.Routine == "torture"
            && thought.Note.Contains("until the castle attack lands", StringComparison.Ordinal));
    }

    [Fact]
    public void AnyOtherPrisonerGoesForMapInformationButNotAWeakConvertNorOntoAnOccupiedDevice()
    {
        PlayerAction.PickUp? Lifted(params PlayerVisibleThing[] things)
        {
            return Torturer().Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: Evil, things: things)).Actions.OfType<PlayerAction.PickUp>().FirstOrDefault();
        }

        // A Knight at two petals waits (the rack would kill it); the Dwarf goes instead (R71).
        Assert.Equal(new PlayerAction.PickUp(Handle(3)), Lifted(Captive(3, new TilePos(3, 3), Dwarf, 2, 6), Captive(4, new TilePos(2, 3), Knight, 3, 2),
            Device(9, new TilePos(7, 3), 8)));
        // The only device has a captive on it already.
        Assert.Null(Lifted(Captive(3, new TilePos(3, 3), Dwarf, 2, 6), Captive(5, new TilePos(7, 3), Dwarf, 1, 4), Device(9, new TilePos(7, 3), 8)));
    }

    [Fact]
    public void HealGoesToAConvertStrappedToADeviceNotToAnEnemyCrossingTheRoom()
    {
        var heal = new PlayerSpellOffer(10, "Heal", new ManaAmount(500), Affordable: true, OnCreature: true);
        PlayerDecision Seen(params PlayerVisibleThing[] things)
        {
            return Torturer().Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: Evil, spells: [heal], mana: 5000, things: things));
        }

        // Strapped to the wheel at (7,3): healed, though the hand cannot lift it.
        Assert.Contains(new PlayerAction.CastSpell(10, Target: Handle(4)), Seen(Captive(4, new TilePos(7, 3), Knight, 2, 2, liftable: false), Device(9, new TilePos(7, 3), 8)).Actions);
        // A Knight on a chamber tile with no device is no captive.
        Assert.DoesNotContain(Seen(Captive(4, new TilePos(6, 3), Knight, 2, 2, liftable: false), Device(9, new TilePos(7, 3), 8)).Actions, a => a is PlayerAction.CastSpell);
    }

    [Fact]
    public void AHungryCreatureTorturingItselfIsLiftedOffTheRackToEat()
    {
        var mistress = new CreatureTypeId(4);
        var self = new PlayerVisibleThing(Handle(4), PlayerThingKind.Creature, new TilePos(7, 3), Me, PlayerThingActions.PickUp, mistress) { Level = 3, Petals = 6 };
        PlayerDecision Seen(bool hungry, PlayerCreatureMood mood)
        {
            return Torturer().Decide(Observe(map: Cells, rooms: [], owned: CellRooms,
            things: [self, Device(9, new TilePos(7, 3), 8)],
            creatures: [new PlayerCreatureSummary(mistress, new TilePos(7, 3), false, Handle(4), Level: 3, Petals: 6, Mood: mood, Hungry: hungry)]));
        }

        Assert.Equal(new PlayerAction.PickUp(Handle(4)), Assert.Single(Seen(true, PlayerCreatureMood.Happy).Actions.OfType<PlayerAction.PickUp>()));
        Assert.Single(Seen(false, PlayerCreatureMood.Unhappy).Actions.OfType<PlayerAction.PickUp>());
        // Fed and happy: left to its pleasure.
        Assert.Empty(Seen(false, PlayerCreatureMood.Happy).Actions.OfType<PlayerAction.PickUp>());
    }

    [Fact]
    public void ConvertedHeroesStayWithinThreeQuartersOfTheEvilCreatures()
    {
        PlayerAction.PickUp? Lifted(params PlayerCreatureSummary[] army)
        {
            return Torturer().Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: army,
                things: [Captive(4, new TilePos(2, 3), Knight, 1, 4), Device(9, new TilePos(7, 3), 8)])).Actions.OfType<PlayerAction.PickUp>().FirstOrDefault();
        }

        PlayerCreatureSummary goblin = new PlayerCreatureSummary(Goblin, null, false), knight = new PlayerCreatureSummary(Knight, null, false);

        // Four evil, two converted Knights: a third makes 3 of 4, 75%, the limit.
        Assert.NotNull(Lifted(goblin, goblin, goblin, goblin, knight, knight));
        // Three already: a fourth would be 100%. It stays in the Prison, full or not (on the rack it would convert anyway).
        Assert.Null(Lifted(goblin, goblin, goblin, goblin, knight, knight, knight));
        // A Knight on the rack already counts: two owned and one strapped make three.
        Assert.Null(Torturer().Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: [goblin, goblin, goblin, goblin, knight, knight],
            things: [Captive(4, new TilePos(2, 3), Knight, 1, 4), Captive(5, new TilePos(6, 3), Knight, 1, 4, liftable: false),
                Device(8, new TilePos(6, 3), 8), Device(9, new TilePos(7, 3), 8)])).Actions.OfType<PlayerAction.PickUp>().FirstOrDefault());
        // A wage bill the gold cannot pay for six paydays: no conversion.
        Assert.Null(Torturer().Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: [goblin, goblin, goblin, goblin], gold: 5000, wageBill: 1000,
            things: [Captive(4, new TilePos(2, 3), Knight, 1, 4), Device(9, new TilePos(7, 3), 8)])).Actions.OfType<PlayerAction.PickUp>().FirstOrDefault());
    }

    [Fact]
    public void AConvertTooWeakForTheRackIsHealedInItsCellOrFedAChicken()
    {
        // A Hatchery tile at (8,2) with a chicken; a Knight at two petals in the Prison.
        string[] withHatchery = [.. Cells];
        withHatchery[2] = "R#......A#R";
        var chicken = new PlayerVisibleThing(Handle(12), PlayerThingKind.Object, new TilePos(8, 2), Me, PlayerThingActions.PickUp, objectType: new ObjectTypeId(9));
        PlayerVisibleThing weak = Captive(4, new TilePos(2, 3), Knight, 2, 2);
        IReadOnlyList<PlayerRoomSummary> rooms = [.. CellRooms, new PlayerRoomSummary(RoomTypeId.Hatchery, 1)];
        var heal = new PlayerSpellOffer(10, "Heal", new ManaAmount(500), Affordable: true, OnCreature: true);

        Assert.Contains(new PlayerAction.CastSpell(10, Target: Handle(4)), Torturer().Decide(Observe(map: withHatchery, rooms: [], owned: rooms,
            creatures: Evil, spells: [heal], mana: 50_000, things: [weak, chicken, Device(9, new TilePos(7, 3), 8)])).Actions);
        // Below the mana reserve (15000) a chicken goes instead of a heal.
        Assert.DoesNotContain(Torturer().Decide(Observe(map: withHatchery, rooms: [], owned: rooms, creatures: Evil, spells: [heal], mana: 5000,
            things: [weak, chicken, Device(9, new TilePos(7, 3), 8)])).Actions, a => a is PlayerAction.CastSpell);

        // Heal too dear: the chicken is carried to the cell.
        CampaignPlayer player = Torturer();
        Assert.Equal(new PlayerAction.PickUp(Handle(12)), Assert.Single(player.Decide(Observe(map: withHatchery, rooms: [], owned: rooms,
            creatures: Evil, spells: [heal with { Affordable = false }], mana: 100, things: [weak, chicken, Device(9, new TilePos(7, 3), 8)]))
            .Actions.OfType<PlayerAction.PickUp>()));
        Assert.Equal(new PlayerAction.DropAt(new TilePos(2, 3)), player.Decide(Observe(revision: 2, map: withHatchery, rooms: [], owned: rooms,
            hand: 1, creatures: Evil, things: [weak])).Actions.OfType<PlayerAction.DropAt>().First());
    }

    /// <summary>A 3x3 Prison at (2..4,2..4), capacity two (one interior tile plus one), and a Torture Chamber at (6..7,3) and (6,4).</summary>
    private static readonly string[] BigCells =
    [
        "RRRRRRRRRRR",
        "R#########R",
        "R#PPP....#R",
        "R#PPP.XX.#R",
        "R#PPP.X..#R",
        "R#...H...#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R####$####R",
        "RRRRRRRRRRR",
    ];

    [Fact]
    public void WithRoomInThePrisonDwarvesAreLeftForSkeletonsAndInformantsGoTwoAtATime()
    {
        var wizard = new CreatureTypeId(16);
        PlayerAction.PickUp? Lifted(params PlayerVisibleThing[] things)
        {
            return new CampaignPlayer(new CampaignPlayerOptions(Run, Me, [Imp]) { Converts = [Knight], Informants = [wizard], Heroes = [Knight, Dwarf, wizard] })
                .Also(p => p.Apply(p.Strategy with { CreateImps = 0 }))
                .Decide(Observe(map: BigCells, rooms: [], owned: [new PlayerRoomSummary(RoomTypeId.Prison, 9), new PlayerRoomSummary(RoomTypeId.TortureChamber, 3)], creatures: Evil, things: things))
                .Actions.OfType<PlayerAction.PickUp>().FirstOrDefault();
        }

        PlayerVisibleThing wheel = Device(9, new TilePos(7, 3), 8), chair = Device(8, new TilePos(6, 3), 61);
        // One Dwarf, room for two: it stays to starve into a Skeleton.
        Assert.Null(Lifted(Captive(3, new TilePos(3, 3), Dwarf, 3, 6), wheel));
        // A Wizard alone (the Prison not full) goes for map information.
        Assert.Equal(new PlayerAction.PickUp(Handle(4)), Lifted(Captive(4, new TilePos(2, 2), wizard, 1, 6), wheel));
        // Two informants already on the racks: no third, though the wheel at (6,4) is free.
        Assert.Null(Lifted(Captive(4, new TilePos(2, 2), wizard, 1, 6), Captive(5, new TilePos(7, 3), wizard, 1, 4, liftable: false),
            Captive(6, new TilePos(6, 3), wizard, 1, 4, liftable: false), wheel, chair, Device(10, new TilePos(6, 4), 8)));
        // Two Dwarves fill the Prison: one goes.
        Assert.NotNull(Lifted(Captive(3, new TilePos(3, 3), Dwarf, 3, 6), Captive(7, new TilePos(2, 4), Dwarf, 2, 6), wheel));
    }

    /// <summary>Own floor x 2..8, y 2..13, the Heart at (5,5).</summary>
    private static readonly string[] Hall =
    [
        "RRRRRRRRRRR",
        "R#########R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R#...H...#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R#.......#R",
        "R####$####R",
        "RRRRRRRRRRR",
    ];

    [Fact]
    public void AgainstAPartyTheDefenceGathersThenGoesDownTogether()
    {
        // Five attackers at (4..8,2); six fit Goblins far off on row 13: six are needed, four lifted in the first decision
        // (its action budget), two more in the next, then all dropped on one tile.
        PlayerVisibleThing[] raiders = [.. Enumerable.Range(0, 5).Select(i => Captive(30 + i, new TilePos(4 + i, 2), Goblin, 2, 6, liftable: false))];
        PlayerVisibleThing[] army = [.. Enumerable.Range(0, 6).Select(i =>
            new PlayerVisibleThing(Handle(10 + i), PlayerThingKind.Creature, new TilePos(2 + i, 13), Me, PlayerThingActions.PickUp, Goblin))];
        PlayerCreatureSummary[] flowers = [.. army.Select(a => new PlayerCreatureSummary(Goblin, a.Tile, false, a.Handle, Level: 3, Petals: 6))];
        CampaignPlayer player = Player();
        Assert.Equal(4, player.Decide(Observe(map: Hall, rooms: [], things: [.. raiders, .. army], creatures: flowers))
            .Actions.OfType<PlayerAction.PickUp>().Count());
        Assert.Equal(2, player.Decide(Observe(revision: 2, map: Hall, rooms: [], hand: 4, things: [.. raiders, .. army[4..]], creatures: flowers[4..]))
            .Actions.OfType<PlayerAction.PickUp>().Count());
        PlayerDecision drop = player.Decide(Observe(revision: 3, map: Hall, rooms: [], hand: 6, things: raiders));
        Assert.Equal(4, drop.Actions.OfType<PlayerAction.DropAt>().Count());
        Assert.Single(drop.Actions.OfType<PlayerAction.DropAt>().Distinct());
    }

    [Fact]
    public void AnOwnLockedDoorWallingInTheTortureChamberIsUnlockedOnce()
    {
        // R76: the chamber at (6..7,3); own locked doors beside it at (8,3) and (5,3), another far off at (2,7), and a
        // rival's locked door beside it at (6,4).
        PlayerVisibleDoor beside = new PlayerVisibleDoor(new TilePos(8, 3), 1, Me, Locked: true), west = new PlayerVisibleDoor(new TilePos(5, 3), 1, Me, Locked: true);
        var far = new PlayerVisibleDoor(new TilePos(2, 7), 1, Me, Locked: true);
        var rivals = new PlayerVisibleDoor(new TilePos(6, 4), 1, Heroes, Locked: true);
        CampaignPlayer player = Torturer();
        PlayerDecision first = player.Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: Evil, doors: [beside, west, far, rivals], tick: 100));
        Assert.Equal([new PlayerAction.ToggleLock(new TilePos(8, 3)), new PlayerAction.ToggleLock(new TilePos(5, 3))],
            first.Actions.OfType<PlayerAction.ToggleLock>());
        string note = first.Thoughts.Single(t => t.Routine == "door").Note!;
        Assert.Contains("unlock the door at (8,3)", note);
        Assert.Contains("unlock the door at (5,3)", note);

        // The next observation, taken before the toggle landed, still shows it locked: it is not toggled back.
        Assert.Empty(player.Decide(Observe(revision: 2, map: Cells, rooms: [], owned: CellRooms, creatures: Evil, doors: [beside, west, far, rivals], tick: 104))
            .Actions.OfType<PlayerAction.ToggleLock>());
        // Still locked once the gap has passed (the toggle was refused or undone): tried again.
        Assert.Equal(2, player.Decide(Observe(revision: 3, map: Cells, rooms: [], owned: CellRooms, creatures: Evil, doors: [beside, west], tick: 140))
            .Actions.OfType<PlayerAction.ToggleLock>().Count());
        // Unlocked, it is left alone.
        Assert.Empty(Torturer().Decide(Observe(map: Cells, rooms: [], owned: CellRooms, creatures: Evil, doors: [beside with { Locked = false }], tick: 100))
            .Actions.OfType<PlayerAction.ToggleLock>());
    }
}
