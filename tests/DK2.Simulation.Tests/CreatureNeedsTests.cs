// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Health and hunger.</summary>
/// <remarks>
/// <para>The fixture's creatures are chosen opposites: the Imp never eats, never
/// sleeps, and is one of only two creatures that heal on their own land; the
/// Goblin gets hungry every 180 seconds, needs one chicken, and heals on nobody's
/// land. Hazard terrain needed a third — water is crossable by 44 of the 46, and
/// the Vampire is one of the two it is not, so it is what every water test here
/// drowns.</para>
/// <para>Several tests here are negative — hunger costs no health, an unfed
/// creature does not starve — because those are the assumptions most likely to be
/// "fixed" later without noticing that DK2 charges anger instead.</para>
/// </remarks>
public class CreatureNeedsTests
{
    private const byte Keeper = 3;
    private const byte Rival = 4;
    private const byte GoblinId = 7;
    private const byte VampireId = Dk2TerrainFixture.VampireCreatureId;

    private static GameDatabase Db
    {
        get
        {
            return Dk2TerrainFixture.Database();
        }
    }

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(
        db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world)
    {
        return new GameSimulation(db, world, seed: 42, [new CreatureUpdateSystem(new CreatureStatusSystem(), new CreatureEatSystem()), new CreatureHealthSystem()]);
    }

    private static void Paint(
        GameDatabase db, WorldState world, RoomTypeId type, TilePos at, byte owner)
    {
        ref TileState tile = ref world.Tile(at.X, at.Y);
        RoomRules.Place(db, ref tile, db.Room(type), owner);
    }

    private const int Second = SimulationTiming.TicksPerSecond;

    // ---- health exists at all ---------------------------------------------

