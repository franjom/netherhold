// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class TrainingCycleTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Vampire = Dk2TerrainFixture.VampireCreatureId;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PickupBeforeATrainingHitCancelsTheAction(bool spell)
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup(112, spell);
        ObjectState target = world.SpawnObject(db, spell ? (byte)29 : (byte)14, Keeper, 63);
        StartPendingHit(trainee, target, spell);
        var sim = new GameSimulation(db, world, 42,
            [new HandSystem(), new CreatureJobSystem()]);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, trainee.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command
        Assert.True(trainee.InHand);
        sim.Run(18);
        Assert.Equal(0, trainee.TrainingActionId);
        Assert.Equal(0, trainee.ActionUntilTick);
        Assert.Equal(0, target.ProcessState);
        Assert.Empty(world.Shots);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CombatEntryBeforeATrainingHitCancelsTheAction(bool spell)
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup(112, spell);
        ObjectState target = world.SpawnObject(db, spell ? (byte)29 : (byte)14, Keeper, 63);
        StartPendingHit(trainee, target, spell);
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), trainee, 199, 0));
        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem()]);
        sim.Run(20);
        Assert.Equal(0, trainee.TrainingActionId);
        Assert.Equal(0, trainee.ActionUntilTick);
        Assert.Equal(0, target.ProcessState);
        Assert.Empty(world.Shots);
    }

    /// <summary>At the limit 112 only goes idle (<c>0x00485806</c>): the blow begun lands all the same (<c>0x00498CA0</c>
    /// asks for no state), unless a walk ends the action first (<c>0x00471949</c>).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABlowBegunLandsAfterTheTraineeReachedItsLimit_UnlessAWalkEndsIt(bool walks)
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(112);
        ObjectState target = world.SpawnObject(db, 14, Keeper, 63);
        StartPendingHit(trainee, target, spell: false);
        trainee.TrainingActionStartedTick = 1 - CombatRules.TicksOf(db.CreatureById(Vampire).MeleeHitDelay);
        trainee.Level = (byte)TrainingRules.LevelCap(db);
        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem()]);
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, trainee.Dk2StateId);
        Assert.Equal(0, target.ProcessState);
        if (walks)
        {
            CreatureStateMachine.BeginTravel(new StateHookContext(world, db), trainee, 6, CreatureStateMachine.Idle);
        }

        sim.Tick();
        Assert.Equal(walks ? 0 : ObjectReactionRules.StruckProcess, target.ProcessState);
    }

    /// <summary>The action runner asks for no possession (<c>0x00489A68</c>): the blow begun lands for a possessed trainee
    /// as for any other.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABlowBegunLandsWhetherOrNotThePlayerPossessesTheTrainee(bool possessed)
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(112);
        ObjectState target = world.SpawnObject(db, 14, Keeper, 63);
        StartPendingHit(trainee, target, spell: false);
        trainee.TrainingActionStartedTick = -CombatRules.TicksOf(db.CreatureById(Vampire).MeleeHitDelay);
        trainee.Possessed = possessed;

        new GameSimulation(db, world, 42, [new CreatureJobSystem()]).Tick();

        Assert.Equal(ObjectReactionRules.StruckProcess, target.ProcessState);
    }

    /// <summary>A creature update that holds the status step alone polls the actions after its steps.</summary>
    [Fact]
    public void ABlowLandsInACreatureUpdateWithTheStatusStepAlone()
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(112);
        ObjectState target = world.SpawnObject(db, 14, Keeper, 63);
        StartPendingHit(trainee, target, spell: false);
        trainee.TrainingActionStartedTick = -CombatRules.TicksOf(db.CreatureById(Vampire).MeleeHitDelay);

        new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new CreatureStatusSystem())]).Tick();

        Assert.Equal(ObjectReactionRules.StruckProcess, target.ProcessState);
    }

    /// <summary>A possessed caster does not wait for its slot's delay (<c>0x004988DB</c>); another does.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APossessedTraineesSpellLeavesWithoutTheSlotsDelay(bool possessed)
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(112, spell: true);
        ObjectState target = world.SpawnObject(db, 14, Keeper, 63);
        StartPendingHit(trainee, target, spell: true);
        trainee.TrainingActionStartedTick = 0;
        trainee.Possessed = possessed;
        Assert.True(SpellRules.DelayTicks(db.CreatureById(Vampire), trainee.TrainingSpellSlot) > 0);

        new GameSimulation(db, world, 42, [new CreatureJobSystem()]).Tick();

        Assert.Equal(possessed, trainee.TrainingActionHitDone);
    }

    /// <summary>Actions run (<c>0x00489A68</c>) before the needs: the blow due on the turn hunger sends the trainee away
    /// still lands.</summary>
    [Fact]
    public void ABlowDueOnTheTurnANeedTakesTheTraineeAwayStillLands()
    {
        long leaves = 0;
        for (int run = 0; run < 2; run++)
        {
            (GameDatabase db, WorldState world, CreatureState trainee) = Setup(112, hungerFill: 1);
            for (int y = 7; y <= 9; y++)
            {
                for (int x = 1; x <= 5; x++)
                {
                    RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Hatchery), Keeper);
                }
            }

            for (int x = 1; x <= 5; x++)
            {
                world.Tile(x, 6).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, 6).OwnerPlayerId = Keeper;
            }

            world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, (8 * world.Width) + 3);
            ObjectState target = world.SpawnObject(db, 14, Keeper, 63);
            StartPendingHit(trainee, target, spell: false);
            trainee.TrainingActionStartedTick = run == 0 ? 90 : leaves - CombatRules.TicksOf(db.CreatureById(Vampire).MeleeHitDelay);
            trainee.HungerNeed = EatingRules.HungerFill(db, db.CreatureById(Vampire), trainee.Level);
            Assert.True(trainee.HungerNeed > 0);
            trainee.LastFoodAttemptTick = 5 - EatingRules.RetryTicks;
            var sim = new GameSimulation(db, world, 42, Dk2TerrainFixture.DefaultSystems());
            for (int i = 0; i < 20 && trainee.CurrentJob == JobType.Train && target.ProcessState == 0; i++)
            {
                sim.Tick();
            }

            Assert.NotEqual(JobType.Train, trainee.CurrentJob);
            Assert.Equal(0, trainee.TrainingActionId);
            Assert.Equal(run == 0 ? 0 : ObjectReactionRules.StruckProcess, target.ProcessState);
            leaves = sim.CurrentTick.Value - 1;
        }
    }

    /// <summary>The Training Room arm of the room contact (<c>0x004E86A3</c>, <c>0x004E8964</c>): an intruder that steps in
    /// on DK2's second disturbs a trainee in 112 within three tiles. Above a tenth of its unhappy bar in Treatment it goes to
    /// 109, else it is charged AngerNoWork and trains on.</summary>
    [Theory]
    [InlineData(true, 3, 112, true)]
    [InlineData(false, 3, 112, true)]
    [InlineData(true, 6, 112, false)]
    [InlineData(true, 3, 111, false)]
    public void AnIntruderInTheTrainingRoomDisturbsATraineeAtItsMachine(bool worried, int x, int state, bool reached)
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(state);
        for (int y = 1; y <= 5; y++)
        {
            RoomRules.Place(db, ref world.Tile(6, y), db.Room(RoomTypeId.TrainingRoom), Keeper);
        }

        int bar = CreatureAngerRules.UnhappyAt(db.CreatureById(Vampire)) / 10;
        trainee.Anger.Treatment = worried ? bar + 1 : bar;
        var sim = new GameSimulation(db, world, 42, [new RescueSystem()]);
        sim.Run(SimulationTiming.OriginalTicksPerGameSecond - 1);
        world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(x, 3));

        sim.Tick();

        Assert.Equal(reached && worried ? TrainingStep.DisturbedState : state, trainee.Dk2StateId);
        Assert.Equal(reached && !worried, trainee.Anger.Work > 0);
    }

    /// <summary>A creature at its own training (any state of that category) is no intruder (<c>0x004E86B2</c>).</summary>
    [Theory]
    [InlineData(TrainingStep.WorkingState, false)]
    [InlineData(1, true)]
    public void ATrainingCreatureDisturbsNoOther(int other, bool disturbs)
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(TrainingStep.WorkingState);
        trainee.Anger.Treatment = CreatureAngerRules.UnhappyAt(db.CreatureById(Vampire));
        var sim = new GameSimulation(db, world, 42, [new RescueSystem()]);
        sim.Run(SimulationTiming.OriginalTicksPerGameSecond - 1);
        CreatureState second = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(2, 3));
        StatePlacement.Place(second, other);

        sim.Tick();

        Assert.Equal(disturbs ? TrainingStep.DisturbedState : TrainingStep.WorkingState, trainee.Dk2StateId);
    }

    /// <summary>The watch over, an obstacle on the drawn tile sends it to 108 at once; a clear one is walked to (<c>0x00453600</c>).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheDisturbedTraineeWalksOnlyToAClearTile(bool obstacles)
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(TrainingStep.DisturbedState);
        foreach (ObjectState item in world.Objects.ToArray())
        {
            world.RemoveObject(item.Id);
        }

        byte obstacle = db.Objects.Values.First(o => o.Flags.HasFlag(ObjectFlags.Obstacle)).ObjectId;
        for (int i = 0; obstacles && i < 25; i++)
        {
            world.SpawnObject(db, obstacle, Keeper, ((1 + (i / 5)) * world.Width) + 1 + (i % 5));
        }

        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem()]);
        for (int i = 0; i < 4 && trainee.Dk2StateId == TrainingStep.DisturbedState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(obstacles ? TrainingRules.WalkToMachineState : 6, trainee.Dk2StateId);
    }

    /// <summary>109 (<c>0x004859E0</c>): AngerNoWork every turn, the swing ended for the watch of the intruder, which it
    /// hurries out; the intruder gone, a walk to a tile of the room and training again. No training cap stops it there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADisturbedTraineeWatchesTheIntruderThenTrainsOn(bool capped)
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup(TrainingStep.DisturbedState);
        ObjectState dummy = world.Objects.First(o => o.ObjectTypeId == 14);
        StartPendingHit(trainee, dummy, spell: false);
        CreatureState intruder = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, trainee.Tile);
        intruder.PosY += 0x800;
        trainee.Heading = 0x400;
        if (capped)
        {
            trainee.Level = 10;
        }

        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem(), new CreatureMovementSystem()]);
        sim.Run(2);
        Assert.Equal(TrainingStep.DisturbedState, trainee.Dk2StateId);
        Assert.Equal(intruder.Id, trainee.WatchedCreatureId);
        Assert.Equal(0, trainee.TrainingActionId);
        int charged = trainee.Anger.Work;
        sim.Tick();
        Assert.True(trainee.Anger.Work > charged && charged > 0);
        Assert.True(intruder.SpeedEffectTicks > 0);

        world.RemoveCreature(intruder.Id);
        HashSet<int> seen = TestWorld.WatchCreatureStates(sim, trainee, 80);
        Assert.Contains(TrainingRules.WalkToMachineState, seen);
        Assert.Contains(capped ? TrainingRules.CapRefusalState : TrainingStep.WorkingState, seen);
    }

    /// <summary>A load makes the Training Room's furniture anew (<c>0x0050BC9D</c>), so in ours a swing under way
    /// has lost its target, as after a rebuild in play; the trainee trains on at a new piece. In DK2 a new piece can get
    /// the old one's id, and the swing may find it (Q1880).</summary>
    [Fact]
    public void ASwingUnderWayWhenTheGameWasSavedHasLostItsTargetAfterALoad()
    {
        (GameDatabase db, WorldState world, CreatureState trainee) = Setup();
        ObjectState dummy = world.Objects.First(o => o.ObjectTypeId == 14 && o.AutoPlaced);
        StartPendingHit(trainee, dummy, spell: false);
        ISimulationSystem[] systems = [new CreatureJobSystem(), new CreatureMovementSystem()];
        byte[] save = WorldSnapshot.ToBytes(new GameSimulation(db, world, 42, systems));

        GameSimulation loaded = WorldSnapshot.LoadGame(save, db, systems);
        CreatureState swinging = loaded.World.Creatures.Single(c => c.Id == trainee.Id);
        Assert.DoesNotContain(loaded.World.Objects, o => o.Id == swinging.TrainingTargetObjectId);
        Assert.Contains(loaded.World.Objects, o => o.ObjectTypeId == 14 && o.AutoPlaced);
        bool struckNew = false;
        for (int i = 0; i < 400 && !struckNew; i++)
        {
            loaded.Tick();
            struckNew = swinging.TrainingActionId != 0 && loaded.World.Objects.Any(o => o.Id == swinging.TrainingTargetObjectId);
        }

        Assert.True(struckNew);
    }

    private static void StartPendingHit(CreatureState trainee, ObjectState target, bool spell)
    {
        trainee.TrainingActionId = spell ? (byte)31 : (byte)30;
        trainee.TrainingActionStartedTick = 0;
        trainee.TrainingTargetObjectId = target.Id;
        trainee.ActionUntilTick = 100;
    }

    private static (GameDatabase Db, WorldState World, CreatureState Trainee) Setup(int state = 108, bool spell = false, byte hungerFill = 0)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var clip = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 8, FramesPerSecond = 8 };
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        foreach (int slot in new[] { 1, 5, 6, 20 })
        {
            slots[slot] = clip;
        }

        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Vampire ? c with
            {
                ArtSlots = slots,
                HungerFill = hungerFill,
                Flags = c.Flags | CreatureFlags.CanBePickedUp,
                Spells = spell ? [new CreatureSpellSlot(Dk2TerrainFixture.FireballSpellId, 1, new Fp32(4096), 1)] : [],
            } : c),
            basis.Variables, basis.KeeperSpells.Values, objects: basis.Objects.Values,
            creatureSpells: basis.CreatureSpells.Values, shots: basis.Shots.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.TrainingRoom), Keeper);
            }
        }

        Dk2TerrainFixture.FurnishRooms(db, world);
        world.Tile(1, 1).GoldHeld = 100_000;
        CreatureState trainee = world.SpawnCreature(db, Vampire, Keeper, new TilePos(3, 3));
        trainee.CurrentJob = JobType.Train;
        StatePlacement.As(trainee, CreatureActivity.AtWork);
        StatePlacement.Place(trainee, state);
        trainee.HeldPlace = new RoomPlace(63, RoomCapacityRules.Units);
        trainee.JobTileIndex = 63;
        return (db, world, trainee);
    }

    [Fact]
    public void ATrainingDummyOnTheCurrentTileStillRequiresWalkingToItsStandOff()
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup();
        foreach (ObjectState item in world.Objects.ToArray())
        {
            world.RemoveObject(item.Id);
        }

        world.SpawnObject(db, 14, Keeper, 63);
        var sim = new GameSimulation(db, world, 42, [new CreatureMovementSystem(), new CreatureJobSystem()]);
        sim.Run(2);
        Assert.Equal(CreatureState.CentreOf(3), trainee.StateTargetX);
        Assert.Equal(CreatureState.CentreOf(3), trainee.StateTargetY);
        Assert.True(trainee.HasRoute);
        Assert.Equal(1, trainee.Body.PathTotalCount);
        long dx = (trainee.Body.PathTargetPos.X >> 4) - trainee.StateTargetX;
        long dy = (trainee.Body.PathTargetPos.Y >> 4) - trainee.StateTargetY;
        Assert.InRange(dx * dx + dy * dy, 2045L * 2045, 2049L * 2049);
        for (int i = 0; i < 100 && trainee.Dk2StateId != 112; i++)
        {
            sim.Tick();
        }

        Assert.Equal(112, trainee.Dk2StateId);
        Assert.True(Math.Abs(trainee.PosX - trainee.StateTargetX) > 512 || Math.Abs(trainee.PosY - trainee.StateTargetY) > 512);
    }

    [Fact]
    public void TrainingNaturallyWalksToADummyStrikesItAndChoosesAgain()
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup();
        Assert.Contains(world.Objects, o => o.ObjectTypeId == 14);
        var sim = new GameSimulation(db, world, 42, [new CreatureMovementSystem(), new CreatureJobSystem()]);
        var seen = new HashSet<int>();
        bool struck = false;
        for (int i = 0; i < 100; i++)
        {
            sim.Tick();
            seen.Add(CreatureStateTable.Get(trainee.Dk2StateId).IsUtility ? trainee.UtilityNewState : trainee.Dk2StateId);
            struck |= world.Objects.Any(o => o.ObjectTypeId == 14 && o.ProcessState == 18);
        }
        Assert.Subset(seen, new HashSet<int> { 108, 111, 112 });
        Assert.True(struck);
        Assert.Equal(JobType.Train, trainee.CurrentJob);
    }

    [Fact]
    public void ATraineeMovedAfterItsFirstWorkingTurnEndsItsAction()
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup();
        var sim = new GameSimulation(db, world, 42, [new CreatureMovementSystem(), new CreatureJobSystem()]);
        for (int i = 0; i < 100 && trainee.Dk2StateId != 112; i++)
        {
            sim.Tick();
        }

        Assert.Equal(112, trainee.Dk2StateId);
        sim.Tick();
        trainee.PosX += 32;
        sim.Tick();
        Assert.Equal(108, trainee.Dk2StateId);
        Assert.Equal(0, trainee.TrainingActionId);
    }

    [Fact]
    public void TrainingSpellStartsItsCooldownAndLaunchesAfterTheShotDelay()
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup(spell: true);
        foreach (ObjectState item in world.Objects.ToArray())
        {
            world.RemoveObject(item.Id);
        }

        world.SpawnObject(db, 29, Keeper, 63);
        var sim = new GameSimulation(db, world, 42, [new CreatureMovementSystem(), new CreatureJobSystem()]);
        for (int i = 0; i < 100 && trainee.TrainingActionId != 31; i++)
        {
            sim.Tick();
        }

        Assert.Equal(31, trainee.TrainingActionId);
        Assert.Equal(112, trainee.Dk2StateId);
        Assert.Equal(trainee.TrainingActionStartedTick, trainee.SpellStamps[0]);
        Assert.Empty(world.Shots);
        sim.Tick();
        Assert.Empty(world.Shots);
        for (int i = 0; i < 10 && world.Shots.Count == 0; i++)
        {
            sim.Tick();
        }

        Assert.Single(world.Shots);
    }

    [Theory]
    [InlineData(111)]
    [InlineData(112)]
    public void MachineAndWorkingStatesRefuseTheTrainingCap(int state)
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup(state);
        trainee.Level = (byte)TrainingRules.LevelCap(db);
        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem()]);
        sim.Tick();
        Assert.Equal(1, trainee.Dk2StateId);
        Assert.Equal(JobType.None, trainee.CurrentJob);
    }

    [Fact]
    public void ATrainingHitRunsTheDummyReactionOnTheSameDefaultTick()
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup(112);
        ObjectState target = world.Objects.First(o => o.ObjectTypeId == 14);
        trainee.TrainingActionId = 30;
        trainee.TrainingActionStartedTick = 0;
        trainee.TrainingTargetObjectId = target.Id;
        trainee.ActionUntilTick = 100;
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, 42, TrainingPipeline());
        for (int i = 0; i < 20 && target.ProcessState != 18; i++)
        {
            sim.Tick();
        }

        Assert.Equal(18, target.ProcessState);
        Assert.Equal(1, target.ProcessAgeTicks);
        Assert.Equal(0x200, target.TimerTicks);
    }

    [Fact]
    public void ATrainingShotTakesItsFirstStepOnTheSameDefaultTick()
    {
        (GameDatabase? db, WorldState? world, CreatureState? trainee) = Setup(112, spell: true);
        ObjectState target = world.SpawnObject(db, 29, Keeper, 84);
        trainee.TrainingActionId = 31;
        trainee.TrainingActionStartedTick = 0;
        trainee.TrainingTargetObjectId = target.Id;
        trainee.ActionUntilTick = 100;
        var sim = new GameSimulation(db, world, 42, TrainingPipeline());
        for (int i = 0; i < 20 && world.Shots.Count == 0; i++)
        {
            sim.Tick();
        }

        ShotState shot = Assert.Single(world.Shots);
        Assert.Equal(1, shot.Age);
        Assert.False(shot.CastByPossessed);
        Assert.NotEqual((trainee.PosX, trainee.PosY), (shot.PosX, shot.PosY));
    }

    // The default order, cut to the trainee's update and what its action makes.
    private static ISimulationSystem[] TrainingPipeline()
    {
        return [
        new CreatureUpdateSystem(new CreatureJobSystem(), new CreatureMovementSystem()),
        new ShotSystem(),
        new ObjectMovementSystem(),
    ];
    }
}
