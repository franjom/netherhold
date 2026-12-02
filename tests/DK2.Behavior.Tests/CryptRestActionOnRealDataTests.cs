// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class CryptRestActionOnRealDataTests
{
    [InstallTheory]
    [InlineData(5, 5)]
    [InlineData(34, 8)]
    public void HealingWaitsFiveTurnsThenReachesOnlyTheOwnerChain(byte species, int gain)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(species);
        CreatureState friend = world.SpawnCreature(database, 7, actor.OwnerPlayerId, new TilePos(4, 3));
        CreatureState enemy = world.SpawnCreature(database, 7, PlayerIds.Good, new TilePos(5, 3));
        actor.Health = friend.Health = enemy.Health = 1;
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.Run(5);
        Assert.Equal(1, friend.Health);
        simulation.Tick();
        Assert.Equal(1 + gain, actor.Health);
        Assert.Equal(1 + gain, friend.Health);
        Assert.Equal(1, enemy.Health);
        Assert.Equal(actor.OwnerPlayerId, friend.HealthSourcePlayerId);
        Assert.Equal(new GameTick(simulation.CurrentTick.Value - 1), actor.CryptRestActionTick);
    }

    [InstallTheory]
    [InlineData(13, 6, 5)]
    [InlineData(37, 6, 5)]
    [InlineData(21, 8, 2)]
    [InlineData(2, 4, 4)]
    [InlineData(26, 4, 4)]
    [InlineData(31, 4, 4)]
    [InlineData(29, 6, 4)]
    public void PrayerUsesTheSignedDataAmountDividedTowardZeroForEveryBucket(byte species, int threshold, int divisor)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(species);
        CreatureState target = world.SpawnCreature(database, 7, actor.OwnerPlayerId, new TilePos(4, 3));
        for (int bucket = 0; bucket < 6; bucket++) { target.Anger[(AngerBucket)bucket] = 1000; }
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.Run(threshold + 1);
        Assert.Equal(1000, target.Anger[AngerBucket.Lair]);
        simulation.Tick();
        int expected = 1000 + (short)database[VariableTypeId.ModifyCreatureAngerWhilePrayingPerSecond] / divisor;
        for (int bucket = 0; bucket < 6; bucket++) { Assert.Equal(expected, target.Anger[(AngerBucket)bucket]); }
    }

    [InstallTheory]
    [InlineData(17, 9, 12)]
    [InlineData(25, 9, 12)]
    [InlineData(30, 9, 12)]
    [InlineData(4, 11, 2)]
    [InlineData(6, 11, 2)]
    [InlineData(7, 11, 2)]
    [InlineData(9, 11, 2)]
    [InlineData(10, 11, 2)]
    [InlineData(11, 11, 2)]
    [InlineData(12, 11, 2)]
    [InlineData(22, 11, 2)]
    [InlineData(32, 11, 2)]
    [InlineData(33, 11, 2)]
    [InlineData(35, 11, 2)]
    [InlineData(36, 11, 2)]
    [InlineData(38, 11, 2)]
    [InlineData(39, 11, 2)]
    [InlineData(43, 11, 2)]
    public void AnimalEffectsUseTheWestCentreAndCreationThenHeadingRandomOrder(byte species, byte objectType, int threshold)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(species);
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.Run(threshold + 1);
        Assert.Empty(world.Objects);
        var expectedRandom = SimRandom.Restore(simulation.Rng.SaveState());
        var expectedWorld = WorldState.CopyOf(world);
        var expectedSimulation = GameSimulation.Resume(database, expectedWorld, expectedRandom);
        ObjectState expected = expectedWorld.SpawnObject(database, objectType, actor.OwnerPlayerId, 3 * world.Width + 2);
        int heading = expectedRandom.NextInt(2047);
        simulation.Tick();
        ObjectState made = Assert.Single(world.Objects);
        Assert.Equal(objectType, made.ObjectTypeId);
        Assert.Equal(actor.OwnerPlayerId, made.OwnerPlayerId);
        Assert.Equal(CreatureState.CentreOf(2), made.PosX);
        Assert.Equal(CreatureState.CentreOf(3), made.PosY);
        Assert.Equal(0, made.PosZ);
        Assert.Equal(heading, made.Heading);
        Assert.Equal(expected.ChickenScale, made.ChickenScale);
        Assert.Equal(expectedRandom.SaveState(), simulation.Rng.SaveState());
        Assert.Equal(objectType == HatcheryRules.ChickenObjectId ? (byte)ChickenProcess.Loose : database.ObjectById(objectType)!.StartState,
            made.ProcessState);
    }

    [InstallTheory]
    [InlineData(3, 12, 4096)]
    [InlineData(15, 12, 4096)]
    [InlineData(41, 20, 12288)]
    public void TremorUsesRawDurationTicksAndTheWestCentre(byte species, ushort durationTicks, ushort radius)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(species);
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.Run(13);
        Assert.All(world.Tremors, slot => Assert.Equal(0, slot.Radius));
        simulation.Tick();
        TremorState tremor = Assert.Single(world.Tremors, slot => slot.Radius != 0);
        Assert.Equal(durationTicks, tremor.DurationTicks);
        Assert.Equal(radius, tremor.Radius);
        Assert.Equal(CreatureState.CentreOf(2), tremor.WorldX);
        Assert.Equal(CreatureState.CentreOf(3), tremor.WorldY);
    }

    [InstallTheory]
    [InlineData(18, 0)]
    [InlineData(24, 0)]
    [InlineData(40, 10)]
    public void GoldDrawsOnceThenStoresAtFallbackHeartAndShowsDigitsAtTheWestCentre(byte species, int bonus)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(species);
        var sink = new ListEventSink();
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.ObserveWith(sink);
        simulation.Run(9);
        var expected = SimRandom.Restore(simulation.Rng.SaveState());
        int amount = expected.NextInt(10) + bonus;
        simulation.Tick();
        Assert.Equal(expected.SaveState(), simulation.Rng.SaveState());
        Assert.Equal(amount, world.Objects.Sum(o => o.GoldHeld));
        if (amount > 0) { Assert.Equal(world.Width + 1, Assert.Single(world.Objects).TileIndex); }
        ViewEffectRequest digits = Assert.Single(sink.Events.Where(e => e.EffectRequest?.Amount.HasValue == true)
            .Select(e => e.EffectRequest!.Value));
        Assert.Equal(amount, digits.Amount);
        Assert.Equal(CostNumberRules.TileCentre(new TilePos(2, 3), 0), digits.Position);
    }

    [InstallFact]
    public void ExplicitBeginRunsInTheDefaultPipelineAndProjectsRawArtWithoutActivatingTheRoomCaller()
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(7);
        var simulation = new GameSimulation(database, world, 42,
            new ISimulationSystem[] { new BeginOnce(actor) }.Concat(SimulationSystems.Default()));
        var view = new WorldView(database);
        simulation.Run(8);
        Assert.Equal(IdleActionId.CryptRest, actor.IdleAction);
        Assert.NotInRange(actor.Dk2StateId, 274, 277);
        CreatureDef definition = database.CreatureById(actor.CreatureTypeId);
        Assert.True(actor.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Alternate));
        var expected = AssetRef.ForCreature(definition.Name, AssetKind.Animation, "preview_alternate");
        CreatureView projected = Assert.Single(view.Creatures(world));
        Assert.Equal(expected, projected.Animation);
        Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
        simulation.Tick(InputFrame.Of(new PickUpCreatureCommand(PlayerIds.FirstKeeper, actor.Id)));
        Assert.NotEqual(IdleActionId.CryptRest, actor.IdleAction);
        Assert.Equal(GameTick.Zero, actor.CryptRestActionTick);
    }

    [InstallFact]
    public void ActiveWarlockSnapshotContinuesTheFirstPeriodInTheDefaultPipeline()
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(5);
        int initialHealth = CreatureHealthRules.MaxHealth(database, database.CreatureById(actor.CreatureTypeId), actor) - 100;
        actor.Health = initialHealth;
        var warmup = new GameSimulation(database, world, 42, SimulationSystems.Default());
        warmup.Tick();
        var simulation = GameSimulation.Resume(database, world, warmup.Rng,
            new ISimulationSystem[] { new BeginOnce(actor) }.Concat(SimulationSystems.Default()));
        simulation.Run(4);
        GameTick began = actor.CryptRestActionTick;
        Assert.Equal(new GameTick(1), began);
        Assert.Equal(IdleActionId.CryptRest, actor.IdleAction);
        Assert.Equal(initialHealth, actor.Health);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, SimulationSystems.Default());
        CreatureState resumedActor = Assert.Single(restored.World.Creatures);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
        Assert.Equal(simulation.Rng.SaveState(), restored.Rng.SaveState());
        for (int continuation = 0; continuation < 2; continuation++)
        {
            simulation.Tick();
            restored.Tick();
            GameTick expectedStamp = continuation == 0 ? began : new GameTick(began.Value + 5);
            int expectedHealth = initialHealth + (continuation == 0 ? 0 : 5);
            Assert.Equal(IdleActionId.CryptRest, actor.IdleAction);
            Assert.Equal(IdleActionId.CryptRest, resumedActor.IdleAction);
            Assert.Equal(expectedStamp, actor.CryptRestActionTick);
            Assert.Equal(expectedStamp, resumedActor.CryptRestActionTick);
            Assert.Equal(expectedHealth, actor.Health);
            Assert.Equal(expectedHealth, resumedActor.Health);
            Assert.Equal(simulation.CurrentTick, restored.CurrentTick);
            Assert.Equal(simulation.Rng.SaveState(), restored.Rng.SaveState());
            Assert.Equal(simulation.StateHash(), restored.StateHash());
        }
    }

    private static (GameDatabase Database, WorldState World, CreatureState Actor) Setup(byte species)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        const int size = 8;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState actor = world.SpawnCreature(database, species, PlayerIds.FirstKeeper, new TilePos(3, 3));
        return (database, world, actor);
    }

    private sealed class BeginOnce : ISimulationSystem
    {
        private readonly CreatureState _actor;
        private bool _began;

        public BeginOnce(CreatureState actor)
        {
            _actor = actor;
        }

        public string Name
        {
            get { return nameof(BeginOnce); }
        }

        public void Execute(SimulationContext context)
        {
            if (!_began)
            {
                CryptRestActionRules.Begin(context, _actor);
                _began = true;
            }
        }
    }
}
