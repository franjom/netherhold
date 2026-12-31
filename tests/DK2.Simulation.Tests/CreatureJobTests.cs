// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>
/// Job selection for creatures that are not workers — M4's seventh and last
/// item (ADR-0082, <c>docs/research/job-selection.md</c>).
/// </summary>
public sealed class CreatureJobTests
{
    private const byte Keeper = 4;
    private const byte GoblinId = 7;
    private const byte VampireId = Dk2TerrainFixture.VampireCreatureId;
    private static readonly TilePos Floor = new TilePos(2, 2);

    private static int Second
    {
        get
        {
            return SimulationTiming.TicksPerSecond;
        }
    }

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
    /// The chooser plus the mover, because a job is a walk to a room. The anger
    /// system is in as well, since <c>AngerNoWork</c> is half of what this is
    /// for and the ladder has to be able to see it.
    /// </summary>
    private static GameSimulation Simulation(
        GameDatabase db, WorldState world, ListEventSink? sink = null)
    {
        var sim = new GameSimulation(db, world, seed: 42,
        [
            new CreatureMovementSystem(),
            new CreatureJobSystem(),
            new CreatureAngerSystem(),
        ]);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    private static void Paint(
        GameDatabase db, WorldState world, RoomTypeId type, TilePos at, byte owner = Keeper)
    {
        ref TileState tile = ref world.Tile(at.X, at.Y);
        RoomRules.Place(db, ref tile, db.Room(type), owner);

        // A one-tile room gets no furniture, and a room's places are its furniture (ADR-0205).
        // The piece is an Obstacle, which DK2's room point 0x004E4C10 passes over, so the room
        // gets a plain second tile for the walk to end on (ADR-0403).
        if (type is RoomTypeId.TrainingRoom or RoomTypeId.Casino or RoomTypeId.Library
            or RoomTypeId.Workshop or RoomTypeId.TortureChamber)
        {
            Dk2TerrainFixture.Furnish(db, world, type, at, owner);
            RoomRules.Place(db, ref world.Tile(at.X + 1, at.Y), db.Room(type), owner);
        }
    }

    /// <summary>
    /// Gold under the keeper, because <b>training is billed per game second</b>
    /// (Q205) and a keeper who cannot pay is refused the job outright. Every
    /// test that expects a Goblin to reach the training room has to fund it
    /// first, which is itself the mechanic.
    /// </summary>
    private static void Fund(WorldState world, int amount, byte owner = Keeper)
    {
        ref TileState tile = ref world.Tile(2, 3);
        tile.OwnerPlayerId = owner;
        tile.GoldHeld = amount;
    }

    // ---- choosing ---------------------------------------------------------

    [Fact]
    public void AContentGoblinWalksToTheTrainingRoomBecauseThatIsItsWholeHappyTable()
    {
        // The shipped Goblin's HappyJobs is Train at 100%, and nothing else.
        // Before this system a Goblin stood where the portal put it unless it
        // was hungry, tired or leaving; this is the first thing one has ever
        // done because it was content.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var events = new ListEventSink();

        Simulation(db, world, events).Run(Second * 30);

        Assert.Equal(JobType.Train, goblin.CurrentJob);
        Assert.Equal(CreatureActivity.AtWork, goblin.Activity);
        Assert.Equal(RoomTypeId.TrainingRoom, RoomIndex.RoomAt(world, db, goblin.Tile.Y * world.Width + goblin.Tile.X)!.Definition.TypeId);

        Assert.Contains(events.Events, e =>
            e.Kind == "job_taken" && e.Detail.Contains("job=Train"));
        Assert.Contains(events.Events, e => e.Kind == "job_started");
    }

    [Fact]
    public void AGoblinWithNowhereToTrainTakesAngerNoWork_TheLoadedTwelveOnEachFailedPass()
    {
        // THE POINT OF THE WHOLE SYSTEM, and the last anger source in the game
        // to acquire a consumer. AngerNoWork is 50 in the file, loaded as 12 a
        // turn, and it is charged by the HAPPY chooser alone, once on each pass
        // where every job in the happy table has failed. A pass comes only when
        // state 3 ends, so the rate is far below 50 a second (ADR-0228).
        GameDatabase db = Db;
        WorldState world = World(db);

        // Funded, so that the refusal is about the ROOM and not about the
        // money. A broke keeper is refused earlier and for a different reason
        // (ABrokeKeeperIsRefusedTheTrainingRoomBeforeAnyoneWalksAnywhere).
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var events = new ListEventSink();

        Simulation(db, world, events).Run(Second * 10);

        // In the Work bucket rather than pooled with the lairless grievance the
        // same Goblin is also accruing (ADR-0081): 12 a pass, and a pass is rare.
        int passes = events.Events.Count(e => e.Kind == "no_work");
        Assert.InRange(passes, 2, 10);   // 3 wanders at once, and the walk back to 1 cuts its 12 turns short
        Assert.Equal(passes * 12, goblin.Anger.Work);
        Assert.Equal(50, db.CreatureById(GoblinId).AngerNoWork);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Equal(JobType.None, goblin.CurrentJob);

        Assert.Contains(events.Events, e =>
            e.Kind == "job_refused" && e.Detail.Contains("job=Train")
            && e.Detail.Contains("reason=no_room"));
        Assert.Contains(events.Events, e => e.Kind == "no_work");
    }

    /// <summary><c>0x00478680</c>'s Heart walk is replaced by 89's state 3, but its draws are made (ADR-0656):
    /// a random own unruined Heart (<c>random(count)</c>) and the two sides (<c>random(2)</c> each). With the
    /// Heart ruined, or with no Heart, the same pass draws nothing, so the two runs part by three draws on the first failed pass,
    /// or not at all.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AFailedPassMakesTheHeartWalksThreeDrawsWhenTheKeeperHasAHeart(int hearts)
    {
        (GameSimulation Sim, ListEventSink Events) Run(bool ruined)
        {
            GameDatabase db = Db;
            WorldState world = World(db);
            Fund(world, 10_000);
            // Two Hearts are two rooms: (1, 1) and (3, 1) do not touch.
            if (hearts > 0)
            {
                RoomRules.Place(db, ref world.Tile(1, 1), db.Room(RoomTypeId.DungeonHeart), Keeper);
            }

            if (hearts > 1)
            {
                RoomRules.Place(db, ref world.Tile(3, 1), db.Room(RoomTypeId.DungeonHeart), Keeper);
            }

            HeartRuin.Set(world, Keeper, ruined);
            world.SpawnCreature(db, GoblinId, Keeper, Floor);
            var events = new ListEventSink();
            var sim = new GameSimulation(db, world, new SimRandom(new Dk2Lcg(7)),
                [new CreatureMovementSystem(), new CreatureJobSystem(), new CreatureAngerSystem()]);
            sim.ObserveWith(events);
            return (sim, events);
        }

        (GameSimulation? withHeart, ListEventSink? withEvents) = Run(ruined: false);
        (GameSimulation? without, ListEventSink? withoutEvents) = Run(ruined: true);
        for (int tick = 0; tick < Second * 10; tick++)
        {
            withHeart.Tick();
            without.Tick();
            bool passed = withEvents.Events.Any(e => e.Kind == "no_work");
            Assert.Equal(passed, withoutEvents.Events.Any(e => e.Kind == "no_work"));
            if (!passed)
            {
                Assert.Equal(((Dk2Lcg)without.Rng.Algorithm).Seed, ((Dk2Lcg)withHeart.Rng.Algorithm).Seed);
                continue;
            }
            var expected = new Dk2Lcg(((Dk2Lcg)without.Rng.Algorithm).Seed);
            if (hearts > 0)
            {
                expected.NextInt(hearts);
                expected.NextInt(2);
                expected.NextInt(2);
            }
            Assert.Equal(expected.Seed, ((Dk2Lcg)withHeart.Rng.Algorithm).Seed);
            return;
        }
        Assert.Fail("no failed pass in ten seconds");
    }

    [Fact]
    public void BuildingTheTrainingRoomStopsTheChargeOnTheSecondItAppears()
    {
        // The other half of the same fact, and the reason the charge is a
        // mechanic rather than a countdown: a keeper turns it off by building
        // one room. What it does NOT do is give back what it already cost -
        // only a Temple does that (ADR-0081).
        GameDatabase db = Db;
        WorldState world = World(db);
        Fund(world, 10_000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        GameSimulation sim = Simulation(db, world);

        sim.Run(Second * 10);
        int owed = goblin.Anger.Work;
        Assert.True(owed > 0);

        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        sim.Run(Second * 60);

        Assert.Equal(JobType.Train, goblin.CurrentJob);
        Assert.Equal(owed, goblin.Anger.Work);
    }

    [Fact]
    public void ARolledJobThatFailsFallsThroughToTheRestOfTheTable()
    {
        // The original tries the job whose range holds the roll and then, on
        // failure, EVERY job in the table in record order. A Vampire's happy
        // table is Research 80% / Praying 20%, so with only a temple built the
        // 80% entry has to fail and the 20% one has to be reached whatever the
        // roll was.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Temple, new TilePos(3, 3));

        CreatureState vampire = world.SpawnCreature(db, VampireId, Keeper, Floor);
        var events = new ListEventSink();

        Simulation(db, world, events).Run(Second * 30);

        Assert.Equal(JobType.Praying, vampire.CurrentJob);

        // how=fell_through IS the evidence, and it is better evidence than a
        // refusal line: it says the roll landed on an entry that was tried and
        // failed, and that the second pass over the table is what found this
        // job. A refusal is only logged on a game-second boundary (the decision
        // runs every tick and would otherwise fill the log twenty times over),
        // and this selection succeeds long before the first one.
        Assert.Contains(events.Events, e =>
            e.Kind == "job_taken" && e.Detail.Contains("job=Praying")
            && e.Detail.Contains("how=fell_through") && e.Detail.Contains("effect=built"));
    }

    [Fact]
    public void AnUnhappyCreatureWithNothingToDoIsChargedByEightyNinesHappyChooser()
    {
        // The unhappy chooser's tail is a bare return, but it is the dispatcher's prelude: with
        // nothing taken, state 1 hands over to 89, and 89 always calls the happy chooser
        // (0x004778E0 -> 0x004780E0), which tests no mood and charges angerNoWork on a failed
        // pass (ADR-0574). Same dungeon as AGoblinWithNowhereToTrain and the same empty tables.
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);

        // Unhappy, from a grievance that has nothing to do with work.
        goblin.Anger.Treatment = CreatureAngerRules.UnhappyAt(db.CreatureById(GoblinId));
        Assert.Equal(
            CreatureMood.Unhappy,
            CreatureAngerRules.MoodOf(db.CreatureById(GoblinId), goblin));

        Simulation(db, world).Run(Second * 10);

        // Its unhappy table is Drink at 100% and there is no casino, so the prelude found
        // nothing; its happy table found nothing either, and 89 charged it for that.
        Assert.True(goblin.Anger.Work > 0);
        Assert.Equal(JobType.None, goblin.CurrentJob);
    }

    /// <summary>The dispatcher runs the angry chooser once a turn and a choice skips the handler
    /// (0x00476FC0). CreatureAngerSystem is that chooser; the prelude in state 1 must not choose
    /// again in the turn it chose, here the unbuilt StealSpells beside an unhappy table that could train.</summary>
    [Fact]
    public void AnAngryCreatureChoosesOnceInATurn_AndTakesNoJobInTheTurnItsAngryChooserChose()
    {
        const byte angryCreatureId = 60;
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = angryCreatureId, Name = "AngryChooser",
            AngryJobs = [new CreatureJobPreference(JobType.StealSpells, 0, 0, 100)],
            UnhappyJobs = [new CreatureJobPreference(JobType.Train, 0, 0, 100)],
            HappyJobs = [new CreatureJobPreference(JobType.Train, 0, 0, 100)],
        });
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        Fund(world, 10_000);
        var sink = new ListEventSink();
        // The production order: the angry chooser before the state handlers.
        var sim = new GameSimulation(db, world, seed: 42,
            [new CreatureMovementSystem(), new CreatureAngerSystem(), new CreatureJobSystem()]);
        sim.ObserveWith(sink);

