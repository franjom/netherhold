// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The dispatcher <c>0x00476FC0</c>'s order in one creature's turn: the hold, the category hook, need anger, the
/// needs routine, the mood choosers, then one state handler.</summary>
public sealed class CreatureTurnOrderTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte MoodyId = 61;
    private const int ResearchState = 53;
    private const int WalkState = 6;
    private const int WalkToRoomState = 7;
    private const int FightState = 199;
    private const int ChickenState = 96;
    private static readonly TilePos Spot = new TilePos(2, 2);

    [Fact]
    public void NeedAngerIsChargedOnEveryTurn()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        GameSimulation sim = Sim(db, world, null, new CreatureAngerSystem());
        int perTurn = SimulationTiming.LoaderRatePerTick(db.CreatureById(MoodyId).AngerNoLair);
        for (int turn = 1; turn <= 5; turn++)
        {
            sim.Tick();
            Assert.Equal(turn * perTurn, moody.Anger.Lair);
        }
    }

    [Fact]
    public void AnAngerAddWritesTheBandAtOnce()
    {
        (GameDatabase db, _, CreatureState moody) = Start();
        CreatureDef definition = db.CreatureById(MoodyId);
        CreatureAngerRules.Apply(definition, moody, AngerBucket.Work, CreatureAngerRules.UnhappyAt(definition) + 1);
        Assert.Equal(CreatureMood.Unhappy, moody.Mood);
        CreatureAngerRules.Apply(definition, moody, AngerBucket.Work, -CreatureAngerRules.Ceiling);
        Assert.Equal(CreatureMood.Content, moody.Mood);
    }

    [Theory]
    [InlineData(CreatureMood.Angry)]
    [InlineData(CreatureMood.Unhappy)]
    public void AChooserTakesAWorkingCreatureOnAnyTurnAndSkipsItsHandler(CreatureMood mood)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        StatePlacement.Place(moody, ResearchState);
        SetMood(db, moody, mood);
        GameSimulation sim = Sim(db, world, null, new CreatureJobSystem());

        sim.Tick();   // not the last turn of a second

        Assert.Equal(JobType.Leave, moody.CurrentJob);
        Assert.Equal(LeavingRules.ChoosingState, moody.Dk2StateId);   // 194, its handler not yet run
        Assert.False(moody.LeavingDungeon);
        Assert.Equal(0, moody.StateEnteredTick);
    }

    /// <summary>The chooser's lair attempt in the Lair itself: 80's handler, which would lay the bed, waits a turn.</summary>
    [Fact]
    public void AChoiceSpendsTheTurnsHandler()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        RoomRules.Place(db, ref world.Tile(Spot), db.Room(RoomTypeId.Lair), Keeper);
        SetMood(db, moody, CreatureMood.Angry);
        moody.NextSleepTryTick = new GameTick(1000);
        GameSimulation sim = Sim(db, world, null, new CreatureNeedsSystem(jobs: new CreatureJobSystem()), new CreatureSleepSystem());

        sim.Tick();
        Assert.Equal(CreatureActivity.SeekingLair, moody.Activity);
        Assert.False(LairRules.HasBed(world, db, moody));
        sim.Tick();
        Assert.True(LairRules.HasBed(world, db, moody));
    }

    [Theory]
    [InlineData("rebel")]
    [InlineData("follower")]
    [InlineData("call")]
    [InlineData("bound")]
    public void OneThatDoesNotMindItsNeedsTakesNoAngerAndDrawsNoJob(string reason)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        StatePlacement.Place(moody, ResearchState);
        SetMood(db, moody, CreatureMood.Angry);
        moody.RebelActive = reason == "rebel";
        moody.FollowLeaderId = reason == "follower" ? 99 : 0;
        moody.HeedingCallToArms = reason == "call";
        moody.CombatPitFighter = reason == "bound";
        int lair = moody.Anger.Lair;
        var sink = new ListEventSink();
        Sim(db, world, sink, new CreatureAngerSystem(), new CreatureJobSystem()).Tick();

        Assert.Equal(lair, moody.Anger.Lair);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "creature_angry");
        Assert.NotEqual(JobType.Leave, moody.CurrentJob);
    }

    [Theory]
    [InlineData(LairRules.MakingAHomeState)]
    [InlineData(LairRules.SleepingState)]
    [InlineData(EatingRules.FindHatcheryState)]
    public void ACreatureAtANeedIsLeftToIt(int state)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        StatePlacement.Place(moody, state);
        SetMood(db, moody, CreatureMood.Angry);
        var sink = new ListEventSink();
        Sim(db, world, sink, new CreatureNeedsSystem(jobs: new CreatureJobSystem())).Tick();

        Assert.Equal(state, moody.Dk2StateId);
        Assert.Empty(sink.Events);
    }

    [Fact]
    public void ADyingCreatureIsChargedButChoosesNothing()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        SetMood(db, moody, CreatureMood.Angry);
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), moody));
        int lair = moody.Anger.Lair;
        var sink = new ListEventSink();
        Sim(db, world, sink, new CreatureNeedsSystem(anger: new CreatureAngerSystem(), jobs: new CreatureJobSystem())).Tick();

        Assert.True(moody.Anger.Lair > lair);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "creature_angry");
    }

    [Fact]
    public void ALeaverStillDrawsEveryFiveSeconds()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        StatePlacement.Place(moody, LeavingRules.ChoosingState);
        SetMood(db, moody, CreatureMood.Angry);
        var sink = new ListEventSink();
        Sim(db, world, sink, new CreatureNeedsSystem(jobs: new CreatureJobSystem())).Tick();
        Assert.Contains(sink.Events, e => e.Kind == "creature_angry");
    }

    [Fact]
    public void APayTrySilencesTheChoosersWhateverIsOwed()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        SetMood(db, moody, CreatureMood.Angry);
        moody.NextPayTryTick = 0;
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, sink, new PaydaySystem(), new CreatureJobSystem());

        sim.Tick();
        Assert.DoesNotContain(sink.Events, e => e.Kind == "creature_angry");
        sim.Tick();
        Assert.Equal(1, Assert.Single(sink.Events, e => e.Kind == "creature_angry").Tick.Value);
    }

    [Fact]
    public void AWoundedCreatureTriesForItsPayBeforeItsBed()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintLair(db, world);
        moody.Health = 1;
        moody.NextPayTryTick = 0;
        GameSimulation sim = Sim(db, world, null, new CreatureSleepSystem(), new PaydaySystem());

        sim.Tick();
        Assert.Equal(CreatureActivity.Idle, moody.Activity);
        sim.Tick();
        Assert.Equal(CreatureActivity.SeekingLair, moody.Activity);
    }

    [Fact]
    public void AHandFedCreatureIsNotAskedAboutItsNeeds()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintLair(db, world);
        StatePlacement.Place(moody, 95);
        moody.SleepDebtTicks = 100;
        moody.HungerNeed = 5;
        moody.NextPayTryTick = 0;
        moody.LastSleptTick = new GameTick(-1_000_000);
        Sim(db, world, null, new CreatureNeedsSystem(new CreatureEatSystem(), new CreatureSleepSystem(), new PaydaySystem())).Tick();

        Assert.Equal((95, 0L, 100), (moody.Dk2StateId, moody.NextPayTryTick, moody.SleepDebtTicks));
        Assert.Equal(-1_000_000, moody.LastSleptTick.Value);
    }

    [Fact]
    public void AMealFoundEndsTheRoutineBeforeTheSleepClock()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintHatchery(db, world);
        moody.Hungry(1);
        moody.LastFoodAttemptTick = -100;
        moody.LastSleptTick = new GameTick(-1_000_000);
        GameSimulation sim = Sim(db, world, null, new CreatureEatSystem(), new CreatureSleepSystem());

        sim.Tick();

        Assert.Equal(CreatureActivity.SeekingFood, moody.Activity);
        Assert.Equal((-1_000_000, 0), (moody.LastSleptTick.Value, moody.SleepDebtTicks));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACreatureStruckDownThisTurnGoesForNothing(bool struckDown)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintLair(db, world);
        Assert.True(LairRules.PlaceBed(world, db, moody, world.TileIndex(new TilePos(6, 2))) is not null);
        moody.SleepDebtTicks = 100;
        moody.NextSleepTryTick = new GameTick(0);
        moody.CollapseDue = struckDown;
        Sim(db, world, null, new CreatureNeedsSystem(sleep: new CreatureSleepSystem())).Tick();

        Assert.Equal(struckDown ? CreatureActivity.Idle : CreatureActivity.GoingToSleep, moody.Activity);
        Assert.Equal(struckDown ? 0 : 4, moody.NextSleepTryTick.Value);
    }

    [Fact]
    public void ARebelIsBusyForEveryNeed()
    {
        (_, WorldState world, CreatureState moody) = Start();
        Assert.False(NeedRules.IsBusy(world, moody, 0));
        moody.RebelActive = true;
        Assert.True(NeedRules.IsBusy(world, moody, 0));
    }

    // ---- the needs routine's and the choosers' own tests -------------------------

    [Fact]
    public void ABusyCreatureSpendsItsFoodTry()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintHatchery(db, world);
        moody.Hungry(1);
        moody.LastFoodAttemptTick = -100;
        moody.FollowLeaderId = 99;
        Sim(db, world, null, new CreatureNeedsSystem(new CreatureEatSystem())).Tick();

        Assert.Equal((CreatureActivity.Idle, 0L), (moody.Activity, moody.LastFoodAttemptTick));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWoundSendsNoOneToBedFromAStateThatRefusesSleep(bool refused)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintLair(db, world);
        moody.Health = 1;
        if (refused)
        {
            StatePlacement.Place(moody, ChickenState);
            Assert.False(NeedRules.Admits(moody, CreatureStateCategory.Sleeping));
            Assert.False(NeedRules.IsBusy(world, moody, 0));
            Assert.False(NeedRules.InNeedGroup(moody));
        }

        Sim(db, world, null, new CreatureNeedsSystem(sleep: new CreatureSleepSystem())).Tick();

        Assert.Equal(!refused, moody.Activity == CreatureActivity.SeekingLair);
    }

    [Theory]
    [InlineData("possessed")]
    [InlineData("horny")]
    public void ThePossessedAndTheHornyTakeNoAngerAndDrawNoJob(string reason)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start(horny: reason == "horny");
        SetMood(db, moody, CreatureMood.Angry);
        moody.Possessed = reason == "possessed";
        moody.NextPayTryTick = reason == "possessed" ? 0 : 1000;
        int lair = moody.Anger.Lair;
        var sink = new ListEventSink();
        Sim(db, world, sink, new CreatureAngerSystem(), new PaydaySystem(), new CreatureJobSystem()).Tick();

        Assert.Equal((lair, reason == "possessed" ? 0L : 1000L), (moody.Anger.Lair, moody.NextPayTryTick));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "creature_angry");
    }

    [Theory]
    [InlineData(ResearchState, 0, true)]
    [InlineData(FightState, 0, false)]
    [InlineData(WalkState, ResearchState, true)]
    [InlineData(WalkState, FightState, false)]
    public void AFighterDoesNotMindItsNeedsNorOnItsWayBackToTheFight(int state, int resume, bool minds)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        StatePlacement.Place(moody, state);
        moody.UtilityNewState = resume;
        Assert.Equal(minds, NeedRules.MindsItsNeeds(world, db.CreatureById(MoodyId), moody));
    }

    [Fact]
    public void ACreatureWalkingToItsPayStillTriesAndPassesTheChoosers()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        SetMood(db, moody, CreatureMood.Angry);
        StatePlacement.Place(moody, WalkState);
        moody.UtilityNewState = PaydayRules.ArrivingState;
        moody.NextPayTryTick = 0;
        var sink = new ListEventSink();
        Sim(db, world, sink, new CreatureNeedsSystem(pay: new PaydaySystem(), jobs: new CreatureJobSystem())).Tick();

        Assert.Equal(NeedRules.RetryTurns, moody.NextPayTryTick);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "creature_angry");
    }

    /// <summary>Ours (Q2617): neither chooser asks a creature in the hand.</summary>
    [Theory]
    [InlineData(CreatureMood.Angry)]
    [InlineData(CreatureMood.Unhappy)]
    public void ACreatureInTheHandDrawsNoJob(CreatureMood mood)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        SetMood(db, moody, mood);
        moody.InHand = true;
        Sim(db, world, null, new CreatureNeedsSystem(jobs: new CreatureJobSystem())).Tick();

        Assert.Equal((0L, 0L), (moody.LastAngryChoiceTick, moody.LastUnhappyChoiceTick));
    }

    [Fact]
    public void ATorturerCalledAwayGivesUpItsVictimsTile()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        SetMood(db, moody, CreatureMood.Angry);
        moody.TortureTargetTile = 5;
        Sim(db, world, null, new CreatureNeedsSystem(jobs: new CreatureJobSystem())).Tick();

        Assert.Equal((JobType.Leave, -1), (moody.CurrentJob, moody.TortureTargetTile));
    }

    /// <summary>The routine drops the bedless attempt's success (<c>0x0046F472</c>), so the creature that just set out
    /// for a Lair goes on to its chooser. Its due pay try is refused by the mask, read anew (<c>0x00477F22</c>).</summary>
    [Fact]
    public void AnAttemptForALairDoesNotKeepTheChoosersOut()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintLair(db, world);
        SetMood(db, moody, CreatureMood.Angry);
        moody.SleepDebtTicks = 100;
        moody.NextSleepTryTick = new GameTick(0);
        moody.NextPayTryTick = 0;
        Sim(db, world, null, new CreatureNeedsSystem(null, new CreatureSleepSystem(), new PaydaySystem(), null, new CreatureJobSystem())).Tick();

        Assert.Equal((4L, 0L, 1L), (moody.NextSleepTryTick.Value, moody.NextPayTryTick, moody.LastAngryChoiceTick));
    }

    /// <summary>A hungry creature still holding its old route: 91's handler replaces it in the turn the need is served.</summary>
    [Fact]
    public void AMealFoundReplacesTheOldRouteInTheSameTurn()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        PaintHatchery(db, world);
        moody.Hungry(1);
        moody.LastFoodAttemptTick = -100;
        moody.Body.PathTotalCount = 1;
        moody.Body.PathTotalDist = 4096;
        moody.Body.PathFinished = false;
        Assert.True(moody.HasRoute);
        Sim(db, world, null, new CreatureEatSystem()).Tick();

        Assert.Equal((WalkToRoomState, EatingRules.InHatcheryState), (moody.Dk2StateId, moody.UtilityNewState));
    }

    [Theory]
    [InlineData(ResearchState, true)]
    [InlineData(PortalRules.JoiningState, false)]
    public void ACreatureStillJoiningDoesNotGoForItsPay(int state, bool goes)
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        ref TileState vault = ref world.Tile(6, 2);
        vault.TerrainId = Dk2TerrainFixture.TreasuryTerrain;
        vault.GoldHeld = 2000;
        StatePlacement.Place(moody, state);
        moody.WageOwed = 100;
        moody.NextPayTryTick = 0;
        Sim(db, world, null, new CreatureNeedsSystem(pay: new PaydaySystem())).Tick();

        Assert.Equal(goes, moody.Activity == CreatureActivity.SeekingWages);
    }

    // ---- job 22's hold (0x00486CC0, wait-hold.md) -------------------------------

    [Fact]
    public void AWaitHoldsTheHeroForTheGamesTurnPlusOneTurns()
    {
        (GameDatabase db, WorldState world, _) = Start();
        CreatureState hero = null!;
        const int startTick = 6;
        long set = -1;
        var sim = new GameSimulation(db, world, 1, [new Probe(context =>
        {
            if (context.Tick.Value == startTick)
            {
                hero = world.SpawnCreature(db, MoodyId, PlayerIds.Good, Spot);
                hero.GoodJob = JobType.Wait;
                Assert.True(HeroJobRules.Dispatch(context, "test", hero));
                set = hero.SuspendTicks;
            }
        }), new HeroSystem()]);

        sim.Run(startTick + 1);
        // DK2's turn is 7, so eight held turns, the first already spent in this update.
        Assert.Equal((HeroJobRules.WaitingState, 8L, 7L), (hero.Dk2StateId, set, hero.SuspendTicks));
        long age = sim.World.CurrentTick.Value - hero.StateEnteredTick;
        sim.Run(7);
        Assert.Equal((0L, false), (hero.ActionUntilTick, hero.HasRoute));   // 176's handler has not run
        Assert.Equal((HeroJobRules.WaitingState, 0L), (hero.Dk2StateId, hero.SuspendTicks));
        Assert.Equal(age, sim.World.CurrentTick.Value - hero.StateEnteredTick);   // held turns do not age the state (0x00477025)
        sim.Tick();
        Assert.True(hero.ActionUntilTick > 0 || hero.HasRoute);
    }

    [Fact]
    public void AHeldTurnRunsNothingOfTheDispatch()
    {
        (GameDatabase db, WorldState world, CreatureState moody) = Start();
        SetMood(db, moody, CreatureMood.Angry);
        moody.SuspendTicks = 2;
        int lair = moody.Anger.Lair;
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, sink, new CreatureAngerSystem(), new CreatureJobSystem());

        sim.Run(2);
        Assert.Equal((0L, lair), (moody.SuspendTicks, moody.Anger.Lair));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "creature_angry");
        sim.Tick();
        Assert.True(moody.Anger.Lair > lair);
        Assert.Contains(sink.Events, e => e.Kind == "creature_angry");
    }

    [Fact]
    public void AnyChangeOfStateBreaksTheHold()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Start(PlayerIds.Good);
        StatePlacement.Place(hero, HeroJobRules.WaitingState);
        hero.SuspendTicks = 4000;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), hero, CreatureStateMachine.Idle, 0));
        Assert.Equal(0, hero.SuspendTicks);
    }

    [Fact]
    public void TheHoldIsHashedAndSaved()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Start(PlayerIds.Good);
        var sim = new GameSimulation(db, world, 1, []);
        ulong free = sim.StateHash();
        hero.SuspendTicks = 4000;
        Assert.NotEqual(free, sim.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, []);
        Assert.Equal(4000, Assert.Single(restored.World.Creatures).SuspendTicks);
    }

    private static GameSimulation Sim(GameDatabase db, WorldState world, ListEventSink? sink, params ICreatureUpdateStep[] steps)
    {
        var sim = new GameSimulation(db, world, 1, [new CreatureUpdateSystem(steps)]);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    private static void SetMood(GameDatabase db, CreatureState creature, CreatureMood mood)
    {
        CreatureDef definition = db.CreatureById(creature.CreatureTypeId);
        CreatureAngerRules.Apply(definition, creature, AngerBucket.Lair,
            mood == CreatureMood.Angry ? CreatureAngerRules.Ceiling + 1 : CreatureAngerRules.UnhappyAt(definition) + 1);
    }

    private static void PaintLair(GameDatabase db, WorldState world)
    {
        for (int i = 0; i < 9; i++)
        {
            RoomRules.Place(db, ref world.Tile(5 + (i % 3), 1 + (i / 3)), db.Room(RoomTypeId.Lair), Keeper);
        }
    }

    private static void PaintHatchery(GameDatabase db, WorldState world)
    {
        for (int i = 0; i < 9; i++)
        {
            RoomRules.Place(db, ref world.Tile(5 + (i % 3), 1 + (i / 3)), db.Room(RoomTypeId.Hatchery), Keeper);
        }

        world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, (2 * world.Width) + 6);
    }

    /// <summary>A creature whose every mood table is a job that is always taken, on claimed floor, with no need due.</summary>
    private static (GameDatabase, WorldState, CreatureState) Start(byte owner = Keeper, bool horny = false)
    {
        CreatureJobPreference[] table = [new CreatureJobPreference(JobType.Leave, 0, 0, 100)];
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = MoodyId, Name = "Moody", UnhappyJobs = table, AngryJobs = table,
            Flags = Dk2TerrainFixture.Goblin().Flags | (horny ? CreatureFlags.IsHorny : 0),
        });
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 8; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper;
            }
        }

        LairOffer.Offer(world, Keeper);
        CreatureState creature = world.SpawnCreature(db, MoodyId, owner, Spot).Unstaggered();
        creature.NextPayTryTick = 1000;
        return (db, world, creature);
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _run;

        public Probe(Action<SimulationContext> run)
        {
            _run = run;
        }

        public string Name { get { return "turn_order_test"; } }

        public void Execute(SimulationContext context)
        {
            _run(context);
        }
    }
}