    [Fact]
    public void ACreatureArrivesAtFullHealth()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        CreatureState imp = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));

        Assert.Equal(500, imp.Health);
        Assert.Equal(500, CreatureHealthRules.MaxHealth(
            db, db.CreatureById(Dk2TerrainFixture.ImpCreatureId), imp));
    }

    [Fact]
    public void HealthCannotGoAboveTheRecordsMaximumOrBelowZero()
    {
        GameDatabase db = Db;
        CreatureDef goblin = db.CreatureById(GoblinId);
        WorldState world = World(db);
        CreatureState state = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        // Healing at full health lands nothing at all, which is what lets the
        // per-second system apply regeneration unconditionally.
        Assert.Equal(0, CreatureHealthRules.Apply(db, goblin, state, 500, 0));
        Assert.Equal(1500, state.Health);

        // Overkill lands only what was left, but stays in the health: 0x004B2CE0 has no lower clamp, so a
        // heal later in the same turn does not revive what the blow felled (ADR-0764). The collapse is booked.
        Assert.Equal(-1500, CreatureHealthRules.Apply(db, goblin, state, -99999, 0));
        Assert.Equal(1500 - 99999, state.Health);
        Assert.True(state.CollapseDue);

        // And healing from zero works, because zero is not a trapdoor in the
        // rules — the system, not the clamp, decides what death is.
        state.Health = 0;
        Assert.Equal(200, CreatureHealthRules.Apply(db, goblin, state, 200, 0));
    }

    [Fact]
    public void TheTwoThresholdsAreTheDatasOwnPercentages()
    {
        GameDatabase db = Db;
        CreatureDef goblin = db.CreatureById(GoblinId);
        WorldState world = World(db);
        CreatureState state = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        // Critical is 20% of max, sleep-from-wounds is below 50%.
        Assert.False(CreatureHealthRules.IsCriticallyHurt(db, goblin, state));
        Assert.False(CreatureHealthRules.ShouldSleepFromWounds(db, goblin, state));

        state.Health = 749;                 // just under half of 1500
        Assert.True(CreatureHealthRules.ShouldSleepFromWounds(db, goblin, state));
        Assert.False(CreatureHealthRules.IsCriticallyHurt(db, goblin, state));

        state.Health = 300;                 // exactly 20%
        Assert.True(CreatureHealthRules.IsCriticallyHurt(db, goblin, state));
    }

    // ---- regeneration on your own land ------------------------------------

    [Fact]
    public void AnImpHealsOnItsOwnLandAtTheRateItsRecordGives()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        var at = new TilePos(2, 2);
        world.Tile(at.X, at.Y).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(at.X, at.Y).OwnerPlayerId = Keeper;

        CreatureState imp = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, at);
        imp.Health = 100;

        Simulation(db, world).Run(Second);

        // 67 a second is 16 a turn, every turn (0x00488A73).
        Assert.Equal(164, imp.Health);
    }

    [Fact]
    public void AnImpDoesNotHealOnLandItsKeeperDoesNotOwn()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        var at = new TilePos(2, 2);
        world.Tile(at.X, at.Y).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(at.X, at.Y).OwnerPlayerId = Rival;

        CreatureState imp = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, at);
        imp.Health = 100;

        Simulation(db, world).Run(Second * 5);

        Assert.Equal(100, imp.Health);
    }

    [Fact]
    public void AGoblinNeverHealsOnItsOwnLandBecauseItsRecordSaysZero()
    {
        // 44 of the 46 creatures are like this. Own-land regeneration is a real
        // rule that almost nothing uses, and a suite that only tested the Imp
        // would read as though it were general.
        GameDatabase db = Db;
        WorldState world = World(db);

        var at = new TilePos(2, 2);
        world.Tile(at.X, at.Y).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(at.X, at.Y).OwnerPlayerId = Keeper;

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, at);
        goblin.Health = 100;

        Simulation(db, world).Run(Second * 10);

        Assert.Equal(100, goblin.Health);
    }

    // ---- the lair ---------------------------------------------------------

    [Fact]
    public void AGoblinAsleepInItsOwnBedHealsAtAHundredASecond()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        var at = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, at, Keeper);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, at);
        goblin.Health = 500;
        LairRules.PlaceBed(world, db, goblin, (at.Y * world.Width) + at.X);
        StatePlacement.As(goblin, CreatureActivity.Sleeping);

        Simulation(db, world).Run(Second * 3);

        Assert.Equal(800, goblin.Health);
    }

    [Fact]
    public void AGoblinStandingAwakeInItsOwnBedHealsNothing()
    {
        // CONFIRMED by the owner: a creature heals *while it sleeps* in its own
        // bed. Presence is not enough, and this is the half of the rule that the
        // first implementation had wrong.
        GameDatabase db = Db;
        WorldState world = World(db);

        var at = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, at, Keeper);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, at);
        goblin.Health = 500;
        LairRules.PlaceBed(world, db, goblin, (at.Y * world.Width) + at.X);
        StatePlacement.As(goblin, CreatureActivity.Idle);

        // The sleep system would eventually put it to bed, so run only the
        // health system: this is about the healing gate, not the cycle.
        new GameSimulation(db, world, 42, [new CreatureHealthSystem()]).Run(Second * 3);

        Assert.Equal(500, goblin.Health);
    }

    [Fact]
    public void AGoblinAsleepOnSomebodyElsesBedHealsNothing()
    {
        // The other half: its *own* bed, not any lair tile. One bed per tile,
        // one tile per creature.
        GameDatabase db = Db;
        WorldState world = World(db);

        Paint(db, world, RoomTypeId.Lair, new TilePos(4, 4), Keeper);
        Paint(db, world, RoomTypeId.Lair, new TilePos(5, 4), Keeper);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(4, 4));
        goblin.Health = 500;
        StatePlacement.As(goblin, CreatureActivity.Sleeping);

        // Its bed is the tile next door, and it is lying on the wrong one.
        LairRules.PlaceBed(world, db, goblin, (4 * world.Width) + 5);

        new GameSimulation(db, world, 42, [new CreatureHealthSystem()]).Run(Second * 3);

        Assert.Equal(500, goblin.Health);
    }

    [Fact]
    public void AGoblinWithNoBedNeverHealsHoweverLongItRuns()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        // Lair terrain, its keeper's, and the creature is standing on it — but
        // no bed has been claimed, so there is nothing to sleep in.
        var at = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, at, Keeper);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, at);
        goblin.Health = 500;

        new GameSimulation(db, world, 42, [new CreatureHealthSystem()]).Run(Second * 30);

        Assert.Equal(500, goblin.Health);
    }

    [Fact]
    public void AnImpAsleepInABedWouldGetBothRatesButAnImpHasNoBed()
    {
        // The Imp's LairObjectId is 0, which the owner confirms for the
        // Skeleton too: some creatures simply have no lair. So the additive
        // question (Q100) is unreachable for the only fixture creature that
        // regenerates, and own-land healing is all an imp ever gets.
        GameDatabase db = Db;
        CreatureDef imp = db.CreatureById(Dk2TerrainFixture.ImpCreatureId);

        Assert.False(LairRules.NeedsBed(imp));

        WorldState world = World(db);
        var at = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, at, Keeper);

        CreatureState state = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, at);
        state.Health = 100;

        Assert.False(LairRules.TryPlaceBedInAnyLair(world, db, state));
        Assert.Equal(-1, LairRules.BedTileIndex(world, db, state));

        Simulation(db, world).Run(Second);

        // 16 a turn from its own land — a lair tile its keeper owns is its own land —
        // and nothing from the lair, because it cannot sleep in one.
        Assert.Equal(164, state.Health);
    }

    // ---- hunger -----------------------------------------------------------

    [Fact]
    public void AGoblinGetsHungryAfterExactlyItsHungerRate()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        GameSimulation sim = Simulation(db, world);

        // From its own staggered stamp, not from the spawn tick.
        sim.Run((int)goblin.LastAteTick + (Second * 180));
        Assert.Equal(0, goblin.HungerNeed);

        sim.Tick();
        Assert.Equal(1, goblin.HungerNeed);
    }

    [Fact]
    public void SpawnStampsAreStaggeredByTheThingTag()
    {
        // 0x00476B40: DK2's turn (our tick + 1) rounded down to 8, ORed with the tag's low bits.
        // Level 5's Warlock 441 entered on DK2 turn 1147 and carries 1145 (2026-11-03 capture). Only the
        // id's low three bits count; the creature pool hands out tags from 455 down.
        Assert.Equal(1145 - 1, NeedRules.SpawnStamp(1146, 441));
        Assert.Equal(1145 - 1, NeedRules.SpawnStamp(1146, 441 & 0xFF));
        Assert.Equal(1144 + 7 - 1, NeedRules.SpawnStamp(1150, 455));

        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState first = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        CreatureState second = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 2));
        Assert.Equal(6, first.LastAteTick);     // tag 455
        Assert.Equal(5, second.LastAteTick);    // tag 454
        foreach (CreatureState c in new[] { first, second })
        {
            Assert.Equal(c.LastAteTick, c.LastSleptTick.Value);
            Assert.Equal(c.LastAteTick + NeedRules.RetryTurns, c.NextSleepTryTick.Value);
            Assert.Equal(c.LastAteTick, c.NextPayTryTick);
        }

        // So the two fall hungry a turn apart, the second first.
        GameSimulation sim = Simulation(db, world);
        sim.Run(5 + (Second * 180) + 1);
        Assert.Equal((0, 1), (first.HungerNeed, second.HungerNeed));
        sim.Tick();
        Assert.Equal((1, 1), (first.HungerNeed, second.HungerNeed));
    }

    [Fact]
    public void AnImpNeverGetsHungryNoMatterHowLongItWaits()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState imp = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));

        Simulation(db, world).Run(Second * 600);

        Assert.Equal(0, imp.HungerNeed);
        Assert.Equal(NeedRules.SpawnStamp(0, imp.NativeSlotTag), imp.LastAteTick); // the clock does not even run
    }

    [Fact]
    public void BeingHungryCostsNoHealthAtAll()
    {
        // Deliberate, and the reason is in the data rather than in mercy: DK2
        // charges *anger* for going unfed (the record's angerNoFood, 100 for a
        // Goblin) and there is no variable anywhere in the balance table that
        // turns hunger into damage. If anger arrives and this test is changed,
        // it should be changed because the game says so.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Simulation(db, world).Run(Second * 600);

        // 600 seconds is three helpings of a Goblin's 180-second rate, and the
        // need ACCUMULATES: DK2 adds HungerFill each time and caps nothing, so
        // a creature with nowhere to eat owes every helping it missed
        // (docs/research/eating.md). It was 1 here until 2026-09-06, when the
        // clock stopped being a flag.
        Assert.Equal(3, goblin.HungerNeed);
        Assert.Equal(1500, goblin.Health);          // and entirely unharmed
    }

    [Fact]
    public void TheHungerClockAccumulatesRatherThanSaturating()
    {
        // The whole of what changed on 2026-09-06, stated as a difference
        // rather than as a number: two periods owe twice as much as one.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2)).Unstaggered();
        GameSimulation sim = Simulation(db, world);

        sim.Run((Second * 180) + 1);
        Assert.Equal(1, goblin.HungerNeed);

        sim.Run(Second * 180);
        Assert.Equal(2, goblin.HungerNeed);
    }

    [Fact]
    public void EachChickenPaysOffOneAndRestartsTheClock()
    {
        GameDatabase db = Db;
        CreatureDef goblin = db.CreatureById(GoblinId);
        WorldState world = World(db);
        CreatureState state = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        state.HungerNeed = 2;               // two helpings owed
        state.LastAteTick = -999;
        state.Health = 500;

        CreatureHealthRules.Eat(db, goblin, state, 10);
        Assert.Equal(1, state.HungerNeed);
        Assert.Equal(10, state.LastAteTick);        // EVERY chicken restarts it
        Assert.Equal(875, state.Health);            // 375 from the chicken

        state.LastAteTick = -999;
        CreatureHealthRules.Eat(db, goblin, state, 20);
        Assert.Equal(0, state.HungerNeed);
        Assert.Equal(20, state.LastAteTick);
    }

    // ---- terrain health deltas (0x0048A674, every turn) ---------------------

    private static GameSimulation TerrainSimulation(GameDatabase db, WorldState world, params ICreatureUpdateStep[] before)
    {
        return new GameSimulation(db, world, 42,
            [new CreatureUpdateSystem([.. before, new TerrainHealthStep()]), new CollapseSystem(), new CreatureHealthSystem()]);
    }

    /// <summary>The shipped Hero Lair: terrain 35, Damage -67.</summary>
    private static GameDatabase WithHeroLair(Func<CreatureDef, CreatureDef>? edit = null)
    {
        GameDatabase fixture = Db;
        TerrainDef path = fixture.TerrainById(Dk2TerrainFixture.ClaimedPath);
        return new GameDatabase(
            fixture.Terrain.Values.Where(t => t.TerrainId != HeroLairRules.HeroLairTerrainId)
                .Append(path with { TerrainId = HeroLairRules.HeroLairTerrainId, Name = "Hero Lair", Damage = -67 }),
            fixture.Rooms.Values, fixture.Creatures.Values.Select(edit ?? (c => c)), fixture.Variables,
            objects: fixture.Objects.Values);
    }

    private static CreatureState SpawnOn(GameDatabase db, WorldState world, byte terrain, byte creature, TilePos at, byte owner = Keeper)
    {
        world.Tile(at.X, at.Y).TerrainId = terrain;
        CreatureState state = world.SpawnCreature(db, creature, owner, at);
        // A liquid's floor is lower than the spawn height, and no mover runs here to bring it down.
        state.PosZ = FloorHeightRules.RelativeAt(world, db, state.PosX, state.PosY);
        return state;
    }

    [Fact]
    public void AVampireInWaterLosesAHundredHealthATurn()
    {
        // The creature is a Vampire because water charges only what cannot cross it, and in the shipped
        // roster that is the Vampire and the Unique Vampire and nothing else.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState vampire = SpawnOn(db, world, Dk2TerrainFixture.Water, VampireId, new TilePos(3, 6));
        var events = new ListEventSink();

        GameSimulation sim = TerrainSimulation(db, world);
        sim.ObserveWith(events);
        sim.Run(1);
        Assert.Equal(2400, vampire.Health);

        sim.Run(2);
        Assert.Equal(2500 - 300, vampire.Health);
        Assert.Equal(3, events.Events.Count(e => e.Kind == "creature_terrain_health"));
    }

    /// <summary>An ordinary health change is refused for a creature that is down
    /// (<c>0x004B2CE0</c>, mode 0 with the dying bit), so a terrain that heals lifts a standing creature
    /// and not a collapsed one; the source is stamped either way (<c>0x004B2CF3</c>).</summary>
    [Fact]
    public void AHealingTerrainHealsTheStandingAndNotTheDown()
    {
        GameDatabase db = WithHeroLair();
        WorldState world = World(db);
        const byte tileOwner = 5;
        CreatureState standing = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, GoblinId, new TilePos(3, 6));
        CreatureState down = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, GoblinId, new TilePos(4, 6));
        world.Tile(3, 6).OwnerPlayerId = world.Tile(4, 6).OwnerPlayerId = tileOwner;
        standing.Health = 1000;
        down.Health = 0;
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), down));

        TerrainSimulation(db, world).Run(1);

        Assert.Equal(1067, standing.Health);
        Assert.Equal(tileOwner, standing.HealthSourcePlayerId);
        Assert.Equal(0, down.Health);
        Assert.Equal(tileOwner, down.HealthSourcePlayerId);
    }

    /// <summary>A hero on Hero Lair terrain takes the regeneration block's arm (<c>0x00488A8F</c>) and the
    /// terrain block, 134 a turn; a keeper's creature the terrain block alone.</summary>
    [Fact]
    public void AHeroHealsTwiceATurnOnTheHeroLairAndAKeepersCreatureOnce()
    {
        GameDatabase db = WithHeroLair();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        CreatureState hero = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, GoblinId, new TilePos(3, 6), PlayerIds.Good);
        CreatureState kept = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, GoblinId, new TilePos(4, 6));
        hero.Health = kept.Health = 1000;

        GameSimulation sim = TerrainSimulation(db, world, new CreatureStatusSystem());
        sim.Run(1);
        Assert.Equal(1134, hero.Health);
        Assert.Equal(1067, kept.Health);

        // Both stop at the maximum.
        sim.Run(Second * 3);
        Assert.Equal(1500, hero.Health);
        Assert.Equal(1500, kept.Health);
    }

    [Fact]
    public void AGoblinWadesTheSameWaterForNothing()
    {
        // CONFIRMED (owner, Q118): "no creature that can traverse through water
        // looses health". One flag differs from the Vampire's test.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = SpawnOn(db, world, Dk2TerrainFixture.Water, GoblinId, new TilePos(3, 6));
        var events = new ListEventSink();

        GameSimulation sim = TerrainSimulation(db, world);
        sim.ObserveWith(events);
        sim.Run(Second * 30);

        Assert.Equal(1500, goblin.Health);
        Assert.DoesNotContain(events.Events, e => e.Kind == "creature_terrain_health");
    }

    [Fact]
    public void AnImpCrossesWaterForFreeAndBurnsInLava()
    {
        // The pairing that makes the rule per-hazard rather than per-creature:
        // the Imp carries CanWalkOnWater and not CanWalkOnLava. Both halves are the
        // shipped record's.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState wader = SpawnOn(db, world, Dk2TerrainFixture.Water, Dk2TerrainFixture.ImpCreatureId, new TilePos(3, 6));
        CreatureState burner = SpawnOn(db, world, Dk2TerrainFixture.Lava, Dk2TerrainFixture.ImpCreatureId, new TilePos(4, 6));

        TerrainSimulation(db, world).Run(3);

        Assert.Equal(500, wader.Health);
        Assert.Equal(500 - 300, burner.Health);
    }

    [Fact]
    public void ACreatureLeftInLavaBurnsToDeathInFifteenTurns()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(3, 6));

        GameSimulation sim = TerrainSimulation(db, world);
        sim.Run(14);
        Assert.Equal(100, goblin.Health);
        Assert.NotEqual(CreatureActivity.Dying, goblin.Activity);

        // Out of health, and now in the dying window rather than dead.
        sim.Run(1);
        Assert.Equal(0, goblin.Health);
        Assert.Equal(CreatureActivity.Dying, goblin.Activity);
    }

    /// <summary>DK2 collapses inside the damage call (<c>0x004B2FB5</c>): the creature is down before the rest of
    /// its own update and before the next creature's, with no later collapse pass.</summary>
    [Fact]
    public void ACreatureTerrainFellsCollapsesInItsOwnUpdate()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState older = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(3, 6));
        CreatureState newer = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(4, 6));
        older.Health = newer.Health = 50;
        var seen = new List<(int Id, bool NewerDying)>();

        new GameSimulation(db, world, 42,
            [new CreatureUpdateSystem(new TerrainHealthStep(), new WatchStep(c => seen.Add((c.Id, CreatureDeathRules.IsDying(newer)))))]).Run(1);

        Assert.Equal([(newer.Id, true), (older.Id, true)], seen);
        Assert.True(CreatureDeathRules.IsDying(older));
    }

    /// <summary><c>0x004B2CE0</c> refuses a heal too for an <c>OnlyAttackableByHorny</c> kind (<c>0x004B2E1C</c>)
    /// and for a dragged creature (<c>0x004B2E08</c>), on the hero's arm and the terrain block alike; a creature
    /// in the hand is healed.</summary>
    [Fact]
    public void AHealIsRefusedForTheDraggedAndTheHornysPreyButNotInTheHand()
    {
        GameDatabase db = WithHeroLair(c => c.CreatureId == VampireId ? c with { Flags = c.Flags | CreatureFlags.OnlyAttackableByHorny } : c);
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        CreatureState prey = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, VampireId, new TilePos(3, 6), PlayerIds.Good);
        CreatureState dragged = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, GoblinId, new TilePos(4, 6), PlayerIds.Good);
        CreatureState held = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, GoblinId, new TilePos(5, 6));
        prey.Health = dragged.Health = held.Health = 1000;
        dragged.CarriedByCreatureId = prey.Id;
        held.InHand = true;

        new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new CreatureStatusSystem(), new TerrainHealthStep())]).Run(1);

        Assert.Equal(1000, prey.Health);
        Assert.Equal(1000, dragged.Health);
        Assert.Equal(1067, held.Health);
    }

    /// <summary>A Prison inmate's health is PrisonSystem's alone (ADR-0064).</summary>
    [Fact]
    public void AnInmateIsNotChargedByTerrain()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState inmate = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(3, 6));
        inmate.Dk2StateId = PrisonRules.ReturningState;
        Assert.True(PrisonRules.IsPrisonInmate(inmate));

        new GameSimulation(db, world, 42, [new TerrainHealthStep()]).Run(1);

        Assert.Equal(1500, inmate.Health);
    }

    [Fact]
    public void TerrainCannotTakeACollapsedCreatureFurther()
    {
        // 0x004B2DE7: a dying creature refuses an ordinary change, so exactly one
        // terrain event fires, the partial hit that felled it.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(3, 6));
        goblin.Health = 50;
        var events = new ListEventSink();

        GameSimulation sim = TerrainSimulation(db, world);
        sim.ObserveWith(events);
        sim.Run(Second * 2);

        Assert.Equal(CreatureActivity.Dying, goblin.Activity);
        Assert.Contains("delta=-50", Assert.Single(events.Events, e => e.Kind == "creature_terrain_health").Detail);
    }

    [Fact]
    public void AFlyerTakesNothingAndACreatureAboveTheFloorHalf()
    {
        GameDatabase fixture = Db;
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values,
            fixture.Creatures.Values.Select(c => c.CreatureId == VampireId ? c with { Flags = c.Flags | CreatureFlags.CanFly } : c),
            fixture.Variables, objects: fixture.Objects.Values);
        WorldState world = World(db);
        CreatureState flyer = SpawnOn(db, world, Dk2TerrainFixture.Lava, VampireId, new TilePos(3, 6));
        CreatureState falling = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(4, 6));
        falling.PosZ = 0x800;

        TerrainSimulation(db, world).Run(1);

        Assert.Equal(2500, flyer.Health);
        Assert.Equal(1450, falling.Health);
    }

    /// <summary>With the mover's gravity a creature put at the ordinary height is on lava's lower floor
    /// before the terrain is asked, so it pays in full from its first turn.</summary>
    [Fact]
    public void ACreatureSettlesOntoTheLavaFloorAndPaysInFull()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(3, 6));
        int floor = goblin.PosZ;
        Assert.True(floor < 0);
        goblin.PosZ = 0;

        TerrainSimulation(db, world, new CreatureMovementSystem()).Run(3);

        Assert.Equal(floor, goblin.PosZ);
        Assert.Equal(1200, goblin.Health);
    }

    [Fact]
    public void HalfOfAnOddHealRoundsTowardZero()
    {
        GameDatabase db = WithHeroLair();
        WorldState world = World(db);
        CreatureState goblin = SpawnOn(db, world, HeroLairRules.HeroLairTerrainId, GoblinId, new TilePos(3, 6));
        goblin.Health = 1000;
        goblin.PosZ = 0x800;

        TerrainSimulation(db, world).Run(1);

        Assert.Equal(1033, goblin.Health);
    }

    /// <summary>Possession never puts the height below the ordinary floor, and lava's floor lies lower:
    /// a possessed creature standing in it is not one falling into it.</summary>
    [Fact]
    public void APossessedCreatureInLavaPaysInFull()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(3, 6));
        goblin.PosZ = 0;
        goblin.Possessed = true;

        Assert.Equal(-100, CreatureHealthRules.TerrainHealthPerTurn(
            world, db, db.CreatureById(GoblinId), goblin, db.TerrainById(Dk2TerrainFixture.Lava)));
    }

    /// <summary>The terrain is read once, before the move (<c>0x00488989</c>): the turn a creature steps in is
    /// free and the turn it steps out is charged.</summary>
    [Fact]
    public void TheTerrainIsTheOneTheUpdateBeganOn()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        TilePos dry = new TilePos(2, 2), fire = new TilePos(3, 6);
        CreatureState goblin = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, fire);
        goblin.PosX = CreatureState.CentreOf(dry.X);
        goblin.PosY = CreatureState.CentreOf(dry.Y);
        var hop = new HopStep(fire);
        GameSimulation sim = TerrainSimulation(db, world, hop);

        sim.Run(1);
        Assert.Equal(fire, goblin.Tile);
        Assert.Equal(1500, goblin.Health);

        hop.To = dry;
        sim.Run(1);
        Assert.Equal(dry, goblin.Tile);
        Assert.True(goblin.Health < 1500);
    }

    [Fact]
    public void TerrainDamageTakesTheHealthRoutinesMultiplierAndRefusals()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState armoured = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(3, 6));
        CreatureState held = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(4, 6));
        CreatureState dragged = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(5, 6));
        CreatureState invulnerable = SpawnOn(db, world, Dk2TerrainFixture.Lava, GoblinId, new TilePos(6, 6));
        armoured.ArmourTicks = 100;
        held.InHand = true;
        dragged.CarriedByCreatureId = armoured.Id;
        invulnerable.InvulnerableTicks = 100;
        world.Tile(4, 6).OwnerPlayerId = Rival;

        new GameSimulation(db, world, 42, [new TerrainHealthStep()]).Run(1);

        Assert.Equal(1450, armoured.Health);
        Assert.Equal(1500, held.Health);
        Assert.Equal(Rival, held.HealthSourcePlayerId);
        Assert.Equal(1500, dragged.Health);
        Assert.Equal(1400, invulnerable.Health);
    }

    private sealed class WatchStep : ICreatureUpdateStep
    {
        private readonly Action<CreatureState> _watch;

        public WatchStep(Action<CreatureState> watch)
        {
            _watch = watch;
        }

        public string Name
        {
            get
            {
                return "watch";
            }
        }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            _watch(creature);
        }
    }

    private sealed class HopStep : ICreatureUpdateStep
    {
        public HopStep(TilePos to)
        {
            To = to;
        }

        public TilePos To { get; set; }

        public string Name
        {
            get
            {
                return "hop";
            }
        }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            creature.PosX = CreatureState.CentreOf(To.X);
            creature.PosY = CreatureState.CentreOf(To.Y);
        }
    }

    [Fact]
    public void DryLandCostsNothing()
    {
        // The control, and it is not idle: 38 of 41 terrains carry no delta at
        // all, so a rule that charged everybody would be wrong nearly always.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Simulation(db, world).Run(Second * 30);

        Assert.Equal(1500, goblin.Health);
    }

    // ---- death ------------------------------------------------------------

    [Fact]
    public void ACreatureAtZeroHealthCollapsesAndDoesNotDieYet()
    {
        // The correction Q99 forced. This used to assert the creature was gone
        // after one second, which was the whole mechanic missing: DK2 gives it
        // CreatureDyingStateDurationSeconds on the floor first.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        var events = new ListEventSink();

        goblin.Health = 0;
        var sim = new GameSimulation(db, world, 42, [new CreatureHealthSystem()]);
        sim.ObserveWith(events);
        sim.Run(Second);

        Assert.Single(world.Creatures);
        Assert.Equal(CreatureActivity.Dying, goblin.Activity);
        Assert.Contains(events.Events, e => e.Kind == "creature_collapsed");
        Assert.DoesNotContain(events.Events, e => e.Kind == "creature_died");
    }

    // ---- the other three gates on the dying window (Q303) -----------------

    /// <summary>A creature carrying <c>DieInstantly</c> that runs out of health <b>out of
    /// doors</b> is gone on the spot: no collapse, no sixty seconds, nothing to rescue.
    /// </summary>
    [Fact]
    public void ADieInstantlyCreatureOutOfDoorsNeverReachesTheFloor()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(6, 6));
        var events = new ListEventSink();

        goblin.DieInstantly = true;
        goblin.Health = 0;
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(events);
        sim.Run(Second);

        // Still a corpse: the gate skips the rescuable window, not the body.
        // Gate one already required GenerateDeadBody to get this far.
        Assert.Equal(CreatureActivity.Dead, goblin.Activity);
        Assert.DoesNotContain(events.Events, e => e.Kind == "creature_collapsed");
        Assert.Contains(events.Events, e => e.Kind == "creature_died");
    }

    /// <summary>And <b>standing in a room changes nothing</b>. DK2 asks the room first, but the
    /// room it asks is the one the creature is <i>attached</i> to (<c>RoomId</c> at
    /// <c>+0x3B9</c>, read at <c>0x004B2F61</c>), written when a room takes a creature in as a
    /// user, not the one under its feet. A creature merely standing in a Treasury is attached
    /// to nothing, so <c>DieInstantly</c> is asked: the Level 2 capture shows a Lord Of The Land
    /// dying outright on the keeper's Lair at tick 3241.</summary>
    [Fact]
    public void ACreatureStandingInARoomItIsNotAttachedToIsStillAskedAboutDieInstantly()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var at = new TilePos(6, 6);
        Paint(db, world, RoomTypeId.Treasury, at, Keeper);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, at);

        goblin.DieInstantly = true;
        goblin.Health = 0;
        Simulation(db, world).Run(Second);

        Assert.Equal(CreatureActivity.Dead, goblin.Activity);
    }

    /// <summary>A Prison refuses the window to the creatures <b>attached</b> to it, its
    /// prisoners, not to anyone who happens to die on its tiles: the gate reads the attached
    /// room (<c>+0x3B9</c>), and a creature is attached to a prison when the prison takes it
    /// in (<c>0x004E5A70</c>). That a non-prisoner is never attached is STRONGLY INFERRED from
    /// those writers, not watched, which is why the name says so.</summary>
    [Fact]
    public void APrisonTileGivesTheWindowToACreatureThatIsNotAPrisoner_Inferred()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var at = new TilePos(6, 6);
        Paint(db, world, RoomTypeId.Prison, at, Rival);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, at);

        Assert.False(PrisonRules.IsImprisoned(goblin));

        goblin.Health = 0;
        Simulation(db, world).Run(Second);

        Assert.Equal(CreatureActivity.Dying, goblin.Activity);
    }

    /// <summary>Possession is the third gate. Nothing in this simulation possesses a
    /// creature, so the rule answers from state that is always zero today — but it is state
    /// we hold, and asserting it now is what keeps the gate honest when possession arrives.
    /// </summary>
    [Fact]
    public void APossessedCreatureDiesWhereItStands()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(6, 6));

        world.Player(Keeper).PossessedCreatureId = goblin.Id;
        goblin.Health = 0;
        Simulation(db, world).Run(Second);

        Assert.Equal(CreatureActivity.Dead, goblin.Activity);
    }

    /// <summary>Three creature types answer <c>DieInstantly</c> true whatever a script asked:
    /// <c>0x0048E110</c> compares the type id against 21, 28 and 29 and returns 1 before it
    /// ever reads the flag. Asserted on the id rather than the name because that is what the
    /// binary compares.</summary>
    [Theory]
    [InlineData(21, true)]    // King Reginald
    [InlineData(28, true)]    // Stone Knight
    [InlineData(29, true)]    // Lord Of The Land
    [InlineData(GoblinId, false)]
    public void ThreeTypesCarryDieInstantlyWithNoFlagSet(byte creatureId, bool expected)
    {
        CreatureDef def = Dk2TerrainFixture.Goblin() with { CreatureId = creatureId };
        var state = new CreatureState { DieInstantly = false };

        Assert.Equal(expected, CreatureDeathRules.DiesInstantly(def, state));
    }

    [Fact]
    public void ACollapsedCreatureLiesThereForSixtySecondsAndThenBecomesACorpseForSixtyMore()
    {
        // Both halves of the owner's pipeline, end to end (Q99, ADR-0063).
        // Until carrying existed the second half could not be built and this
        // test stopped at "and then it is gone".
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        var events = new ListEventSink();

        goblin.Health = 0;
        var sim = new GameSimulation(db, world, 42, [new CreatureStatusSystem(), new CreatureHealthSystem()]);
        sim.ObserveWith(events);

        for (int tick = 0; tick < Second * 5 && goblin.Dk2StateId != CreatureDeathRules.DyingState; tick++)
        {
            sim.Tick();
        }

        Assert.Equal(CreatureDeathRules.DyingState, goblin.Dk2StateId);
        // The rescue window starts after the fall, not at collapse.
        sim.Run(CreatureDeathRules.DyingWindowTicks(db) - Second);
        Assert.Single(world.Creatures);
        Assert.Equal(CreatureActivity.Dying, goblin.Activity);

        // The second the window closes it dies - and a Goblin leaves a body, so
        // it is still on the floor, now as a corpse an imp could bury.
        sim.Run(Second);
        Assert.Contains(events.Events, e => e.Kind == "creature_died");
        Assert.Single(world.Creatures);
        Assert.Equal(CreatureActivity.Dead, goblin.Activity);

        // A fresh sixty seconds, not the remains of the first: the two windows
        // share one field and it is put back to zero at the seam.
        sim.Run(Second * 59);
        Assert.Single(world.Creatures);

        sim.Run(Second);
        Assert.Empty(world.Creatures);
        Assert.Contains(events.Events, e => e.Kind == "corpse_rotted");
    }

    [Fact]
    public void TheDyingWindowIsTheDatabasesAndNotAConstant()
    {
        GameDatabase db = Db;

        Assert.Equal(60, db[VariableTypeId.CreatureDyingStateDurationSeconds]);
        Assert.Equal(Second * 60, CreatureDeathRules.DyingWindowTicks(db));

        // The second timer, which nothing implements: a corpse is an object
        // (M6). Asserted anyway so the number is pinned for the day it is used,
        // and so that two variables sharing a value stays a fact rather than a
        // coincidence someone collapses into one.
        Assert.Equal(60, db[VariableTypeId.DeadBodyDiesAfterSeconds]);
        Assert.Equal(Second * 60, CreatureDeathRules.BodyWindowTicks(db));
    }

    [Fact]
    public void AnImpIsDeadRightAwayAndHasNoLyingState()
    {
        // CONFIRMED (owner): "imps are dead right away, they don't have a lying
        // state." The discriminator is the GenerateDeadBody flag, which an Imp
        // lacks; OpenKeeper tests the same flag before any unconscious handling,
        // so the rule covers all eight bodyless creatures. Placed on its own lair
        // tile on purpose — an Imp regenerates 67 health a second at home, so a
        // collapse deferred by even one second would heal instead of dying.
        GameDatabase db = Db;
        WorldState world = World(db);
        var at = new TilePos(2, 2);
        Paint(db, world, RoomTypeId.Lair, at, Keeper);

        CreatureState imp = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, at);
        imp.Health = 0;
        var events = new ListEventSink();

        var sim = new GameSimulation(db, world, 42, [new CreatureHealthSystem()]);
        sim.ObserveWith(events);
        sim.Run(Second);

        Assert.Empty(world.Creatures);
        Assert.Contains(events.Events, e => e.Kind == "creature_died");
        Assert.DoesNotContain(events.Events, e => e.Kind == "creature_collapsed");
    }

    [Fact]
    public void OwnLandRegenerationIsSuppressedForACreatureThatIsDown()
    {
        // The guard that keeps a collapsed creature on the floor. It no longer
        // has an Imp to protect against — an imp dies outright — but it still
        // has KING REGINALD, who regenerates 400 a second on his own land and
        // *does* leave a body, so he is the creature who would be unkillable at
        // home without this. Asserted on the rule rather than through a system
        // because the fixture has no creature with both properties.
        GameDatabase db = Db;
        WorldState world = World(db);
        var at = new TilePos(2, 2);
        Paint(db, world, RoomTypeId.Lair, at, Keeper);

        CreatureDef imp = db.CreatureById(Dk2TerrainFixture.ImpCreatureId);
        CreatureState state = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, at);

        // Wounded on its own land: the record's 67 over the four turns of a second, 16 a turn
        // (0x00488ADE), and no more than reaches the maximum (0x00488BE9).
        state.Health = 100;
        Assert.Equal(16, CreatureHealthRules.OwnLandRegenPerTurn(world, db, imp, state));
        int max = CreatureLevelRules.MaxHealth(db, imp, state.Level);
        state.Health = max - 5;
        Assert.Equal(5, CreatureHealthRules.OwnLandRegenPerTurn(world, db, imp, state));

        // The block skips only the dying bit (0x00488A73, +0x3E6 bit 21): an Imp does not collapse, so at
        // health below 1 it is healed until the removal walk (ADR-0764).
        state.Health = 0;
        Assert.Equal(16, CreatureHealthRules.OwnLandRegenPerTurn(world, db, imp, state));

        // One DK2's damage call collapses (a body-leaving definition) has the bit already: nothing, whether
        // or not ours has run the collapse yet.
        CreatureDef bodyLeaver = imp with { Flags = imp.Flags | CreatureFlags.GenerateDeadBody };
        Assert.Equal(0, CreatureHealthRules.OwnLandRegenPerTurn(world, db, bodyLeaver, state));

        CreatureDeathRules.Collapse(new StateHookContext(world, db), state);
        Assert.Equal(0, CreatureHealthRules.OwnLandRegenPerTurn(world, db, bodyLeaver, state));
    }

    [Fact]
    public void ADyingCreatureIsNotGivenAHelping()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        goblin.Health = 0;
        GameSimulation sim = Simulation(db, world);
        sim.Run(Second);                        // the collapse is booked at the end of the second
        Assert.True(CreatureDeathRules.IsDying(goblin));

        // Long overdue, but the clock is not asked while it lies on the floor. The stamp keeps
        // the time, so a rescued creature owes the helping at once (eating.md section 3).
        goblin.LastAteTick = -1_000_000;
        sim.Run(Second * 30);
        Assert.Equal(0, goblin.HungerNeed);
    }

    [Fact]
    public void ARescuedCreatureWakesInItsBedAndIsHealedRatherThanCollapsingAgain()
    {
        // The ordering test. Rescue puts the creature in its bed at zero health;
        // the lair heals it before anything asks whether it has collapsed. Swap
        // those two steps in CreatureHealthSystem and this goes red.
        GameDatabase db = Db;
        WorldState world = World(db);
        var bed = new TilePos(5, 5);
        Paint(db, world, RoomTypeId.Lair, bed, Keeper);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, bed);
        Assert.True(LairRules.TryPlaceBedInAnyLair(world, db, goblin));

        goblin.Health = 0;
        var sim = new GameSimulation(db, world, 42, [new CreatureHealthSystem()]);
        sim.Run(Second);
        Assert.Equal(CreatureActivity.Dying, goblin.Activity);

        Assert.True(CreatureDeathRules.Rescue(new StateHookContext(world, db), goblin));
        Assert.Equal(CreatureActivity.Sleeping, goblin.Activity);
        Assert.Equal(0, goblin.Health);              // rescue heals nothing itself

        sim.Run(Second);
        Assert.Equal(100, goblin.Health);            // the lair does, at 100 a second
        Assert.Single(world.Creatures);
    }

    [Fact]
    public void ACreatureWithNoBedCannotBeRescued()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        goblin.Health = 0;
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), goblin));

        // Nowhere to carry it to. Its keeper never built a lair.
        Assert.Equal(-1, LairRules.BedTileIndex(world, db, goblin));
        Assert.False(CreatureDeathRules.Rescue(new StateHookContext(world, db), goblin));
        Assert.Equal(CreatureActivity.Dying, goblin.Activity);
    }

    [Fact]
    public void ACollapsedCreatureKeepsItsBedUntilItActuallyDies()
    {
        // Releasing the bed on collapse would be the obvious tidy-up and would
        // break the rescue: another creature would move into the bed of the one
        // lying on the floor waiting to be carried back to it.
        GameDatabase db = Db;
        WorldState world = World(db);
        var bed = new TilePos(5, 5);
        Paint(db, world, RoomTypeId.Lair, bed, Keeper);

        CreatureState first = world.SpawnCreature(db, GoblinId, Keeper, bed);
        Assert.True(LairRules.TryPlaceBedInAnyLair(world, db, first));
        int held = LairRules.BedTileIndex(world, db, first);

        first.Health = 0;
        var sim = new GameSimulation(
            db, world, 42, [new CreatureSleepSystem(), new CreatureHealthSystem()]);
        sim.Run(Second * 30);

        Assert.Equal(CreatureActivity.Dying, first.Activity);
        Assert.Equal(held, LairRules.BedTileIndex(world, db, first));         // still holds it

        // And the only other tile in a one-tile lair is taken, so a newcomer
        // gets nothing rather than the dying creature's bed.
        CreatureState second = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        Assert.False(LairRules.TryPlaceBedInAnyLair(world, db, second));

        // Death is what frees it - and the body stays on the floor as a
        // corpse for a second sixty seconds (ADR-0063), which is why this
        // asserts the bed rather than the creature's absence.
        sim.Run(CreatureDeathRules.DyingWindowTicks(db) - first.DyingTicks);
        Assert.Equal(CreatureActivity.Dead, first.Activity);
        Assert.False(LairRules.HasBed(world, db, first));
        Assert.True(LairRules.TryPlaceBedInAnyLair(world, db, second));
        Assert.Equal(held, LairRules.BedTileIndex(world, db, second));
    }

    [Fact]
    public void DeathReportsWhetherTheCreatureLeavesABody()
    {
        // The branch that cannot be taken yet: bodies are objects (M6). The
        // flag is read and published so the day it matters, the rule is already
        // sourced from the record rather than invented.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        var events = new ListEventSink();

        goblin.Health = 0;
        var sim = new GameSimulation(db, world, 42, [new CreatureStatusSystem(), new CreatureHealthSystem()]);
        sim.ObserveWith(events);
        for (int tick = 0; tick < Second * 5 && goblin.Dk2StateId != CreatureDeathRules.DyingState; tick++)
        {
            sim.Tick();
        }

        Assert.Equal(CreatureDeathRules.DyingState, goblin.Dk2StateId);
        sim.Run(CreatureDeathRules.DyingWindowTicks(db));

        SimEvent died = events.Events.First(e => e.Kind == "creature_died");
        Assert.Contains("leaves_body=", died.Detail);
    }

    [Fact]
    public void AHealthyCreatureIsNotQuietlyKilledByTheSystemThatCouldKillIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Simulation(db, world).Run(Second * 60);

        Assert.Single(world.Creatures);
    }

    // ---- the sentinel -----------------------------------------------------

    [Fact]
    public void TheNeverSentinelIsShortMaxValue()
    {
        // 32767 in a field wide enough to hold more, so it is a saturated
        // 16-bit value rather than a designed constant — but it means never
        // either way, since 32767 seconds is nine hours.
        Assert.Equal(short.MaxValue, CreatureHealthRules.Never);

        CreatureDef imp = Db.CreatureById(Dk2TerrainFixture.ImpCreatureId);
        Assert.Equal(CreatureHealthRules.Never, imp.HungerRate.Raw / Fp32.One);
        Assert.False(CreatureHealthRules.CanGetHungry(imp));
    }

    // ---- beds, and the whole cycle end to end -----------------------------

    [Fact]
    public void ThreeGoblinsWalkToATwoTileLairTwoBedDownAndTheThirdFindsItFull()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        // Two tiles of lair inside the keeper's own room, so two beds and no
        // more — a lair's capacity is its tile count (Q156).
        Paint(db, world, RoomTypeId.Lair, new TilePos(2, 3), Keeper);
        Paint(db, world, RoomTypeId.Lair, new TilePos(3, 3), Keeper);

        CreatureState first = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 1));
        CreatureState second = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 1));
        CreatureState third = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 1));
        first.SleepDebtTicks = second.SleepDebtTicks = third.SleepDebtTicks = 1;
        first.NextSleepTryTick = second.NextSleepTryTick = third.NextSleepTryTick = GameTick.Zero;

        var sim = new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(), new CreatureSleepSystem(),
        ]);
        sim.ObserveWith(events);

        // Nobody has a bed on the tick they arrive: a bed is walked to, not
        // claimed from across the room (ADR-0060).
        sim.Run(1);
        Assert.False(LairRules.HasBed(world, db, first));
        Assert.Equal(CreatureActivity.SeekingLair, first.Activity);

        sim.Run(Second * 10);

        // One bed each for the two that got there first, on two different
        // tiles, and nothing for the last — which found the room full on
        // arrival and was told so. Which two is geometry: the middle goblin
        // walks straight while the outer two turn first, and the steering
        // mover carries them at DK2's speeds, so the order is not asserted.
        CreatureState[] bedded = [.. new[] { first, second, third }.Where(g => LairRules.HasBed(world, db, g))];
        Assert.Equal(2, bedded.Length);
        Assert.NotEqual(
            LairRules.BedTileIndex(world, db, bedded[0]),
            LairRules.BedTileIndex(world, db, bedded[1]));
        Assert.Equal(2, world.Objects.Count);
        Assert.Contains(events.Events, e =>
            e.Kind == "lair_attempt_failed" && e.Detail.Contains("reason=lair_full"));
    }

    [Fact]
    public void AWoundedGoblinWalksToTheLairBedsDownSleepsAtOnceHealsAndWakesUp()
    {
        // The whole cycle, through the real systems, with the creature starting
        // wounded so that CreatureSleepsWhenBelowPercentHealth puts it to sleep
        // the moment its bed is down rather than after its 240 awake seconds.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        var bed = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, bed, Keeper);

        // A walkable route from the creature to the bed.
        for (int x = 2; x <= 4; x++)
        {
            ref TileState tile = ref world.Tile(x, 4);
            if (tile.TerrainId == Dk2TerrainFixture.LairTerrain)
            {
                continue;
            }

            tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
            tile.OwnerPlayerId = Keeper;
        }

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 4));
        goblin.Health = 300;    // a fifth of 1500, well under the 50% threshold

        var sim = new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(),
            new CreatureSleepSystem(),
            new CreatureHealthSystem(),
        ]);
        sim.ObserveWith(events);
        sim.Run(Second * 30);

        Assert.Contains(events.Events, e => e.Kind == "lair_sought");
        Assert.Contains(events.Events, e => e.Kind == "bed_claimed");
        Assert.Contains(events.Events, e => e.Kind == "fell_asleep");
        Assert.Contains(events.Events, e => e.Kind == "woke_up");

        // It never "went to sleep": it was standing on its bed when the bed
        // went down, and being hurt, it lay down there and then.
        Assert.DoesNotContain(events.Events, e => e.Kind == "going_to_sleep");

        // It woke up WHOLE, not merely better. DK2's state 83 leaves only when the
        // rest need has run out AND health has reached the level-scaled maximum, so
        // nine seconds at 100 a second is not enough from 300 of 1500 and the goblin
        // stays in bed for the twelve it takes (Q403, ADR-0173).
        SimEvent woke = Assert.Single(events.Events, e => e.Kind == "woke_up");
        Assert.Contains("health=1500/1500", woke.Detail);
        Assert.Equal(1500, goblin.Health);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Equal(0, goblin.SleepTicks);
    }

    [Fact]
    public void AWoundedGoblinSleepsPastItsTimeSleepUntilItIsWhole()
    {
        // The refutation half of the rule above, and the thing that changed: the
        // record's TimeSleep is nine seconds, so a time-only wake would have this
        // goblin up and about at t36 with 1200 of 1500. It is still asleep.
        GameDatabase db = Db;
        WorldState world = World(db);

        var bed = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, bed, Keeper);
        for (int x = 2; x <= 4; x++)
        {
            ref TileState tile = ref world.Tile(x, 4);
            if (tile.TerrainId == Dk2TerrainFixture.LairTerrain)
            {
                continue;
            }

            tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
            tile.OwnerPlayerId = Keeper;
        }

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, bed);
        goblin.Health = 300;

        var sim = new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(),
            new CreatureSleepSystem(),
            new CreatureHealthSystem(),
        ]);

        // Long enough to be asleep, and long enough for TimeSleep to have elapsed
        // twice over, but not long enough to have healed 1200.
        sim.Run(Second * 11);
        Assert.Equal(CreatureActivity.Sleeping, goblin.Activity);
        Assert.True(goblin.SleepTicks > SimulationTiming.TicksFromSeconds(db.CreatureById(GoblinId).TimeSleep),
            $"slept {goblin.SleepTicks} ticks, expected past TimeSleep");
        Assert.True(goblin.Health < 1500, $"health is {goblin.Health}, expected still short");

        sim.Run(Second * 10);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Equal(1500, goblin.Health);
    }

    [Fact]
    public void AWoundedGoblinWithNoLairStaysAwakeAndStaysWounded()
    {
        // No lair at all, so no bed, so nowhere to go. In DK2 this is what
        // angerNoLair is for — 100 for a Goblin — and anger does not exist yet
        // (Q105), so the visible consequence is simply that it never recovers.
        GameDatabase db = Db;
        WorldState world = World(db);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.Health = 300;

        new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(),
            new CreatureSleepSystem(),
            new CreatureHealthSystem(),
        ]).Run(Second * 60);

        Assert.Equal(-1, LairRules.BedTileIndex(world, db, goblin));
        Assert.Equal(300, goblin.Health);
        Assert.NotEqual(CreatureActivity.Sleeping, goblin.Activity);
    }

    [Fact]
    public void AWoundedGoblinWithABedWaitsUntilItIsTired()
    {
        // The needs routine's wound branch calls the Sleep job (0x00478023), and with a bed
        // that job routes only while the sleep latch +0x58 is set (0x0046F440): a wound
        // alone does not send a bedded creature to it. TimeAwake is 240 s, so not tired yet.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        var bed = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, bed, Keeper);
        for (int x = 2; x <= 4; x++)
        {
            ref TileState tile = ref world.Tile(x, 4);
            if (tile.TerrainId == Dk2TerrainFixture.LairTerrain)
            {
                continue;
            }

            tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
            tile.OwnerPlayerId = Keeper;
        }

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 4));
        LairRules.PlaceBed(world, db, goblin, (bed.Y * world.Width) + bed.X);
        goblin.Health = 300;
        Assert.True(CreatureHealthRules.ShouldSleepFromWounds(db, db.CreatureById(GoblinId), goblin));

        var sim = new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(),
            new CreatureSleepSystem(),
        ]);
        sim.ObserveWith(events);
        sim.Run(Second * 10);

        Assert.DoesNotContain(events.Events, e => e.Kind == "going_to_sleep");
        Assert.NotEqual(CreatureActivity.Sleeping, goblin.Activity);

        // Tired, it goes, wounded or not.
        goblin.SleepDebtTicks = SimulationTiming.TicksFromSeconds(db.CreatureById(GoblinId).TimeSleep);
        sim.Run(Second * 10);
        Assert.Contains(events.Events, e => e.Kind == "going_to_sleep");
    }

    [Fact]
    public void ABedSoldOutFromUnderACreatureIsGivenUp()
    {
        // A bed is not a promise: the lair can be sold, dug out or taken while
        // its owner is asleep in it. Without this the creature would go on
        // healing on a patch of claimed floor.
        GameDatabase db = Db;
        WorldState world = World(db);
        var events = new ListEventSink();

        var bed = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Lair, bed, Keeper);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, bed);
        goblin.Health = 500;

        var sim = new GameSimulation(db, world, 42, [
            new CreatureStatusSystem(), new CreatureSleepSystem(), new CreatureHealthSystem(),
        ]);
        sim.ObserveWith(events);

        // Two ticks: one to decide on the room it is already standing in, one
        // to test the tile underfoot and put the bed down.
        sim.Run(2);

        Assert.Equal(
            (4 * world.Width) + 4, LairRules.BedTileIndex(world, db, goblin));

        // The lair goes back to plain floor under it.
        RoomRules.Unmake(db, ref world.Tile(bed.X, bed.Y));
        sim.Run(1);

        Assert.Equal(-1, LairRules.BedTileIndex(world, db, goblin));
        Assert.Contains(events.Events, e => e.Kind == "bed_lost");
    }

    [Fact]
    public void ADeadCreaturesBedIsFreedForSomebodyElse()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        // One lair tile in the keeper's own room, a walk away.
        var bed = new TilePos(3, 3);
        Paint(db, world, RoomTypeId.Lair, bed, Keeper);

        CreatureState first = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        LairRules.PlaceBed(world, db, first, world.TileIndex(bed));
        var sim = new GameSimulation(db, world, 42, [
            new CreatureMovementSystem(), new CreatureSleepSystem(), new CreatureHealthSystem(),
        ]);
        sim.Run(Second * 5);
        Assert.True(LairRules.HasBed(world, db, first));

        // It dies, and the one bed in the lair has to become available again, or a
        // lair silently loses a tile every time somebody dies. Zero health is not
        // death: CreatureDyingStateDurationSeconds runs first (Q99) and the bed
        // stays held for that window, because the rescue path carries the creature
        // back to it. A bed is walked to, so the newcomer notices the freed tile
        // at its next idle decision — hence a run longer than the dying window.
        first.Health = 0;
        CreatureState second = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 3));
        second.SleepDebtTicks = 1;

        // Sixty seconds of dying, an idle re-evaluation, and the walk onto the freed tile: the
        // steering mover's final approach settles onto the centre over a few ticks, so a
        // sixty-five second window ends with the goblin still approaching.
        sim.Run(Second * 70);

        // Dead, and lying there as a corpse - the bed is what death frees, not
        // the tile the body is on (ADR-0063).
        Assert.Equal(CreatureActivity.Dead, first.Activity);
        Assert.False(LairRules.HasBed(world, db, first));
        Assert.True(
            LairRules.HasBed(world, db, second),
            "the dead creature's bed was never freed");
    }

    [Fact]
    public void AnImpIsNeverDrivenBySleepEvenIfItSomehowGotABed()
    {
        // The worker guard is explicit rather than incidental. An imp is
        // excluded because it is a worker, not merely because its record
        // happens to say LairObjectId 0.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Lair, new TilePos(4, 4), Keeper);

        CreatureState imp = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));
        // Handed a Goblin's bed, because an imp has no bed of its own to be
        // handed: its LairObjectId is 0 and there is no object to place. That
        // is the point of the test — the guard is the worker flag, so an imp
        // sitting in a bed it could never have owned still must not sleep.
        ObjectState bed = world.SpawnObject(
            db, Dk2TerrainFixture.GoblinBedObjectId, Keeper, (4 * world.Width) + 4);
        bed.CreatureId = imp.Id;

        new GameSimulation(db, world, 42, [new CreatureSleepSystem()]).Run(Second * 300);

        Assert.Equal(CreatureActivity.Idle, imp.Activity);
        Assert.Equal(0, imp.SleepDebtTicks);
    }
}