        // Arrives idle on the anger system's tick, the last of a game second.
        sim.Run(SimulationTiming.TicksPerSecond - 1);
        CreatureState angryCreature = world.SpawnCreature(db, angryCreatureId, Keeper, Floor);
        angryCreature.Anger.Lair = CreatureAngerRules.Ceiling + 1;
        sim.Tick();

        Assert.Single(sink.Events, e => e.Kind == "creature_angry" && e.Detail.Contains("chose=StealSpells", StringComparison.Ordinal));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "job_taken");
        Assert.NotEqual(JobType.Train, angryCreature.CurrentJob);
        Assert.Equal(CreatureStateMachine.Idle, angryCreature.Dk2StateId);
    }

    [Fact]
    public void AnUnhappyGoblinGoesToTheCasino()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        // The enter hook refuses a Casino with no lever (ADR-0313), and 145 one (ADR-0396): a 3x3,
        // its lever on the centre as the room's set-up places it.
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 4; x++)
            {
                Paint(db, world, RoomTypeId.Casino, new TilePos(x, y));
            }
        }

        world.SpawnObject(db, AutoFurnitureRules.CasinoLeverObjectId, Keeper, (3 * world.Width) + 3).AutoPlaced = true;

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.Anger.Treatment = CreatureAngerRules.UnhappyAt(db.CreatureById(GoblinId));
        goblin.GoldHeld = 100;

        // The choice is the subject, so it is read on the goblin's arrival. In this room every tile
        // holds an Obstacle, which no shipped Casino does, and a standing gambler is later shoved
        // off it (ADR-0403; route-less steering, ADR-0751).
        Dk2TerrainFixture.SetKnownIdentities(world);
        GameSimulation sim = Simulation(db, world);
        for (int tick = 0; tick < Second * 5 && goblin.Dk2StateId != CasinoStep.AtTheTableState; tick++)
        {
            sim.Tick();
        }

        Assert.Equal(JobType.Drink, goblin.CurrentJob);
        Assert.Equal(CreatureActivity.AtWork, goblin.Activity);
    }

    [Fact]
    public void AGoblinWithEightGoldOrLessIsRefusedTheCasino()
    {
        // The Drink handler 0x004560F0 wants more in the purse than the stake, 8, before
        // it looks for a casino (ADR-0187). A creature never paid has nothing.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Casino, new TilePos(3, 3));

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.Anger.Treatment = CreatureAngerRules.UnhappyAt(db.CreatureById(GoblinId));
        goblin.GoldHeld = 8;

        // The unhappy table is the dispatcher's prelude now (ADR-0574), which reports no refusal.
        Assert.Equal("cannot_afford_to_gamble",
            JobRules.Refused(world, db, db.CreatureById(GoblinId), goblin, JobType.Drink));
        GameSimulation sim = Simulation(db, world);
        for (int t = 0; t < Second * 30; t++)
        {
            sim.Tick();
            Assert.NotEqual(JobType.Drink, goblin.CurrentJob);
        }
        Assert.Equal(8, goblin.GoldHeld);
    }

    [Fact]
    public void AGamblerIsCalmedOnTreatmentCompanyAndWorkAndWinsACoinEachTimeTheHookActs()
    {
        // The Casino's update hook 0x0047AD70 in its default mode (ADR-0187): each time it
        // acts, -2000 to buckets 5, 0 and 3 and one gold into the purse. Pay is seeded
        // to show the hook leaves it alone.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Casino, Floor);

        CreatureState goblin = Drinking(db, world);
        goblin.GoldHeld = 100;
        goblin.Anger.Treatment = 10_000;
        goblin.Anger.Company = 10_000;
        goblin.Anger.Work = 10_000;
        goblin.Anger.Pay = 10_000;

        var sink = new ListEventSink();
        Simulation(db, world, sink).Run(Second * 4);

        // Every fifth turn from entry (Q424): turns 4, 9 and 14 of these sixteen.
        Assert.Equal(CreatureStateCategory.Casino, CreatureStateMachine.UpdatingCategory(goblin));
        Assert.Equal(10_000 - (3 * 2000), goblin.Anger.Treatment);
        Assert.Equal(10_000 - (3 * 2000), goblin.Anger.Company);
        Assert.Equal(10_000 - (3 * 2000), goblin.Anger.Work);
        Assert.Equal(10_000, goblin.Anger.Pay);
        Assert.Equal(103, goblin.GoldHeld);
        Assert.Equal(3, sink.Events.Count(e => e.Kind == "gambled"));
    }

    [Fact]
    public void AGamblerWithAPurseAtTheStakeIsSentIdleByTheHook()
    {
        // The same hook tests the purse every second before anything else and fails at 8
        // or below, which the dispatcher turns into state 1 (ADR-0187).
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Casino, Floor);

        CreatureState goblin = Drinking(db, world);
        goblin.GoldHeld = 8;
        goblin.Anger.Work = 10_000;

        // The hook's first turn to act is the fifth.
        var sink = new ListEventSink();
        Simulation(db, world, sink).Run(5);

        Assert.Equal(JobType.None, goblin.CurrentJob);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal(8, goblin.GoldHeld);
        Assert.Equal(10_000, goblin.Anger.Work);
        Assert.Contains(sink.Events, e => e.Kind == "job_lost"
            && e.Detail.Contains("reason=cannot_afford_to_gamble"));
    }

    /// <summary>A gambler in 147, waiting out a drink that outlasts the test, standing where it last
    /// stood, so its own handler holds it and only the category's hook acts (ADR-0396).</summary>
    private static CreatureState Drinking(GameDatabase db, WorldState world)
    {
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.CurrentJob = JobType.Drink;
        StatePlacement.As(goblin, CreatureActivity.AtWork);
        StatePlacement.Place(goblin, CasinoStep.DrinkingState);
        goblin.HeldPlace = new RoomPlace((Floor.Y * world.Width) + Floor.X, RoomCapacityRules.Units);
        goblin.ActionUntilTick = long.MaxValue;
        goblin.WaitPosX = goblin.PosX;
        goblin.WaitPosY = goblin.PosY;
        return goblin;
    }

    // ---- the one job with an effect ---------------------------------------

    [Fact]
    public void ASpectatorCoolsTreatmentCompanyAndWorkAndNothingElse()
    {
        // The Spectating update hook 0x0047AA70 (ADR-0186): once a game second,
        // ModifyAngerOfPitSpectatorPerSecond (-275) to buckets 5, 0 and 3. Pay and Lair
        // are seeded too, to show the hook leaves them alone.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.CombatPit, Floor);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        goblin.CurrentJob = JobType.CombatPitSpectate;
        StatePlacement.As(goblin, CreatureActivity.AtWork);
        StatePlacement.Place(goblin, JobRules.StateFor(goblin.CurrentJob)!.Value);
        goblin.Anger.Treatment = 5_000;
        goblin.Anger.Company = 5_000;
        goblin.Anger.Work = 5_000;
        goblin.Anger.Pay = 5_000;

        var sink = new ListEventSink();
        Simulation(db, world, sink).Run(Second * 4);

        // Every fifth turn from entry (Q424): turns 4, 9 and 14 of these sixteen.
        Assert.Equal(CreatureStateCategory.Spectating, CreatureStateMachine.UpdatingCategory(goblin));
        Assert.Equal(5_000 - (3 * 275), goblin.Anger.Treatment);
        Assert.Equal(5_000 - (3 * 275), goblin.Anger.Company);
        Assert.Equal(5_000 - (3 * 275), goblin.Anger.Work);
        Assert.Equal(5_000, goblin.Anger.Pay);
        Assert.Equal(3, sink.Events.Count(e => e.Kind == "spectated"));
    }

    [Fact]
    public void PrayingDrainsAllSixAngerBucketsAndIsTheOnlyThingThatDoes()
    {
        // Since ADR-0081 this is the whole reason the Temple exists: every
        // other calm in the game drains the bucket it fills, and the Temple
        // drains buckets it never filled. -275 a second, six times over.
        GameDatabase db = Db;
        WorldState world = World(db);
        LairOffer.Offer(world, Keeper);
        Paint(db, world, RoomTypeId.Temple, Floor);

        CreatureState vampire = world.SpawnCreature(db, VampireId, Keeper, Floor);
        vampire.CurrentJob = JobType.Praying;
        StatePlacement.As(vampire, CreatureActivity.AtWork);
        StatePlacement.Place(vampire, JobRules.StateFor(vampire.CurrentJob)!.Value);
        vampire.HeldPlace = new RoomPlace((Floor.Y * world.Width) + Floor.X, RoomCapacityRules.Units);   // the enter hook's claim
        vampire.Anger.Pay = 10_000;
        vampire.Anger.Lair = 8_000;
        vampire.Anger.Treatment = 500;

        Simulation(db, world).Run(Second * 4);

        // Nothing else in the game fills or drains the Pay bucket here, so this
        // one is the Temple's arithmetic on its own: a prayer every fifth turn.
        Assert.Equal(10_000 - (3 * 275), vampire.Anger.Pay);

        // The Lair bucket is the more interesting number, because the anger
        // system is running in the same seconds and this Vampire has no bed:
        // three prayers of -275 (turns 4, 9, 14; Q424) against four seconds of +100
        // AngerNoLair. A Temple out-drains a grievance that is still accruing.
        Assert.Equal(8_000 - (3 * 275) + (4 * 100), vampire.Anger.Lair);

        // And the small one floors at zero rather than going negative, per
        // bucket, which is what the original's clamp does.
        Assert.Equal(0, vampire.Anger.Treatment);
    }

    [Fact]
    public void PrayingHealsThirtyThreeEveryFifthTurnAndStopsAtFull()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Temple, Floor);

        CreatureState vampire = world.SpawnCreature(db, VampireId, Keeper, Floor);
        CreatureDef definition = db.CreatureById(VampireId);
        vampire.CurrentJob = JobType.Praying;
        StatePlacement.As(vampire, CreatureActivity.AtWork);
        StatePlacement.Place(vampire, JobRules.StateFor(vampire.CurrentJob)!.Value);
        vampire.HeldPlace = new RoomPlace((Floor.Y * world.Width) + Floor.X, RoomCapacityRules.Units);   // the enter hook's claim
        vampire.Health = 100;

        Simulation(db, world).Run(Second * 3);

        // Turns 4 and 9 of these twelve (Q424).
        Assert.Equal(33, db[VariableTypeId.ModifyCreatureHealthWhilePrayingPerSecond]);
        Assert.Equal(100 + (2 * 33), vampire.Health);

        Simulation(db, world).Run(Second * 600);
        Assert.Equal(CreatureHealthRules.MaxHealth(db, definition, vampire), vampire.Health);
    }

    // ---- losing a job -----------------------------------------------------

    [Fact]
    public void SellingTheRoomOutFromUnderACreatureSendsItTo113ThenEndsTheJob()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var events = new ListEventSink();
        GameSimulation sim = Simulation(db, world, events);

        sim.Run(Second * 20);
        Assert.Equal(CreatureActivity.AtWork, goblin.Activity);

        // The room stops being one. Not sold through the command - this is
        // about the job noticing, not about selling.
        world.Tile(3, 3).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(4, 3).TerrainId = Dk2TerrainFixture.ClaimedPath;

        sim.Run(Second * 2);

        // The type's slot +0x05 kicks it to 113, which finds no Training Room and idles (ADR-0406).
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
        Assert.Equal(JobType.None, goblin.CurrentJob);
        Assert.Contains(events.Events, e =>
            e.Kind == "room_evicted" && e.Detail.Contains("to=113"));
    }

    // ---- on DK2's state ids (ADR-0177) --------------------------------------

    private static List<(int State, int Saved)> StatesSeen(
        GameSimulation sim, CreatureState creature, int ticks)
    {
        var seen = new List<(int State, int Saved)>();
        int last = creature.Dk2StateId;
        for (int t = 0; t < ticks; t++)
        {
            sim.Run(1);
            if (creature.Dk2StateId == last)
            {
                continue;
            }

            seen.Add((creature.Dk2StateId, creature.StateBeforeUtilityState));
            last = creature.Dk2StateId;
        }

        return seen;
    }

    [Fact]
    public void AGoblinWalksToTrainingInStateSevenAndTrainsInStateOneHundredAndEight()
    {
        // The Train handler calls the room helper from idle with 108 as the resume
        // (travel-state-call-sites.md 2). The saved caller is the evidence the walk came
        // from idle; selling the room kicks it to 113, which drops it to 1 (ADR-0406).
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var events = new ListEventSink();
        Dk2TerrainFixture.SetKnownIdentities(world);
        GameSimulation sim = Simulation(db, world, events);

        List<(int State, int Saved)> seen = StatesSeen(sim, goblin, Second * 20);
        world.Tile(3, 3).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(4, 3).TerrainId = Dk2TerrainFixture.ClaimedPath;
        seen.AddRange(StatesSeen(sim, goblin, Second * 2));

        // Idle hands over to 89, whose job handler sets off: the walk's saved caller is 89 (ADR-0574).
        // Then, with nothing left to choose, 89 parks it in 3 (ADR-0228).
        Assert.Equal([(89, 0), (7, 89), (108, 89)], seen.Take(3));
        Assert.Contains(seen, entry => entry.State == TrainingStep.AtMachineState);
        Assert.Contains(seen, entry => entry.State == TrainingStep.WorkingState);
        Assert.Contains(seen, entry => entry.State == TrainingRules.ReturningState);
        Assert.Equal(CreatureStateMachine.Idle, goblin.UtilityNewState);
        Assert.DoesNotContain(events.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void AGoblinAlreadyInTheRoomTakesItsJobStateWithoutAWalk()
    {
        // The room helper's shortcut: already on a tile of the room is 1, then the resume.
        // No travel state is entered, so nothing is ever saved.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, Floor);
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var events = new ListEventSink();

        // 1 hands over to 89 first (ADR-0574), whose job handler takes the shortcut.
        Assert.Equal([(89, 0), (108, 0)], StatesSeen(Simulation(db, world, events), goblin, Second * 10).Take(2));
        Assert.DoesNotContain(events.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void TheEatSystemLeavesAWorkingGoblinsStateAlone()
    {
        // AtWork holds the job's state; no other system may take it from the creature.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var sim = new GameSimulation(db, world, seed: 42,
        [
            new CreatureMovementSystem(),
            new CreatureJobSystem(),
            new CreatureEatSystem(),
        ]);
        sim.Run(Second * 20);

        Assert.Equal(CreatureActivity.AtWork, goblin.Activity);
        int state = goblin.Dk2StateId, resume = goblin.UtilityNewState;
        new GameSimulation(db, world, seed: 42, [new CreatureEatSystem()]).Tick();
        Assert.Equal(state, goblin.Dk2StateId);
        Assert.Equal(resume, goblin.UtilityNewState);
    }

    [Fact]
    public void AnAlliesTrainingRoomIsNoUseToACreature()
    {
        // The same rule the hatchery walk and the lair walk have: a creature
        // works in its own keeper's rooms and nobody else's.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3), owner: 0);
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var events = new ListEventSink();

        Simulation(db, world, events).Run(Second * 10);

        Assert.Equal(JobType.None, goblin.CurrentJob);
        Assert.Contains(events.Events, e =>
            e.Kind == "job_refused" && e.Detail.Contains("reason=no_room"));
    }

    // ---- who is exempt ----------------------------------------------------

    [Fact]
    public void AWorkerIsNotOfferedAJobBecauseItHasItsOwnSystem()
    {
        // An Imp's happy table is Explore at 100% in the shipped data, and
        // DK2 dispatches workers before any of this. Nothing here would know
        // what to do with it, and ImpTaskSystem's own priority order (ADR-0018)
        // is the thing that decides an imp's day.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));

        CreatureState imp = world.SpawnCreature(
            db, Dk2TerrainFixture.ImpCreatureId, Keeper, Floor);

        Simulation(db, world).Run(Second * 30);

        Assert.Equal(JobType.None, imp.CurrentJob);
        Assert.True(imp.Anger.IsCalm);
    }

    [Fact]
    public void ACaptiveChoosesNothing()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        PrisonRules.Imprison(
            new StateHookContext(world, db), goblin, Keeper, (Floor.Y * world.Width) + Floor.X);

        Simulation(db, world).Run(Second * 30);

        Assert.Equal(JobType.None, goblin.CurrentJob);
        Assert.Equal(0, goblin.Anger.Work);
    }

    [Fact]
    public void ADeserterDoesNotStopForWorkOnItsWayOut()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        StatePlacement.Place(goblin, LeavingRules.ChoosingState);
        for (int i = 0; i < 9; i++)
        {
            RoomRules.Place(db, ref world.Tile(4 + (i % 3), 1 + (i / 3)), db.Room(RoomTypeId.Portal), Keeper);
        }

        GameSimulation sim = Simulation(db, world);
        for (int t = 0; t < Second * 30 && world.CreatureById(goblin.Id) is not null; t++)
        {
            Assert.Equal(JobType.None, goblin.CurrentJob);
            Assert.Equal(CreatureActivity.Leaving, goblin.Activity);
            sim.Tick();
        }

        Assert.Null(world.CreatureById(goblin.Id));
    }

    // ---- the gate ---------------------------------------------------------

    [Fact]
    public void TheReselectionGateIsFiveGameSecondsAndItIsNotTheShippedVariable()
    {
        // All three choosers gate on 5 x variable 19 - a hardcoded five game
        // seconds. DK2 also ships MinimumJobDurationSeconds = 15, and a raw
        // scan of .text for its global finds exactly one hit: the loader stub
        // writing it. Nothing reads it (ADR-0082).
        Assert.Equal(5 * SimulationTiming.TicksPerSecond, JobRules.ReselectionGateTicks);
        Assert.Equal(CreatureAngerRules.ReselectionGateTicks, JobRules.ReselectionGateTicks);
    }

    [Fact]
    public void EachMoodKeepsItsOwnTimestampSoAMoodChangeIsNeverSilenced()
    {
        // The original keeps three side by side in the creature - happy at
        // +0xfd, unhappy at +0xf9, angry at +0x101. One shared gate would mean
        // a creature that had just rolled while content had to wait out the
        // five seconds before it could react to becoming unhappy.
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Casino, new TilePos(1, 1));
        Fund(world, 10_000);

        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        GameSimulation sim = Simulation(db, world);

        // A second with nothing to train in: the happy chooser fails, and a
        // FAILED selection stamps nothing - exactly as the angry chooser leaves
        // one unstamped, so that a creature keeps asking until the dungeon
        // changes rather than being gated out of noticing.
        sim.Run(Second);
        Assert.Equal(0, goblin.LastHappyChoiceTick);
        Assert.Equal(0, goblin.LastUnhappyChoiceTick);

        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        sim.Run(Second * 20);

        Assert.Equal(JobType.Train, goblin.CurrentJob);
        Assert.NotEqual(0, goblin.LastHappyChoiceTick);

        // And the unhappy timestamp is still untouched, which is the claim: a
        // creature that turns unhappy tomorrow is not gated by what it decided
        // while it was content.
        Assert.Equal(0, goblin.LastUnhappyChoiceTick);
    }

    // ---- the jobs that refuse for their own reasons ------------------------

    [Fact]
    public void ManufactureRefusesWithNothingOnTheKeepersList()
    {
        // The workshop handler tests the manufacture list's count (player+0xA1C):
        // a Troll with no order is a Troll with nothing to do (ADR-0203).
        GameDatabase db = Db;
        CreatureDef bile = db.CreatureById(Dk2TerrainFixture.BileDemonCreatureId);
        var state = new CreatureState { Level = 1 };

        Assert.Equal(
            "nothing_queued",
            JobRules.Refused(World(db), db, bile, state, JobType.Manufacture));
    }

    [Fact]
    public void ResearchRefusesWhenTheKeeperHasNothingToResearch()
    {
        // 0x004759D0 refuses while the owner's player+0x213, the research target,
        // is 0: a Warlock whose keeper has researched everything does not go to
        // the library.
        GameDatabase db = Db;
        CreatureDef goblin = db.CreatureById(GoblinId);
        WorldState world = World(db);
        var state = new CreatureState { Level = 1, OwnerPlayerId = Keeper };

        world.Player(Keeper).ResearchTarget = 0;
        Assert.Equal("nothing_to_research", JobRules.Refused(world, db, goblin, state, JobType.Research));

        world.Player(Keeper).ResearchTarget = 1;
        Assert.Null(JobRules.Refused(world, db, goblin, state, JobType.Research));
    }

    [Fact]
    public void TrainingRefusesAtTheCapAndTheCapIsTheShippedFour()
    {
        GameDatabase db = Db;
        CreatureDef goblin = db.CreatureById(GoblinId);

        WorldState world = World(db);
        Fund(world, 1000);

        Assert.Equal(4, db[VariableTypeId.TrainingRoomMaxExperienceLevel]);
        Assert.Null(JobRules.Refused(
            world, db, goblin,
            new CreatureState { Level = 3, OwnerPlayerId = Keeper }, JobType.Train));
        Assert.Equal(
            "at_training_cap",
            JobRules.Refused(
                world, db, goblin,
                new CreatureState { Level = 4, OwnerPlayerId = Keeper }, JobType.Train));
    }

    [Fact]
    public void ABrokeKeeperIsRefusedTheTrainingRoomBeforeAnyoneWalksAnywhere()
    {
        // The original's training handler tests the keeper's gold against the
        // per-second cost BEFORE it looks for a room, so poverty refuses the
        // job rather than interrupting it. This project had only the level half
        // of that test until Q205.
        GameDatabase db = Db;
        CreatureDef goblin = db.CreatureById(GoblinId);
        WorldState world = World(db);
        var state = new CreatureState { Level = 1, OwnerPlayerId = Keeper };

        Assert.Equal(5, TrainingRules.GoldPerSecond(db));

        // Nothing in the treasury: refused, and the reason names the keeper.
        Assert.Equal(
            "keeper_cannot_pay", JobRules.Refused(world, db, goblin, state, JobType.Train));

        // One short of the second is still short - the test is >=, not >.
        Fund(world, 4);
        Assert.Equal(
            "keeper_cannot_pay", JobRules.Refused(world, db, goblin, state, JobType.Train));

        // Exactly the price passes.
        Fund(world, 5);
        Assert.Null(JobRules.Refused(world, db, goblin, state, JobType.Train));
    }

    [Fact]
    public void SulkingNeedsALairWhichIsNotWhatTheNameSuggests()
    {
        // The Sulk handler refuses unless the creature sleeps at all, owns a
        // bed, and that bed sits in a room - then walks it there and enters
        // state 0x55, one away from the sleep handler's 0x51 and by exactly the
        // same route. Sulking is going to your lair and moping in it.
        Assert.Equal(RoomTypeId.Lair, JobRules.RoomFor(JobType.Sulk));
        Assert.Equal(RoomTypeId.Lair, JobRules.RoomFor(JobType.Sleep));

        // And a creature that needs no bed cannot sulk at all - which for the
        // shipped data is the Imp, the Skeleton and Horny.
        GameDatabase db = Db;
        Assert.Equal(
            "needs_no_bed",
            JobRules.Refused(
                World(db), db, db.CreatureById(Dk2TerrainFixture.ImpCreatureId),
                new CreatureState(), JobType.Sulk));
    }

    [Fact]
    public void TheGuardRoomIsTheOneRoomTypeReadStraightOutOfTheBinary()
    {
        // Every other mapping here follows from which room-finder the handler
        // calls. The Guard handler passes the literal 9 to its search, and 9 is
        // RoomTypeId.GuardRoom - the one that is confirmed rather than inferred.
        Assert.Equal(RoomTypeId.GuardRoom, JobRules.RoomFor(JobType.Guard));
        Assert.Equal(9, (byte)RoomTypeId.GuardRoom);
    }

    /// <summary>State 111 (<c>0x004855B0</c>) requests <c>0xD3</c> with the trainee's handle at its position when the
    /// melee swing at a dummy begins and it enters state 112; the spell branch and the no-machine swing ask nothing.</summary>
    [Fact]
    public void ATraineeBeginningAMeleeSwingAtTheDummyRequestsD3OnEveryEntryTo112()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        Fund(world, 10_000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        Dk2TerrainFixture.SetKnownIdentities(world);
        var events = new ListEventSink();
        GameSimulation sim = Simulation(db, world, events);

        var entries = new List<long>();
        var sounds = new List<(long Tick, ThingSoundRequest Sound, FpPosition3 At)>();
        int last = goblin.Dk2StateId, seen = 0;
        for (int t = 0; t < Second * 40; t++)
        {
            long now = world.CurrentTick.Value;
            sim.Tick();
            if (goblin.Dk2StateId == TrainingStep.WorkingState && last != TrainingStep.WorkingState)
            {
                entries.Add(now);
            }

            last = goblin.Dk2StateId;
            for (; seen < events.Events.Count; seen++)
            {
                if (events.Events[seen].ThingSound is { Event: ThingSoundEvent.Trained } sound)
                {
                    sounds.Add((events.Events[seen].Tick.Value, sound,
                        new FpPosition3(new Fp32(goblin.PosX), new Fp32(goblin.PosY), new Fp32(goblin.PosZ))));
                }
            }
        }

        Assert.NotEmpty(sounds);
        Assert.Equal((ushort)0xD3, (ushort)ThingSoundEvent.Trained);
        Assert.All(sounds, s =>
        {
            Assert.Contains(s.Tick, entries);   // only the tick that enters 112
            Assert.Equal("CREATURE_GOBLIN", s.Sound.Category);
            Assert.Equal(SoundSourceId.Of(new CreatureId(goblin.Id)), s.Sound.Source);
            Assert.Equal(s.At, s.Sound.Position);
            Assert.True(s.Sound.Voiced);
        });
    }
    /// <summary>The swing at the dummy is action 30, whose record carries <c>0xD3</c> too: <c>CreatureAction_Begin</c> asks it
    /// (<c>0x004968BC</c>) as the action begins, then state 111's own request follows (<c>0x004857CD</c>), so each entry to 112 hears
    /// <c>0xD3</c> twice, the action's first (docs/research/sound-effects-continuous.md section 2).</summary>
    [Fact]
    public void ATraineesSwingAsksD3FromTheActionBeginningThenFromTheStateHandlerOnTheSameTick()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.TrainingRoom, new TilePos(3, 3));
        Fund(world, 10_000);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        Dk2TerrainFixture.SetKnownIdentities(world);
        var events = new ListEventSink();
        GameSimulation sim = Simulation(db, world, events);

        var entries = new List<long>();
        int last = goblin.Dk2StateId;
        for (int t = 0; t < Second * 40; t++)
        {
            long now = world.CurrentTick.Value;
            sim.Tick();
            if (goblin.Dk2StateId == TrainingStep.WorkingState && last != TrainingStep.WorkingState)
            {
                entries.Add(now);
            }

            last = goblin.Dk2StateId;
        }

        Assert.NotEmpty(entries);
        foreach (long entry in entries)
        {
            SimEvent[] asked = [.. events.Events.Where(e => e.Tick.Value == entry
                && e.ThingSound is { Event: ThingSoundEvent.Trained, Source.Kind: SoundSourceKind.Creature })];
            Assert.Equal(2, asked.Length);
            Assert.All(asked, e => Assert.Equal("CREATURE_GOBLIN", e.ThingSound!.Value.Category));
        }
    }

}
