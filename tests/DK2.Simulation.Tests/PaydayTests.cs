// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>
/// Payday — the wage bill, and the walk to collect it (ADR-0078,
/// docs/research/payday.md).
///
/// <para>The assertions worth keeping honest are the two that make payday a
/// mechanic rather than an accounting entry: <b>wages accumulate</b>, so a
/// keeper who cannot pay builds a debt that compounds; and <b>the gold comes
/// off the tile the creature is standing on</b>, so payday can fail while the
/// keeper still has money.</para>
/// </summary>
public class PaydayTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte ImpId = Dk2TerrainFixture.ImpCreatureId;
    private const byte GoblinId = 7;

    /// <summary>The claimed 3x3 room the fixture map puts in the corner.</summary>
    private static readonly TilePos Floor = new TilePos(2, 2);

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
        db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
    }

    /// <summary>
    /// Payday and movement only. Everything else is left out so a test that
    /// measures a wage is not also measuring hunger, anger or the imp supply.
    /// </summary>
    private static GameSimulation Simulation(
        GameDatabase db, WorldState world, ListEventSink? sink = null)
    {
        var sim = new GameSimulation(db, world, seed: 42,
            [new CreatureMovementSystem(), new PaydaySystem()]);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    /// <summary>Turns one tile of the keeper's room into a treasury holding gold.</summary>
    private static TilePos Treasury(WorldState world, TilePos at, int gold)
    {
        ref TileState tile = ref world.Tile(at.X, at.Y);
        tile.TerrainId = Dk2TerrainFixture.TreasuryTerrain;
        tile.OwnerPlayerId = Keeper;
        tile.GoldHeld = gold;
        return at;
    }

    /// <summary>Runs to just past the first payday.</summary>
    private static void RunToFirstPayday(GameSimulation sim, GameDatabase db, int extraTicks = 40)
    {
        int ticks = PaydayRules.FirstPaydayTicks(db) + extraTicks;
        for (int i = 0; i < ticks; i++)
        {
            sim.Tick(InputFrame.Empty);
        }
    }

    // ---- the clock --------------------------------------------------------

    [Fact]
    public void TheFirstPaydayIsTenMinutesInRatherThanAtZero()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        GameSimulation sim = Simulation(db, world);

        // One tick short of TimeBeforeFirstPayDaySeconds: nobody is owed a
        // thing. A level does not open with the dungeon on strike.
        for (int i = 0; i < PaydayRules.FirstPaydayTicks(db); i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(0, goblin.WageOwed);

        sim.Tick(InputFrame.Empty);
        Assert.Equal(500, goblin.WageOwed);
    }

    [Fact]
    public void AGoblinIsOwedItsRecordsPayAndAnImpIsOwedNothing()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, new TilePos(1, 1));
        GameSimulation sim = Simulation(db, world);

        RunToFirstPayday(sim, db);

        // The Goblin's record says pay=500. The Imp's says pay=0, which is why
        // no rule in PaydayRules names the imp: it falls out of the data.
        Assert.Equal(500, goblin.WageOwed);
        Assert.Equal(0, imp.WageOwed);
    }

    [Fact]
    public void AVeteranCostsMoreThanARecruit()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState recruit = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        CreatureState veteran = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 1));
        veteran.Level = 10;

        GameSimulation sim = Simulation(db, world);
        RunToFirstPayday(sim, db);

        // The shipped level table's Pay row runs to 250% at level 10, and this
        // is its first consumer in the project - the row has been parsed since
        // variables were first read and looked at by nothing (Q119).
        Assert.Equal(500, recruit.WageOwed);
        Assert.Equal(1250, veteran.WageOwed);
    }

    [Fact]
    public void WagesAccumulateAcrossPaydaysTheKeeperCannotMeet()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        GameSimulation sim = Simulation(db, world);

        // No treasury anywhere, so nothing is ever collected.
        RunToFirstPayday(sim, db);
        Assert.Equal(500, goblin.WageOwed);

        for (int i = 0; i < PaydayRules.IntervalTicks(db); i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        // The original's accrual ADDS to the field rather than assigning it, so
        // a debt compounds instead of resetting. This is the whole reason
        // payday is worth having: it is a keeper's running failure, not a tick.
        Assert.Equal(1000, goblin.WageOwed);
    }

    [Fact]
    public void GetPaidIsSpentWhetherOrNotItWasNeeded()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.GetPaid = true;

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        RunToFirstPayday(sim, db);

        // Not "paid early and skipped": the payday does not happen for this
        // creature at all, and the ticket is gone.
        Assert.Equal(0, goblin.WageOwed);
        Assert.False(goblin.GetPaid);
        Assert.Contains(sink.Events, e => e.Kind == "payday" && e.Detail.Contains("skipped=1"));

        // And the next one bills it normally.
        for (int i = 0; i < PaydayRules.IntervalTicks(db); i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(500, goblin.WageOwed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CallToArmsSkipsTheWageAndPreservesThePaydayExemption(bool bannerOn)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState fighter = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        CreatureState excused = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 1));
        excused.GetPaid = true;
        world.Player(Keeper).CallToArms.On = bannerOn;
        fighter.HeedingCallToArms = !bannerOn;
        excused.HeedingCallToArms = !bannerOn;
        GameTick firstPayday = world.Player(Keeper).NextPaydayTick;
        int intervalTicks = PaydayRules.IntervalTicks(db);
        GameSimulation sim = Simulation(db, world);

        RunToFirstPayday(sim, db);

        Assert.Equal(0, fighter.WageOwed);
        Assert.Equal(0, excused.WageOwed);
        Assert.True(excused.GetPaid);
        Assert.Equal(firstPayday, world.Player(Keeper).LastPaydayTick);
        Assert.Equal(firstPayday.Value + intervalTicks, world.Player(Keeper).NextPaydayTick.Value);

        world.Player(Keeper).CallToArms.On = false;
        fighter.HeedingCallToArms = false;
        excused.HeedingCallToArms = false;
        sim.Run(intervalTicks);

        Assert.Equal(500, fighter.WageOwed);
        Assert.Equal(0, excused.WageOwed);
        Assert.False(excused.GetPaid);
    }

    /// <summary>The clock is armed by the keeper's first non-worker (<c>0x004BE330</c>, called
    /// from the constructor at <c>0x0048795E</c>), so imps alone never bring a payday.</summary>
    [Fact]
    public void AKeeperWithOnlyImpsIsNeverBilledAndItsFirstGoblinStartsTheClock()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, new TilePos(1, 1));
        GameSimulation sim = Simulation(db, world);

        RunToFirstPayday(sim, db, extraTicks: 100);
        Assert.Equal(0, world.Player(Keeper).NextPaydayTick.Value);

        long arrived = world.CurrentTick.Value;
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        Assert.Equal(arrived + PaydayRules.FirstPaydayTicks(db), world.Player(Keeper).NextPaydayTick.Value);
        Assert.Equal(arrived, world.Player(Keeper).LastPaydayTick.Value);

        for (int i = 0; i < PaydayRules.FirstPaydayTicks(db); i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(0, goblin.WageOwed);
        sim.Tick(InputFrame.Empty);
        Assert.Equal(500, goblin.WageOwed);
        Assert.Equal(0, imp.WageOwed);
        Assert.Equal(sim.CurrentTick.Value - 1, world.Player(Keeper).LastPaydayTick.Value);
    }

    /// <summary>The hero and the neutral player have no payday (<c>0x0050A7A6</c>-<c>0x0050A7BA</c>): their armed clocks
    /// fire nothing, and a hero who changes sides afterwards is owed nothing for its time as an enemy.</summary>
    [Fact]
    public void TheHeroAndNeutralPlayersHaveNoPayday()
    {
        GameDatabase db = Db;
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        CreatureState hero = world.SpawnCreature(db, GoblinId, PlayerIds.Good, new TilePos(1, 1));
        CreatureState neutral = world.SpawnCreature(db, GoblinId, PlayerIds.Neutral, new TilePos(1, 2));
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        long heroDue = world.Player(PlayerIds.Good).NextPaydayTick.Value, neutralDue = world.Player(PlayerIds.Neutral).NextPaydayTick.Value;
        Assert.NotEqual(0, heroDue);
        Assert.NotEqual(0, neutralDue);

        RunToFirstPayday(Simulation(db, world), db, extraTicks: 40);

        Assert.Equal(500, goblin.WageOwed);
        Assert.Equal(0, hero.WageOwed);
        Assert.Equal(0, neutral.WageOwed);
        Assert.Equal(heroDue, world.Player(PlayerIds.Good).NextPaydayTick.Value);
        Assert.Equal(neutralDue, world.Player(PlayerIds.Neutral).NextPaydayTick.Value);
        Assert.DoesNotContain(world.Messages.Entries, m => m.PlayerId == PlayerIds.Good || m.PlayerId == PlayerIds.Neutral);

        world.ChangeCreatureOwner(db, hero, Keeper);
        Assert.Equal(0, hero.WageOwed);
    }

    /// <summary>DK2's owner change arms the new owner's clock as well (<c>0x0048D24E</c>).</summary>
    [Fact]
    public void ACreatureChangingHandsStartsItsNewKeepersClock()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, PlayerIds.Neutral, Floor);
        Assert.Equal(0, world.Player(Keeper).NextPaydayTick.Value);

        world.ChangeCreatureOwner(db, goblin, Keeper);

        Assert.Equal(world.CurrentTick.Value + PaydayRules.FirstPaydayTicks(db),
            world.Player(Keeper).NextPaydayTick.Value);
    }

    /// <summary>The constructor sets <c>GetPaid</c> when fewer than <c>PayDayCutOffTimeSeconds</c>
    /// turns (120, compared raw) remain before payday (<c>0x0048750C</c>).</summary>
    [Fact]
    public void ACreatureMadeInTheLastHundredTwentyTurnsBeforePaydaySkipsIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnCreature(db, GoblinId, Keeper, Floor);
        GameSimulation sim = Simulation(db, world);

        long deadline = world.Player(Keeper).NextPaydayTick.Value;
        while (world.CurrentTick.Value < deadline - 120)
        {
            sim.Tick(InputFrame.Empty);
        }

        CreatureState onTheEdge = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 1));
        sim.Tick(InputFrame.Empty);
        CreatureState late = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 2));

        Assert.False(onTheEdge.GetPaid);
        Assert.True(late.GetPaid);

        while (world.CurrentTick.Value <= deadline)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(500, onTheEdge.WageOwed);
        Assert.Equal(0, late.WageOwed);
    }

    /// <summary>DK2's <c>SkipNextPayment</c> (<c>+0x3EA</c> bit 5), which dropped gold sets: the
    /// next collection decision is skipped and spends it, the one after walks, and the wage is
    /// never touched (<c>0x00472320</c>, hand-drop-earmark.md §9).</summary>
    [Fact]
    public void SkipNextPaymentSkipsOneWalkToTheTreasuryAndNotTheWage()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        goblin.WageOwed = 500;
        goblin.SkipNextPayment = true;

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick(InputFrame.Empty);

        Assert.False(goblin.SkipNextPayment);
        Assert.Equal(500, goblin.WageOwed);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "wages_sought");

        int retry = NeedRules.RetryTurns * SimulationTiming.OriginalTickPeriodTicks;
        for (int i = 0; i < retry + 1; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Contains(sink.Events, e => e.Kind == "wages_sought");
    }

    // ---- collecting -------------------------------------------------------

    [Fact]
    public void AGoblinWalksToTheTreasuryAndTakesItsWagesOffTheFloor()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        TilePos vault = Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        RunToFirstPayday(sim, db, extraTicks: 200);

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(vault, goblin.Tile);

        // Off the tile, not off a player counter - DK2 has none (ADR-0015), and
        // payday is the strongest confirmation of that this project has.
        Assert.Equal(1500, world.Tile(vault.X, vault.Y).GoldHeld);
        Assert.Contains(sink.Events, e => e.Kind == "paid" && e.Detail.Contains("took=500"));
        // The whole wage taken floats up from the creature, for its keeper (0x0047281E).
        ViewEffectRequest shown = Assert.Single(sink.Events, e => e.EffectRequest?.Amount.HasValue == true).EffectRequest!.Value;
        Assert.Equal((500, new PlayerId(Keeper), vault), ((int)shown.Amount!, shown.Owner, shown.Tile));

        // And half of it is the creature's own now, the other half gone (ADR-0187).
        Assert.Equal(250, goblin.GoldHeld);
    }

    [Fact]
    public void TheClockSetsACreditedCreatureOffAtOnce_WhateverTheNeedsRoutinesRetryStamp()
    {
        // payday.md §2: the clock 0x004BE1A0 calls the collect decision 0x00472320 itself for each
        // creature it credits; the every-fourth-turn stamp is the needs routine's (0x00477F69). The
        // turn calls the clock (0x0050A7BE) before the creature sweep (0x0050A7D7), so the walk's
        // first steering step runs on the payday tick too; this Goblin faces away from the treasury,
        // so that step turns it.
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var sim = new GameSimulation(db, world, seed: 42,
            [new CreatureUpdateSystem(new PaydaySystem(), new CreatureMovementSystem())]);
        for (int i = 0; i < PaydayRules.FirstPaydayTicks(db); i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        goblin.NextPayTryTick = sim.CurrentTick.Value + 100;
        int heading = goblin.Heading;

        sim.Tick(InputFrame.Empty);

        Assert.Equal(500, goblin.WageOwed);
        Assert.Equal(CreatureActivity.SeekingWages, goblin.Activity);
        Assert.NotEqual(heading, goblin.Heading);
    }

    [Fact]
    public void ACreatureWhoseHappyTableHoldsDrinkGoesFromItsWagesStraightToTheCasino()
    {
        // State 189's tail (Q421): after a take, the happy table is walked for job 9 and the
        // Drink handler called, which walks in 7 to resume in 145. Shipped, only heroes carry
        // Drink there (King Reginald and Lord of the Land at 100%); this is a Goblin with one.
        CreatureDef drinker = Dk2TerrainFixture.Goblin() with
        {
            CreatureId = 40, Name = "Drinker", HappyJobs = [new CreatureJobPreference(JobType.Drink, 0, 0, 100)],
        };
        GameDatabase db = Dk2TerrainFixture.Database(drinker);
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        RoomRules.Place(db, ref world.Tile(3, 1), db.Room(RoomTypeId.Casino), Keeper);
        Dk2TerrainFixture.Furnish(db, world, RoomTypeId.Casino, new TilePos(3, 1), Keeper);
        RoomRules.Place(db, ref world.Tile(2, 1), db.Room(RoomTypeId.Casino), Keeper);   // a tile for the walk (0x004E4C10)
        CreatureState paid = world.SpawnCreature(db, 40, Keeper, Floor);

        var sink = new ListEventSink();
        RunToFirstPayday(Simulation(db, world, sink), db, extraTicks: 200);

        Assert.Equal(250, paid.GoldHeld);
        Assert.Equal(JobType.Drink, paid.CurrentJob);
        Assert.Equal(7, paid.Dk2StateId);  // the room walk
        Assert.Equal(JobRules.StateFor(JobType.Drink), paid.UtilityNewState);
        Assert.Contains(sink.Events, e => e.Kind == "job_taken"
            && e.Detail.Contains("job=Drink") && e.Detail.Contains("how=paid"));

        // And the walk starts from 189 itself, not through idle.
        Assert.Equal(PaydayRules.TakeItState, paid.StateBeforeUtilityState);
    }

    [Fact]
    public void APaidGoblinWithNoDrinkInItsHappyTableGoesIdle()
    {
        // The Goblin's happy table is Train alone, so 189 returns 0 even with a casino there.
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        RoomRules.Place(db, ref world.Tile(3, 1), db.Room(RoomTypeId.Casino), Keeper);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        RunToFirstPayday(Simulation(db, world), db, extraTicks: 200);

        Assert.Equal(250, goblin.GoldHeld);
        Assert.Equal(JobType.None, goblin.CurrentJob);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
    }

    [Fact]
    public void HalfAWageGoesInThePurseAndWhatDoesNotFitIsLost()
    {
        // 0x0048AE70(taken / 2): the purse stops at the level-scaled MaxGoldHeld, 5000
        // for a level-1 Goblin, so 4900 plus half of 500 is 5000 and 150 is lost.
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.GoldHeld = 4900;

        var sink = new ListEventSink();
        RunToFirstPayday(Simulation(db, world, sink), db, extraTicks: 200);

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(5000, goblin.GoldHeld);
        Assert.Contains(sink.Events, e => e.Kind == "paid" && e.Detail.Contains("pocketed=100"));
    }

    [Fact]
    public void AKeeperWithATreasuryAndNoGoldInItCannotPay()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), gold: 0);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        RunToFirstPayday(sim, db, extraTicks: 200);

        // The original will not walk to an empty room, and says so with a
        // different message from the one it uses when there is no treasury at
        // all - a keeper who has spent everything has a different problem from
        // one who has not dug a vault.
        Assert.Equal(500, goblin.WageOwed);
        Assert.Contains(sink.Events, e =>
            e.Kind == "wages_unreachable" && e.Detail.Contains("reason=treasury_empty"));
    }

    [Fact]
    public void AKeeperWithNoTreasuryAtAllSaysSoDifferently()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnCreature(db, GoblinId, Keeper, Floor);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        RunToFirstPayday(sim, db, extraTicks: 200);

        Assert.Contains(sink.Events, e =>
            e.Kind == "wages_unreachable" && e.Detail.Contains("reason=no_treasury"));
    }

    /// <summary>A search that finds no gold posts its message and counts nothing (<c>0x00472390</c> returns 0),
    /// so the creature asks again every fourth turn for as long as it is owed.</summary>
    [Fact]
    public void ACreatureThatFindsNoGoldKeepsAskingAndCountsNoFailedAttempt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), gold: 0);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        goblin.WageOwed = 500;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        sim.Run(40);

        Assert.Equal(10, sink.Events.Count(e => e.Kind == "wages_unreachable"));
        Assert.Equal(0, goblin.PayAttemptsFailed);
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
    }

    /// <summary>State 189 raises the count when it takes nothing (<c>0x004727CA</c>), the decision stops at two
    /// (<c>0x00472347</c>), and the next payday clears it.</summary>
    [Fact]
    public void TwoEmptyTakesStopTheTriesUntilTheNextPayday()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        TilePos vault = Treasury(world, new TilePos(1, 3), gold: 0);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.WageOwed = 500;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        for (int take = 1; take <= 2; take++)
        {
            // The gold goes while it walks, so the Treasury underfoot is empty when 189 runs.
            world.Tile(vault.X, vault.Y).GoldHeld = 1000;
            for (int t = 0; t < 40 && goblin.Dk2StateId != PaydayRules.TakeItState; t++)
            {
                sim.Tick();
            }

            Assert.Equal(PaydayRules.TakeItState, goblin.Dk2StateId);
            world.Tile(vault.X, vault.Y).GoldHeld = 0;
            sim.Tick();
            Assert.Equal(take, goblin.PayAttemptsFailed);
            Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        }

        world.Tile(vault.X, vault.Y).GoldHeld = 1000;
        sim.Run(40);
        Assert.Equal(500, goblin.WageOwed);

        world.Player(Keeper).NextPaydayTick = new GameTick(world.CurrentTick.Value + 1);
        sim.Run(60);
        Assert.Equal(0, goblin.PayAttemptsFailed);
        Assert.Equal(0, goblin.WageOwed);
    }

    /// <summary>The decision sets 187 before anything is looked for, which takes the creature off its job
    /// (<c>0x00472376</c>); with no gold it stands idle rather than working on.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2000)]
    public void TheDecisionTakesACreatureOffItsJobWhetherOrNotThereIsGold(int gold)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), gold);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        StatePlacement.Place(goblin, 108);
        goblin.CurrentJob = JobType.Train;
        goblin.WageOwed = 500;
        Assert.True(NeedRules.IsAtAJob(goblin));

        Simulation(db, world).Tick();

        Assert.Equal(JobType.None, goblin.CurrentJob);
        Assert.Equal(gold == 0 ? CreatureStateMachine.Idle : 6, goblin.Dk2StateId);
    }

    /// <summary>The clock calls the decision itself (<c>0x004BE22C</c>): the needs routine's busy test, which a fresh
    /// drop or fear answers, is not asked, and a set skip flag is spent.</summary>
    [Fact]
    public void ThePaydayClockSetsOffACreatureTheNeedsRoutineWouldCallBusy()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 5000);
        CreatureState busy = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        CreatureState skipping = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 1));
        GameSimulation sim = Simulation(db, world);
        sim.Tick();
        busy.PickupTick = world.CurrentTick.Value;
        busy.DroppedOnARoom = true;
        busy.NextPayTryTick = skipping.NextPayTryTick = 1000;
        skipping.SkipNextPayment = true;
        Assert.True(NeedRules.IsBusy(world, busy, world.CurrentTick.Value));
        world.Player(Keeper).NextPaydayTick = world.CurrentTick;

        sim.Tick();

        Assert.Equal(CreatureActivity.SeekingWages, busy.Activity);
        Assert.False(skipping.SkipNextPayment);
        Assert.Equal(500, skipping.WageOwed);
        Assert.NotEqual(CreatureActivity.SeekingWages, skipping.Activity);
    }

    /// <summary>What <c>0x00476D30</c> refuses the clock: a creature asleep keeps its bed, and a rebel counting down
    /// (DK2's state 271) is not sent for wages. A creature at a job is taken off it.</summary>
    [Theory]
    [InlineData(LairRules.SleepingState, false, false)]
    [InlineData(CreatureStateMachine.Idle, true, false)]
    [InlineData(108, false, true)]
    [InlineData(CreatureStateMachine.Idle, false, true)]
    public void ThePaydayClockSetsOffOnlyACreatureWhoseStateAdmitsIt(int state, bool rebel, bool goes)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 5000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.NextPayTryTick = 1000;
        StatePlacement.Place(goblin, state);
        goblin.CurrentJob = state == 108 ? JobType.Train : JobType.None;
        goblin.RebelCountdownTicks = rebel ? 30 : 0;
        world.Player(Keeper).NextPaydayTick = new GameTick(1);

        Simulation(db, world).Run(2);

        Assert.Equal(500, goblin.WageOwed);
        Assert.Equal(goes, goblin.Activity == CreatureActivity.SeekingWages);
        if (!goes)
        {
            Assert.Equal(state, goblin.Dk2StateId);
        }

        Assert.Equal(JobType.None, goblin.CurrentJob);
    }

    /// <summary>State 189 with nothing owed returns 0 before it withdraws (<c>0x0047279B</c>): no attempt counted.</summary>
    [Fact]
    public void ATakeWithNothingOwedCountsNoFailedAttempt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        TilePos vault = Treasury(world, Floor, 1000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        StatePlacement.Place(goblin, PaydayRules.TakeItState);

        Simulation(db, world).Tick();

        Assert.Equal(0, goblin.PayAttemptsFailed);
        Assert.Equal(1000, world.Tile(vault.X, vault.Y).GoldHeld);
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
    }

    /// <summary>The clock only sets 187; each creature searches in its own update, newest first
    /// (<c>0x00472390</c>), so the newest takes the turn's first draws.</summary>
    [Fact]
    public void OnPaydayTheNewestCreatureDrawsItsPlaceInTheTreasuryFirst()
    {
        GameDatabase db = Db;

        TilePos NewestsTarget(bool theOlderIsPaidToo)
        {
            WorldState world = World(db);
            for (int x = 2; x <= 4; x++)
            {
                Treasury(world, new TilePos(x, 2), 2000);
            }

            CreatureState older = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 3));
            older.NextPayTryTick = 1000;
            older.GetPaid = !theOlderIsPaidToo;

            CreatureState newest = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 3));
            newest.NextPayTryTick = 1000;
            world.Player(Keeper).NextPaydayTick = new GameTick(1);
            var sim = new GameSimulation(db, world, new SimRandom(new Dk2Lcg(42)), [new PaydaySystem()]);
            sim.Run(2);
            Assert.Equal(CreatureActivity.SeekingWages, newest.Activity);
            return newest.Destination;
        }

        Assert.Equal(NewestsTarget(false), NewestsTarget(true));
    }

    [Fact]
    public void ATreasuryTooPoorToPayInFullLeavesTheRestOwed()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        TilePos vault = Treasury(world, new TilePos(1, 3), 200);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        GameSimulation sim = Simulation(db, world);
        RunToFirstPayday(sim, db, extraTicks: 300);

        // It takes what is there and stays owed the rest, which is what makes
        // the debt in WagesAccumulate... reachable in play rather than only
        // when a keeper has no vault at all.
        Assert.Equal(0, world.Tile(vault.X, vault.Y).GoldHeld);
        Assert.Equal(300, goblin.WageOwed);
        Assert.Equal(100, goblin.GoldHeld);
    }

    /// <summary>State 189's withdrawal (<c>0x004F4510</c>) starts at the tile underfoot and goes
    /// round the whole room, so a thin tile of a full treasury still pays in full (Q435).</summary>
    [Fact]
    public void AWageComesFromTheWholeTreasury_NotJustTheTileUnderfoot()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        TilePos thin = Treasury(world, new TilePos(2, 3), 200);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        GameSimulation sim = Simulation(db, world);
        RunToFirstPayday(sim, db, extraTicks: 300);

        Assert.Equal(thin, goblin.Tile);
        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(0, world.Tile(2, 3).GoldHeld);
        Assert.Equal(1700, world.Tile(1, 3).GoldHeld);
    }

    /// <summary>189 first asks whether the tile is its keeper's treasury or heart
    /// (<c>0x004539B0</c>, types 1 and 5); a vault lost to another keeper during the walk pays
    /// nothing and costs no attempt.</summary>
    [Fact]
    public void AVaultLostDuringTheWalkPaysNothing_AndCostsNoAttempt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        TilePos vault = Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        int limit = PaydayRules.FirstPaydayTicks(db) + 400;
        while (goblin.UtilityNewState != PaydayRules.ArrivingState && sim.World.CurrentTick.Value < limit)
        {
            sim.Tick();
        }

        Assert.Equal(PaydayRules.ArrivingState, goblin.UtilityNewState);
        world.Tile(vault.X, vault.Y).OwnerPlayerId = PlayerIds.Neutral;
        while (!sink.Events.Any(e => e.Kind == "wages_not_here") && sim.World.CurrentTick.Value < limit)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "wages_not_here");
        Assert.Equal(2000, world.Tile(vault.X, vault.Y).GoldHeld);
        Assert.Equal(0, goblin.PayAttemptsFailed);
    }

    /// <summary>A keeper's first Treasury is bought out of its Heart (ADR-0015), so one without a vault still has
    /// somewhere for wages to come from: 187 admits room type 5 beside type 1. The Heart is path-tested at its first
    /// tile plus one on each axis (<c>0x004E45D0</c>), which a one-tile Heart has not.</summary>
    [Fact]
    public void TheDungeonHeartPaysWagesToo()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        for (int y = 3; y <= 9; y++)
        {
            for (int x = 2; x <= 10; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                bool inHeart = x is >= 4 and <= 8 && y is >= 4 and <= 8;
                tile.TerrainId = inHeart ? Dk2TerrainFixture.DungeonHeartTerrain : Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        world.Tile(4, 4).GoldHeld = 900;
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 6));
        goblin.WageOwed = 500;

        Simulation(db, world).Run(200);

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(400, world.Tile(4, 4).GoldHeld);
    }

    /// <summary>The payroll predicate <c>0x00491A70</c>: a captive, a creature at a torture device or a pit fighter
    /// is off its keeper's payroll only while it holds a place in another keeper's room.</summary>
    [Theory]
    [InlineData(PrisonRules.DecidingState, false, PlayerIds.Neutral, 0)]
    [InlineData(PrisonRules.DecidingState, false, Keeper, 500)]
    [InlineData(PrisonRules.DecidingState, false, null, 500)]
    [InlineData(TortureRules.TorturedState, false, PlayerIds.Neutral, 0)]
    [InlineData(TortureRules.TorturedState, false, Keeper, 500)]
    [InlineData(126, false, PlayerIds.Neutral, 0)]
    [InlineData(136, false, PlayerIds.Neutral, 0)]
    [InlineData(CreatureStateMachine.Idle, true, PlayerIds.Neutral, 0)]
    [InlineData(CreatureStateMachine.Idle, true, Keeper, 500)]
    [InlineData(CreatureStateMachine.Idle, true, null, 500)]
    [InlineData(CreatureStateMachine.Idle, false, PlayerIds.Neutral, 500)]
    public void ACaptiveOrPitFighterIsPaidUnlessItHoldsAnotherKeepersPlace(int state, bool fighter, byte? roomOwner, int wage)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        ref TileState tile = ref world.Tile(Floor.X, Floor.Y);
        tile.TerrainId = Dk2TerrainFixture.PrisonTerrain;
        tile.OwnerPlayerId = roomOwner ?? Keeper;
        CreatureState creature = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        StatePlacement.Place(creature, state);
        creature.CombatPitFighter = fighter;
        creature.PrisonOwnerPlayerId = roomOwner ?? Keeper;
        creature.HeldPlace = roomOwner is null
            ? RoomPlace.None
            : new RoomPlace((Floor.Y * world.Width) + Floor.X, RoomCapacityRules.Units);
        world.Player(Keeper).NextPaydayTick = new GameTick(1);

        Simulation(db, world).Run(2);

        Assert.Equal(wage, creature.WageOwed);
        Assert.Equal(state, creature.Dk2StateId); // bound to a keeper, the decision leaves it where it is
    }

    /// <summary>The category is asked through a walk (<c>0x00478050</c>): a captive crossing the cell is still one.</summary>
    [Theory]
    [InlineData(PlayerIds.Neutral, 0)]
    [InlineData(Keeper, 500)]
    public void ACaptiveWalkingInAnotherKeepersPrisonIsCreditedNoWage(byte jailer, int wage)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        ref TileState tile = ref world.Tile(Floor.X, Floor.Y);
        tile.TerrainId = Dk2TerrainFixture.PrisonTerrain;
        tile.OwnerPlayerId = jailer;
        CreatureState captive = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        StatePlacement.Place(captive, PrisonRules.DecidingState);
        CreatureStateMachine.BeginTravel(DetachedHooks.Context, captive, 6, PrisonRules.DecidingState);
        captive.PrisonOwnerPlayerId = jailer;
        captive.HeldPlace = new RoomPlace((Floor.Y * world.Width) + Floor.X, RoomCapacityRules.Units);
        Assert.Equal(6, captive.Dk2StateId);
        world.Player(Keeper).NextPaydayTick = new GameTick(1);

        Simulation(db, world).Run(2);

        Assert.Equal(wage, captive.WageOwed);
    }

    /// <summary>DK2's damage call makes the collapse at once, so a creature struck down this turn has its dying bit
    /// before the clock (<c>0x00491A73</c>); ours has only booked it.</summary>
    [Fact]
    public void ACreatureStruckDownThisTurnIsCreditedNoWage()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState creature = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        creature.CollapseDue = true;
        world.Player(Keeper).NextPaydayTick = new GameTick(1);

        Simulation(db, world).Run(2);

        Assert.Equal(0, creature.WageOwed);
    }

    /// <summary>193, joining at the Portal, is credited and left where it is (<c>0x00472366</c>).</summary>
    [Fact]
    public void ACreatureJoiningAtThePortalOnPaydayIsNotSentForItsWage()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 5000);
        CreatureState creature = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        creature.NextPayTryTick = 1000;
        StatePlacement.Place(creature, PortalRules.JoiningState);
        world.Player(Keeper).NextPaydayTick = new GameTick(1);

        Simulation(db, world).Run(2);

        Assert.Equal(500, creature.WageOwed);
        Assert.Equal(PortalRules.JoiningState, creature.Dk2StateId);
    }

    [Fact]
    public void ADyingCreatureIsCreditedNoWage()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState creature = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        StatePlacement.Place(creature, CreatureDeathRules.DyingState);
        world.Player(Keeper).NextPaydayTick = new GameTick(1);

        Simulation(db, world).Run(2);

        Assert.Equal(0, creature.WageOwed);
    }

    /// <summary>187 returning 0 ends the turn in state 1 (<c>0x004772B7</c>): idle's own handler, which would find
    /// this Goblin a place to train, waits for the next.</summary>
    [Fact]
    public void ACreatureThatFoundNoGoldTakesNoJobInTheSameTurn()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        goblin.WageOwed = 500;
        var sim = new GameSimulation(db, world, seed: 42,
            [new CreatureMovementSystem(), new PaydaySystem(), new CreatureJobSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Tick();
        Assert.Contains(sink.Events, e => e.Kind == "wages_unreachable");
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        sim.Tick();
        Assert.NotEqual(CreatureStateMachine.Idle, goblin.Dk2StateId);
    }

    [Fact]
    public void TheWageBillSurvivesASnapshot()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.GetPaid = true;
        goblin.SkipNextPayment = true;
        goblin.WageOwed = 750;
        goblin.PayAttemptsFailed = 1;
        world.Player(Keeper).NextPaydayTick = new GameTick(12345);
        world.Player(Keeper).LastPaydayTick = new GameTick(567);

        GameSimulation sim = Simulation(db, world);
        ulong beforeStampChange = sim.StateHash();
        world.Player(Keeper).LastPaydayTick = new GameTick(568);
        Assert.NotEqual(beforeStampChange, sim.StateHash());
        world.Player(Keeper).LastPaydayTick = new GameTick(567);
        GameSimulation reloaded = WorldSnapshot.FromBytes(
            WorldSnapshot.ToBytes(sim), db, SimulationSystems.Default());
        WorldState restored = reloaded.World;

        CreatureState back = restored.CreatureById(goblin.Id)!;
        Assert.Equal(750, back.WageOwed);
        Assert.Equal(1, back.PayAttemptsFailed);
        Assert.True(back.GetPaid);
        Assert.True(back.SkipNextPayment);
        Assert.Equal(12345, restored.Player(Keeper).NextPaydayTick.Value);
        Assert.Equal(567, restored.Player(Keeper).LastPaydayTick.Value);
    }

    // ---- and the anger it causes (ADR-0079) --------------------------------

    /// <summary>Payday, movement and anger — the three that make a wage bite.</summary>
    private static GameSimulation WithAnger(
        GameDatabase db, WorldState world, ListEventSink? sink = null)
    {
        var sim = new GameSimulation(db, world, seed: 42,
            [new CreatureMovementSystem(), new CreatureAngerSystem(), new PaydaySystem(), new CreatureNeedsSystem(jobs: new CreatureJobSystem())]);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    /// <summary>
    /// Sets the debt directly and runs a short window.
    ///
    /// <para>The first draft of these ran the full ten minutes to the real
    /// payday, and every one of them failed for the same reason: a Goblin with
    /// no bed takes AngerNoLair at 100 a second, so after six hundred seconds it
    /// is pinned at the 32767 ceiling and has already drawn Leave from its angry
    /// job table. The measurement was of a creature that had deserted. Anger is
    /// measured over seconds, not over paydays.</para>
    /// </summary>
    private const int AngerWindowSeconds = 10;

    [Fact]
    public void AnUnpaidCreatureGetsAngryAndBeingOwedIsTheWholeTrigger()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        LairOffer.Offer(world, Keeper);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.WageOwed = 500;

        GameSimulation sim = WithAnger(db, world);
        for (int i = 0; i < AngerWindowSeconds * SimulationTiming.TicksPerSecond; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        // Being owed is the whole trigger: the original tests the outstanding wage
        // against zero and nothing else. There is no treasury on this map and no
        // attempt has failed, and it is angry anyway. Both charges land, in
        // different counters (ADR-0081) — the Goblin here has no bed either, and
        // the two grievances neither add up nor pay each other off.
        CreatureDef def = db.CreatureById(GoblinId);
        Assert.Equal(AngerWindowSeconds * def.AngerNoPay, goblin.Anger.Pay);
        Assert.Equal(AngerWindowSeconds * def.AngerNoLair, goblin.Anger.Lair);

        // And the mood comes off the larger of them alone, not their sum.
        Assert.Equal(goblin.Anger.Lair, goblin.Anger.Max);
        Assert.Equal(AngerBucket.Lair, goblin.Anger.Worst);
    }

    [Fact]
    public void PayingItStopsThatHalfOfTheAngerAtOnce()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        LairOffer.Offer(world, Keeper);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        GameSimulation sim = WithAnger(db, world);

        CreatureDef def = db.CreatureById(GoblinId);

        goblin.WageOwed = 500;
        for (int i = 0; i < AngerWindowSeconds * SimulationTiming.TicksPerSecond; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        int owing = goblin.Anger.Pay;

        // Debt cleared by hand, so the take that wipes the bucket never runs; the
        // wipe is TakingTheWholeWageWipesThePayGrievance, below.
        goblin.WageOwed = 0;
        int settled = goblin.Anger.Lair;
        for (int i = 0; i < AngerWindowSeconds * SimulationTiming.TicksPerSecond; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        // The lair charge continues either way; the wage charge stops dead with
        // the debt. Stopping the charge gives back nothing already charged
        // (ADR-0081).
        Assert.Equal(AngerWindowSeconds * def.AngerNoPay, owing);
        Assert.Equal(owing, goblin.Anger.Pay);
        Assert.Equal(settled + (AngerWindowSeconds * def.AngerNoLair), goblin.Anger.Lair);
    }

    // ---- on DK2's state ids (ADR-0180) ---------------------------------------

    /// <summary>Each change of state id, with the saved caller and the resume slot beside it.
    /// 187 walks in the turn it is entered, so the saved caller and the slot are the evidence that it ran.</summary>
    private static List<(int State, int Saved, int Resume)> StatesSeen(
        GameSimulation sim, CreatureState creature, int ticks)
    {
        var seen = new List<(int, int, int)>();
        int last = creature.Dk2StateId;
        for (int t = 0; t < ticks; t++)
        {
            sim.Run(1);
            if (creature.Dk2StateId == last)
            {
                continue;
            }

            seen.Add((creature.Dk2StateId, creature.StateBeforeUtilityState, creature.UtilityNewState));
            last = creature.Dk2StateId;
        }

        return seen;
    }

    [Fact]
    public void AGoblinWalksForItsWagesInStateSixFromOneEightySevenAndEndsIdle()
    {
        // The decision sets 187, which walks in 6 resuming in 188. Each handler has a turn of its own:
        // 188 turns and sets 189, which takes the money the turn after and returns failure, which is idle.
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.WageOwed = 500;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Assert.Equal(
            [(6, PaydayRules.FindTheMoneyState, PaydayRules.ArrivingState),
             (PaydayRules.ArrivingState, PaydayRules.FindTheMoneyState, CreatureStateMachine.Idle),
             (PaydayRules.TakeItState, PaydayRules.FindTheMoneyState, CreatureStateMachine.Idle),
             (CreatureStateMachine.Idle, PaydayRules.FindTheMoneyState, CreatureStateMachine.Idle)],
            StatesSeen(sim, goblin, 200));
        Assert.Equal(0, goblin.WageOwed);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void AGoblinStandingOnTheGoldStillTakesTheHelpersWalkThroughOneEightyEight()
    {
        // 187 has no shortcut: it always calls the position helper (ADR-0677), so even a creature
        // on the tile passes 6 and 188, and is paid when the walk's arrival is noticed.
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, Floor, 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        goblin.WageOwed = 500;
        var sink = new ListEventSink();

        GameSimulation sim = Simulation(db, world, sink);
        for (int t = 0; t < 8 && goblin.WageOwed != 0; t++)
        {
            sim.Tick();
        }

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal(PaydayRules.FindTheMoneyState, goblin.StateBeforeUtilityState);
        Assert.Equal(CreatureStateMachine.Idle, goblin.UtilityNewState);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    /// <summary>188 (<c>0x00472690</c>) turns before 189 takes the money, and not toward the gold:
    /// the point is the creature's own position shifted left 12 plus <c>0x800</c>
    /// (<c>0x004726F0</c>), so the bearing comes from where on the map it stands.</summary>
    [Fact]
    public void AGoblinTurnsToTheMisScaledPointBeforeItTakesItsWages()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, Floor, 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        goblin.WageOwed = 500;
        GameSimulation sim = Simulation(db, world);

        // Hold it in 188 with the turn still to make: a quarter turn a tick is never enough at once.
        sim.Tick();
        int target = BearingToArrivalFacingPoint(goblin);
        for (int t = 0; t < 40 && goblin.WageOwed != 0; t++)
        {
            sim.Tick();
        }

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(target, goblin.Heading);
    }

    private static int BearingToArrivalFacingPoint(CreatureState creature)
    {
        (int pointX, int pointY) = PaydayRules.ArrivalFacingPoint(creature);
        return DK2.Simulation.Steering.Bearing.Of(pointX - creature.PosX, pointY - creature.PosY);
    }

    [Fact]
    public void AGoblinStillTurningInOneEightyEightHasNotBeenPaid()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, Floor, 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        goblin.WageOwed = 500;
        int target = BearingToArrivalFacingPoint(goblin);
        goblin.Heading = (target + DK2.Simulation.Steering.Bearing.HalfTurn) & DK2.Simulation.Steering.Bearing.Mask;
        Assert.True(CreatureStateMachine.TrySetState(default, goblin, PaydayRules.ArrivingState));

        Simulation(db, world).Tick();

        Assert.Equal(PaydayRules.ArrivingState, goblin.Dk2StateId);
        Assert.Equal(500, goblin.WageOwed);
        Assert.NotEqual(target, goblin.Heading);
    }

    /// <summary>187's two world draws (ADR-0677): the start tile, <c>0x004E4D90</c>'s <c>random(size)</c>,
    /// then <c>random(8)</c> for the point in the pile's tile; none when no paying room holds gold.</summary>
    [Theory]
    [InlineData(2000, 2)]
    [InlineData(0, 0)]
    public void SettingOutForWagesDrawsTheStartTileThenThePoint(int gold, int draws)
    {
        GameSimulation Run(int owed)
        {
            GameDatabase db = Db;
            WorldState world = World(db);
            for (int x = 2; x <= 4; x++)
            {
                Treasury(world, new TilePos(x, 2), gold);
            }

            CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(1, 3)).Unstaggered();
            goblin.WageOwed = owed;
            var sim = new GameSimulation(db, world, new SimRandom(new Dk2Lcg(42)),
                [new CreatureMovementSystem(), new PaydaySystem()]);
            sim.Tick();
            return sim;
        }

        GameSimulation with = Run(500), without = Run(0);
        var expected = new Dk2Lcg(((Dk2Lcg)without.Rng.Algorithm).Seed);
        for (int i = 0; i < draws; i++)
        {
            expected.NextInt(8);
        }

        Assert.Equal(expected.Seed, ((Dk2Lcg)with.Rng.Algorithm).Seed);
    }

    [Fact]
    public void AWageWalkerPickedUpEntersTheHeldState()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor).Unstaggered();
        goblin.WageOwed = 500;
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 42,
            [new HandSystem(), new CreatureMovementSystem(), new PaydaySystem()]);
        sim.ObserveWith(sink);

        sim.Run(1);
        Assert.Equal(6, goblin.Dk2StateId);

        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, goblin.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command

        Assert.True(HandRules.IsHeld(goblin));
        Assert.Equal(CreatureActivity.HeldInHand, goblin.Activity);
        Assert.Equal(HandRules.HeldState, goblin.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    // ---- a full wage wipes the pay bucket (ADR-0179) ------------------------

    /// <summary>A Goblin with a pay grievance and its debt, standing beside a treasury.</summary>
    private static (WorldState World, CreatureState Goblin) Aggrieved(GameDatabase db, int gold)
    {
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), gold);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.WageOwed = 500;
        goblin.Anger.Pay = 20_000;
        goblin.Anger.Treatment = 7_000;
        return (world, goblin);
    }

    [Fact]
    public void TakingTheWholeWageWipesThePayGrievance()
    {
        // State 189 calls 0x00486F80(4) once the wage owed reaches zero: the pay bucket
        // is emptied at once rather than cooled, and the other buckets are left alone.
        GameDatabase db = Db;
        (WorldState world, CreatureState goblin) = Aggrieved(db, 2000);

        Simulation(db, world).Run(200);

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(0, goblin.Anger.Pay);
        Assert.Equal(7_000, goblin.Anger.Treatment);
    }

    [Fact]
    public void APartWageLeavesThePayGrievanceWhereItWas()
    {
        GameDatabase db = Db;
        (WorldState world, CreatureState goblin) = Aggrieved(db, 200);

        Simulation(db, world).Run(300);

        Assert.Equal(300, goblin.WageOwed);
        Assert.Equal(20_000, goblin.Anger.Pay);
    }

    [Fact]
    public void WithCreatureAngerSwitchedOffAFullWageWipesNothing()
    {
        // The wipe goes through the anger adder's own switch, world byte +0x72A1 bit 0.
        GameDatabase db = Db;
        (WorldState world, CreatureState goblin) = Aggrieved(db, 2000);
        SwitchAngerOff(world);

        Simulation(db, world).Run(200);

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(20_000, goblin.Anger.Pay);
    }

    /// <summary>Script action 44 with <c>Available</c> 0, the level's own way to turn creature
    /// anger off.</summary>
    internal static void SwitchAngerOff(WorldState world)
    {
        var off = new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8], TriggerId = unchecked((ushort)-1), Type = 44,
            Parameters = new Dictionary<string, long> { ["Available"] = 0 },
        };
        new TriggerExecutor(new TriggerTree([off], 0xFFFF), world.Triggers).Run(1);
        Assert.False(world.Triggers.CreatureAngerEnabled);
    }

    [Fact]
    public void APrisonerTakesNoNeedAngerAtAll()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState captive = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        // Owed from before it was taken, which is the only way a captive can
        // carry a debt: the payday clock skips prisoners entirely.
        captive.WageOwed = 500;
        PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, (Floor.Y * world.Width) + Floor.X);
        CreatureAnger before = captive.Anger;

        GameSimulation sim = WithAnger(db, world);
        for (int i = 0; i < AngerWindowSeconds * SimulationTiming.TicksPerSecond; i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        // Not the wage, and NOT the missing bed either. The original's
        // need-anger routine refuses outright on bit 1 of the state record's
        // flag byte, and all eleven "being held captive" states carry it - so a
        // captive's anger is the prison's business alone. This test used to
        // pass a weaker claim and caught the difference (ADR-0079).
        Assert.Equal(500, captive.WageOwed);
        Assert.Equal(before, captive.Anger);
        Assert.True(captive.Anger.IsCalm);
    }

    [Fact]
    public void ABedDoesNotPayOffAWageBecauseTheyAreDifferentCounters()
    {
        // A bed calms at 550 a second and an unpaid Goblin wage costs 60, which
        // looks like a bed outpacing wage anger nine to one. It does not:
        // ModifyAngerOfCreatureInLairPerSecond reaches bucket 5 and AngerNoPay
        // fills bucket 4, the mood is read off the LARGEST bucket (ADR-0081), so a
        // bed does nothing about a wage and a keeper that never pays loses its
        // creatures however comfortable it has made them.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureDef def = db.CreatureById(GoblinId);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        // Asleep in its own bed - every kindness this simulation can give.
        // The bed is placed by hand rather than walked to, so that the ten
        // seconds measured below are ten seconds of sleeping and nothing else.
        LairRules.PlaceBed(world, db, goblin, (Floor.Y * world.Width) + Floor.X);
        goblin.Anger.Treatment = 30_000;
        goblin.Anger.Pay = 30_000;
        StatePlacement.As(goblin, CreatureActivity.Sleeping);
        StatePlacement.Place(goblin, LairRules.SleepingState);
        goblin.WageOwed = 500;

        WithAnger(db, world).Run(SimulationTiming.TicksPerSecond * 10);

        Assert.Equal(550, -db[VariableTypeId.ModifyAngerOfCreatureInLairPerSecond]);
        Assert.Equal(60, def.AngerNoPay);

        // Ten seconds of sleeping: 5500 off what the bed can reach, and the
        // wage climbing 600 in the same window, untouched by any of it.
        Assert.Equal(30_000 - (10 * 550), goblin.Anger.Treatment);
        Assert.Equal(30_000 + (10 * 60), goblin.Anger.Pay);

        // And it is the wage the mood is now coming off.
        Assert.Equal(AngerBucket.Pay, goblin.Anger.Worst);
    }

    /// <summary>State 189 (<c>0x00472740</c>) requests, once the wage is off the floor, <c>0xC3</c> in the gold object's
    /// category with the creature's own handle, then <c>0xCA</c> in the creature's category with the same handle,
    /// both at the creature; a wage that finds nothing to take sounds nothing.</summary>
    [Fact]
    public void ATakenWageRequestsC3InTheGoldObjectsCategoryThenCaInTheGoblinsBothWithItsVoice()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        TilePos vault = Treasury(world, new TilePos(1, 3), 2000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        RunToFirstPayday(sim, db, extraTicks: 200);

        Assert.Contains(sink.Events, e => e.Kind == "paid" && e.Detail.Contains("took=500"));
        ThingSoundRequest[] heard = [.. sink.Events.Where(e => e.ThingSound.HasValue).Select(e => e.ThingSound!.Value)];
        Assert.Equal(2, heard.Length);
        var at = new FpPosition3(new Fp32(goblin.PosX), new Fp32(goblin.PosY), new Fp32(goblin.PosZ));
        Assert.Equal(vault, goblin.Tile);

        Assert.Equal(ThingSoundEvent.WageTaken, heard[0].Event);
        Assert.Equal((ushort)0xC3, (ushort)heard[0].Event);
        Assert.Equal("OBJECT_GOLD", heard[0].Category);
        Assert.Equal(SoundSourceId.Of(new CreatureId(goblin.Id)), heard[0].Source);
        Assert.Equal(at, heard[0].Position);
        Assert.True(heard[0].Voiced);

        Assert.Equal(ThingSoundEvent.GoldReceived, heard[1].Event);
        Assert.Equal("CREATURE_GOBLIN", heard[1].Category);
        Assert.Equal(heard[0].Source, heard[1].Source);
        Assert.Equal(at, heard[1].Position);
        Assert.True(heard[1].Voiced);
    }

    [Fact]
    public void AWageThatFindsNoGoldSoundsNothing()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Treasury(world, new TilePos(1, 3), 0);
        world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        RunToFirstPayday(sim, db, extraTicks: 200);

        Assert.DoesNotContain(sink.Events, e => e.Kind == "paid");
        Assert.DoesNotContain(sink.Events, e => e.ThingSound.HasValue);
    }

    // ---- the pay-day event ------------------------------------------------

    /// <summary>The clock fires player event 46 for the keeper once its creatures are handled
    /// (<c>0x004BE250</c>), on the payday's turn and on each one after: a script counting it sees
    /// 0 a tick before the first payday, 1 on it and 2 on the second.</summary>
    [Fact]
    public void EachPaydayFiresTheKeepersPayDayEventOnce()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SpawnCreature(db, GoblinId, Keeper, Floor);
        TriggerRecord[] records =
        [
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 5, Type = (byte)PlayerTriggerEvent.PayDay, RepeatCount = 255,
                ChildTriggerId = 0xFFFF, NextTriggerId = 0, Parameters = new Dictionary<string, long>(),
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 0xFFFF, Type = 7, RepeatCount = 0, ChildTriggerId = 0, NextTriggerId = 0,
                Parameters = new Dictionary<string, long> { ["FlagId"] = 1, ["Flag"] = 0x12, ["Value"] = 1 },
            },
        ];
        var sim = new GameSimulation(db, world, seed: 42, [new CreatureMovementSystem(), new PaydaySystem()],
            new TriggerTree(records, 0, playerRoots: [new TriggerPlayerRoot(Keeper, 5)]));

        for (int i = 0; i < PaydayRules.FirstPaydayTicks(db); i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(0, world.Triggers.Read(1));

        sim.Tick(InputFrame.Empty);
        Assert.Equal(1, world.Triggers.Read(1));

        for (int i = 0; i < PaydayRules.IntervalTicks(db); i++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(2, world.Triggers.Read(1));
    }
}
