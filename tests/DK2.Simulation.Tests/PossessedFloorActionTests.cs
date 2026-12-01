// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class PossessedFloorActionTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = Keeper + 1;
    private static readonly TilePos Target = new TilePos(5, 5);

    private static (GameSimulation Sim, CreatureState Worker) Setup(bool art = true, bool worker = true, bool impenetrable = false)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        CreatureDef definition = basis.CreatureById(Dk2TerrainFixture.ImpCreatureId);
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (art)
        {
            slots[13] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 200, FramesPerSecond = 20 };
        }
        definition = definition with { ArtSlots = slots,
            Flags = worker ? definition.Flags | CreatureFlags.IsWorker : definition.Flags & ~CreatureFlags.IsWorker };
        var db = new GameDatabase(basis.Terrain.Values.Select(t => impenetrable && t.TerrainId == Dk2TerrainFixture.ClaimedPath
                ? t with { Flags = t.Flags | TerrainFlags.Impenetrable } : t), basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == definition.CreatureId ? definition : c),
            basis.Variables, basis.KeeperSpells.Values, traps: basis.Traps.Values, doors: basis.Doors.Values,
            objects: basis.Objects.Values, shots: basis.Shots.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20),
            [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < 19; y++)
        {
            for (int x = 1; x < 19; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }
        world.Tile(4, 5).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(4, 5).OwnerPlayerId = Keeper;
        world.Tile(Target).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(Target).OwnerPlayerId = Rival;
        world.Tile(Target).Health = 30000;
        CreatureState creature = world.SpawnCreature(db, definition.CreatureId, Keeper, Target);
        creature.Possessed = true;
        creature.TimeLastUsedMelee = -100;
        world.Player(Keeper).PossessedCreatureId = creature.Id;
        return (new GameSimulation(db, world, 1, [new PossessionSystem(), new TileWorkSystem(), new TileWorkSystem()]), creature);
    }

    private static void Press(GameSimulation sim, CreatureState worker)
    {
        var aim = new PossessionAim(new FpPosition3(new Fp32(worker.PosX), new Fp32(worker.PosY), new Fp32(worker.PosZ)),
            new Dk2Angle(0x200), new Dk2Angle(0x200));
        sim.Tick(InputFrame.Of(new ActPossessedCreatureCommand(Keeper, aim, true, new PossessedSlot(0))));
    }

    private static void EnablePoll(GameSimulation sim)
    {
        ((List<ISimulationSystem>)sim.Systems)[1] = new CreatureUpdateSystem();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BeginSavesActionSixWithoutApplyingWorkAndItsFirstPollEndsIt(bool art)
    {
        (GameSimulation sim, CreatureState worker) = Setup(art);
        Press(sim, worker);
        Assert.Equal(30000, sim.World.Tile(Target).Health);
        Assert.Empty(sim.World.PendingWork);
        Assert.Equal(6, CreatureCurrentAction.IndexOf(worker, sim.Database.CreatureById(worker.CreatureTypeId), sim.CurrentTick));
        Assert.Equal(Target, worker.ClaimAction.Target);
        Assert.Equal(13, worker.ActionArtSlot);
        Assert.Equal(-1, worker.ClaimActionTile);
        int experience = worker.ExperiencePoints;
        EnablePoll(sim);
        sim.Tick();
        int strike = TileWorkRules.PerApplication(sim.Database, TileWorkKind.AttackTile,
            EfficiencyRules.Modifier(worker, sim.Database.CreatureById(worker.CreatureTypeId)));
        Assert.Equal(30000 + strike, sim.World.Tile(Target).Health);
        Assert.False(CreatureCurrentAction.IsRunning(worker, sim.CurrentTick));
        Assert.Equal(experience, worker.ExperiencePoints);
        sim.Run(3);
        Assert.Equal(30000 + strike, sim.World.Tile(Target).Health);
    }

    [Fact]
    public void MovingAfterBeginStillStrikesTheSavedPoint()
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        Press(sim, worker);
        worker.PosX = CreatureState.CentreOf(7);
        worker.PosY = CreatureState.CentreOf(5);
        EnablePoll(sim);
        sim.Tick();
        Assert.True(sim.World.Tile(Target).Health < 30000);
        Assert.False(CreatureCurrentAction.IsRunning(worker, sim.CurrentTick));
    }

    [Theory]
    [InlineData(50)]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidationClearsThingsOnTheCurrentTileEvenWithoutAStrike(int health)
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        ThingProjection.Place(sim.World, sim.Database,
            [new TrapThing(new byte[16]) { X = 7, Y = 5, TrapId = Dk2TerrainFixture.SentryTrapId, PlayerId = Keeper, NumberOfShots = 1 },
             new TrapThing(new byte[16]) { X = 5, Y = 5, TrapId = Dk2TerrainFixture.SentryTrapId, PlayerId = Rival, NumberOfShots = 1 },
             new DoorThing(new byte[20]) { X = 7, Y = 5, DoorId = 1, PlayerId = Keeper, Unknown_0011 = new byte[3] },
             new DoorThing(new byte[20]) { X = 5, Y = 5, DoorId = 1, PlayerId = Rival, Unknown_0011 = new byte[3] }]);
        sim.World.Traps[0].Health = health;
        sim.World.Doors[0].Health = health;
        Press(sim, worker);
        worker.PosX = CreatureState.CentreOf(7);
        worker.PosY = CreatureState.CentreOf(5);
        sim.World.Tile(Target).OwnerPlayerId = Keeper;
        EnablePoll(sim);
        sim.Tick();
        Assert.Equal(30000, sim.World.Tile(Target).Health);
        Assert.Equal(0, sim.World.Traps[0].Health);
        Assert.True(sim.World.Traps[1].Health > 0);
        Assert.Equal(0, sim.World.Doors[0].Health);
        Assert.True(sim.World.Doors[1].Health > 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheCommandRequiresAWorkerEnemyFloorAndOwnFloorAdjacency(int guard)
    {
        (GameSimulation sim, CreatureState worker) = Setup(worker: guard != 0);
        if (guard == 1)
        {
            sim.World.Tile(Target).OwnerPlayerId = Keeper;
        }
        if (guard == 2)
        {
            sim.World.SetAllied(new PlayerId(Keeper), Rival, true);
        }
        if (guard == 3)
        {
            sim.World.Tile(4, 5).OwnerPlayerId = Rival;
        }
        Press(sim, worker);
        Assert.Equal(30000, sim.World.Tile(Target).Health);
        Assert.Equal(ClaimActionKind.None, worker.ClaimAction.Kind);
    }

    [Fact]
    public void PendingActionSurvivesCopyAndSaveAndHasAnIndependentHash()
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        Press(sim, worker);
        Assert.Equal(6, (int)worker.ClaimAction.Kind);
        ulong hash = sim.StateHash();
        worker.ClaimAction.Target = new TilePos(6, 5);
        Assert.NotEqual(hash, sim.StateHash());
        worker.ClaimAction.Target = Target;
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database,
            [new PossessionSystem(), new TileWorkSystem(), new TileWorkSystem()]);
        var copied = GameSimulation.Resume(sim.Database, WorldState.CopyOf(sim.World),
            SimRandom.Restore(sim.Rng.SaveState()), [new PossessionSystem(), new TileWorkSystem(), new TileWorkSystem()]);
        using (var stream = new MemoryStream())
        {
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.Navigation.Write(writer);
            }
            stream.Position = 0;
            using var reader = new BinaryReader(stream);
            copied.Navigation.Read(reader);
        }
        Assert.Equal(hash, restored.StateHash());
        Assert.Equal(hash, copied.StateHash());
        foreach (GameSimulation run in new[] { sim, restored, copied })
        {
            EnablePoll(run);
            run.Tick();
        }
        Assert.Equal(sim.StateHash(), restored.StateHash());
        Assert.Equal(sim.StateHash(), copied.StateHash());
        Assert.True(sim.World.Tile(Target).Health < 30000);
    }

    [Fact]
    public void EndingTheActionBeforePollCancelsItsStrike()
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        Press(sim, worker);
        ActionAnimationClock.Begin(worker, sim.Database.CreatureById(worker.CreatureTypeId), 5, sim.Rng);
        EnablePoll(sim);
        sim.Tick();
        Assert.Equal(30000, sim.World.Tile(Target).Health);
        Assert.False(CreatureCurrentAction.IsRunning(worker, sim.CurrentTick));
    }

    [Fact]
    public void OnlyWallsAroundTheActorsCurrentTileAreReleasedAfterTheSavedFloorFalls()
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        sim.World.Tile(Target).Health = 1;
        foreach (TilePos wall in new[] { new TilePos(5, 6), new TilePos(10, 11) })
        {
            sim.World.Tile(wall).TerrainId = Dk2TerrainFixture.ReinforcedWall;
            sim.World.Tile(wall).OwnerPlayerId = Rival;
            sim.World.Tile(wall).Health = 900;
        }
        Press(sim, worker);
        worker.PosX = CreatureState.CentreOf(10);
        worker.PosY = CreatureState.CentreOf(10);
        EnablePoll(sim);
        sim.Tick();
        Assert.Equal(Dk2TerrainFixture.DirtPath, sim.World.Tile(Target).TerrainId);
        Assert.Equal(Dk2TerrainFixture.ReinforcedWall, sim.World.Tile(5, 6).TerrainId);
        Assert.Equal(Dk2TerrainFixture.Rock, sim.World.Tile(10, 11).TerrainId);
    }

    [Fact]
    public void ImpenetrableFloorBeginsTheActionButTheApplierRefusesItWithoutCleanup()
    {
        (GameSimulation sim, CreatureState worker) = Setup(impenetrable: true);
        ThingProjection.Place(sim.World, sim.Database,
            [new TrapThing(new byte[16]) { X = 5, Y = 5, TrapId = Dk2TerrainFixture.SentryTrapId, PlayerId = Rival, NumberOfShots = 1 }]);
        int health = sim.World.Traps[0].Health;
        Press(sim, worker);
        Assert.Equal(6, (int)worker.ClaimAction.Kind);
        EnablePoll(sim);
        sim.Tick();
        Assert.Equal(30000, sim.World.Tile(Target).Health);
        Assert.Equal(health, sim.World.Traps[0].Health);
        Assert.False(CreatureCurrentAction.IsRunning(worker, sim.CurrentTick));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BeginRequestsE5OnlyAtTheStartOfItsClip(bool retained)
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        if (retained)
        {
            ActionAnimationClock.Begin(worker, sim.Database.CreatureById(worker.CreatureTypeId), 13, sim.Rng);
            ActionAnimationClock.Advance(worker, sim.Database.CreatureById(worker.CreatureTypeId));
            ActionAnimationClock.Advance(worker, sim.Database.CreatureById(worker.CreatureTypeId));
        }
        var events = new ListEventSink();
        sim.ObserveWith(events);
        Press(sim, worker);
        Assert.Equal(retained ? 0 : 1, events.Events.Count(e => e.ThingSound is { } sound && (ushort)sound.Event == 0xE5));
    }

    [Fact]
    public void ANewDigPressReplacesThePendingFloorCallback()
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        Press(sim, worker);
        worker.PosX = CreatureState.CentreOf(10);
        worker.PosY = CreatureState.CentreOf(10);
        sim.World.Tile(11, 10).TerrainId = Dk2TerrainFixture.Rock;
        sim.World.Tile(11, 10).Health = 30000;
        worker.TimeLastUsedMelee = -100;
        Press(sim, worker);
        EnablePoll(sim);
        sim.Tick();
        Assert.True(sim.World.Tile(11, 10).Health < 30000);
        Assert.Equal(30000, sim.World.Tile(Target).Health);
        Assert.False(CreatureCurrentAction.IsRunning(worker, sim.CurrentTick));
    }

    [Fact]
    public void ThePossessedChooserClearsTheClipDespiteARetainedAiFloorAttackJob()
    {
        (GameSimulation sim, CreatureState worker) = Setup();
        worker.Dk2StateId = ImpStates.For(TileWorkKind.AttackTile).Work;
        worker.TargetWork = TileWorkKind.AttackTile;
        worker.TargetTileIndex = sim.World.TileIndex(Target);
        Press(sim, worker);
        var observation = new ObserveEndedFloorAction();
        ((List<ISimulationSystem>)sim.Systems)[1] = new CreatureUpdateSystem(observation);
        sim.Tick();
        Assert.True(observation.Observed);
        Assert.Equal(ImpStates.For(TileWorkKind.AttackTile).Work, worker.Dk2StateId);
        Assert.Equal(0, worker.ActionArtSlot);
        Assert.False(worker.ClaimAction.OwnsClip);
        Assert.False(CreatureCurrentAction.IsRunning(worker, sim.CurrentTick));
    }

    private sealed class ObserveEndedFloorAction : ICreatureUpdateStep
    {
        public bool Observed;

        public string Name
        {
            get
            {
                return "ObserveEndedFloorAction";
            }
        }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            Assert.Equal(ClaimActionKind.None, creature.ClaimAction.Kind);
            Assert.True(creature.ClaimAction.OwnsClip);
            Assert.Equal(13, creature.ActionArtSlot);
            Observed = true;
        }
    }
}
