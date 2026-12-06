// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class EggCollisionTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;

    private sealed class CollisionRandom : IRandomAlgorithm
    {
        private readonly int _result;

        public CollisionRandom(int result)
        {
            _result = result;
        }

        public List<int> Bounds { get; } = [];
        public int NextInt(int exclusiveMax)
        {
            Bounds.Add(exclusiveMax);
            return exclusiveMax == 2 ? _result : 0;
        }
        public void HashInto(ref Hash64 hash)
        {
            hash.Add(Bounds.Count);
        }
    }

    private static (GameSimulation Sim, ObjectState Egg, ListEventSink Events, CollisionRandom Rng) Start(
        int collisionResult, bool defaultSystems = false)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, Keeper]);
        var rng = new CollisionRandom(collisionResult);
        var sim = new GameSimulation(db, world, new SimRandom(rng),
            defaultSystems ? SimulationSystems.Default() : [new HatcherySystem(lays: false)]);
        ObjectState egg = AddEgg(sim);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        rng.Bounds.Clear();
        return (sim, egg, events, rng);
    }

    private static ObjectState AddEgg(GameSimulation sim)
    {
        ObjectState egg = sim.World.SpawnObject(sim.Database, HatcheryRules.EggObjectId, Keeper,
            sim.World.TileIndex(new TilePos(3, 2)));
        egg.ProcessState = EggLaunchRules.LaunchProcess;
        egg.ProcessAgeTicks = 37;
        egg.PosX = (4 << 12) - 32;
        egg.PosY = (2 << 12) + 2048;
        egg.PosZ = 4096;
        egg.PhysicalVelocityX = 8000;
        egg.Heading = 731;
        return egg;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AZeroCollisionRollBreaksBeforeReflectionAndRequestsTheEffectAtTheOldPosition(bool defaultSystems)
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink? events, CollisionRandom? rng) = Start(0, defaultSystems);
        var position = new FpPosition3(new Fp32(egg.PosX), new Fp32(egg.PosY), new Fp32(egg.PosZ));
        sim.Tick();
        Assert.DoesNotContain(egg, sim.World.Objects);
        Assert.Equal(0, egg.Health);
        Assert.Equal((0, 0, 0), (egg.PhysicalVelocityX, egg.PhysicalVelocityY, egg.PhysicalVelocityZ));
        Assert.Equal(position, new FpPosition3(new Fp32(egg.PosX), new Fp32(egg.PosY), new Fp32(egg.PosZ)));
        ViewEffectRequest effect = Assert.Single(events.Events, e => e.EffectRequest?.EffectId == new EffectId(301)).EffectRequest!.Value;
        Assert.Equal(position, effect.Position);
        Assert.Equal(Keeper, effect.Owner.Value);
        Assert.Equal(new Dk2Angle(731), effect.Heading);
        Assert.Equal(2, rng.Bounds[0]);
    }

    [Fact]
    public void ANonzeroCollisionRollKeepsTheEggAndReflectsWithoutAnEffect()
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink? events, CollisionRandom? rng) = Start(1);
        sim.Tick();
        Assert.Contains(egg, sim.World.Objects);
        Assert.Equal(-4000, egg.PhysicalVelocityX);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest?.EffectId == new EffectId(301));
        Assert.Equal([2], rng.Bounds);
    }

    /// <summary>Not DK2's (ADR-0830): a live Heart's keep-out disk is a wall to a flying egg, a
    /// ruined Heart's is not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALiveHeartsKeepOutDiskReflectsAnEgg(bool ruined)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, Keeper]);
        for (int y = 1; y <= 9; y++)
        {
            for (int x = 1; x <= 13; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper;
            }
        }

        for (int y = 2; y <= 6; y++)
        {
            for (int x = 6; x <= 10; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.DungeonHeart), Keeper);
            }
        }

        HeartRuin.Set(world, Keeper, ruined);
        var rng = new CollisionRandom(1);
        var sim = new GameSimulation(db, world, new SimRandom(rng), [new HatcherySystem(lays: false)]);
        ObjectState egg = AddEgg(sim);
        // The disk's west edge is x = 8.5 - 1.5 = 7 tiles; this step crosses it.
        egg.PosX = (7 << 12) - 100;
        egg.PosY = (4 << 12) + 2048;
        egg.TileIndex = world.TileIndex(new TilePos(6, 4));

        sim.Tick();

        Assert.Equal(ruined ? 8000 : -4000, egg.PhysicalVelocityX);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeldOrCarriedEggsDoNotMoveAgeOrDraw(bool carried)
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink? events, CollisionRandom? rng) = Start(0, defaultSystems: true);
        if (carried)
        {
            egg.CarriedByCreatureId = 123;
        }
        else
        {
            egg.InHand = true;
        }

        sim.Tick();
        Assert.Contains(egg, sim.World.Objects);
        Assert.Equal(37, egg.ProcessAgeTicks);
        Assert.Equal(8000, egg.PhysicalVelocityX);
        Assert.DoesNotContain(2, rng.Bounds);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest?.EffectId == new EffectId(301));
    }

    [Fact]
    public void ClearMovementDoesNotDrawAndAgesTheEggOnceInTheDefaultPipeline()
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink? events, CollisionRandom? rng) = Start(0, defaultSystems: true);
        egg.PosX = (2 << 12) + 2048;
        egg.TileIndex = sim.World.TileIndex(new TilePos(2, 2));
        sim.Tick();
        Assert.Contains(egg, sim.World.Objects);
        Assert.Equal(38, egg.ProcessAgeTicks);
        Assert.Equal((2 << 12) + 2548, egg.PosX);
        Assert.DoesNotContain(2, rng.Bounds);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest?.EffectId == new EffectId(301));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheDefaultPipelineInterleavesEggAndChickenDrawsInObjectOrder(bool eggNewer)
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink _, CollisionRandom? rng) = Start(0, defaultSystems: true);
        sim.World.RemoveObject(egg.Id);
        if (!eggNewer)
        {
            egg = AddEgg(sim);
        }

        ObjectState chicken = sim.World.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId, Keeper,
            sim.World.TileIndex(new TilePos(1, 1)));
        chicken.ProcessState = (byte)ChickenProcess.Loose;
        sim.World.Tile(2, 1).TerrainId = Dk2TerrainFixture.Rock;
        sim.World.Tile(1, 2).TerrainId = Dk2TerrainFixture.Rock;
        if (eggNewer)
        {
            egg = AddEgg(sim);
        }

        rng.Bounds.Clear();
        sim.Tick();
        Assert.Equal(eggNewer ? new[] { 2, 4 } : [4, 2], rng.Bounds.Take(2));
        Assert.DoesNotContain(egg, sim.World.Objects);
    }

    [Fact]
    public void AClearDiagonalStepDoesNotCollideWithAnUnusedAxisPoint()
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink? events, CollisionRandom? rng) = Start(0);
        egg.PosY = (3 << 12) - 32;
        egg.PhysicalVelocityY = 8000;
        sim.World.Tile(4, 3).TerrainId = Dk2TerrainFixture.ClaimedPath;
        sim.Tick();
        Assert.Contains(egg, sim.World.Objects);
        Assert.Equal(((4 << 12) + 468, (3 << 12) + 468), (egg.PosX, egg.PosY));
        Assert.Empty(rng.Bounds);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest?.EffectId == new EffectId(301));
    }

    [Fact]
    public void ANewlyHatchedChickenWaitsUntilTheNextObjectWalk()
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink _, CollisionRandom _) = Start(0, defaultSystems: true);
        egg.ProcessState = 32;
        egg.ProcessCount = 1;
        egg.PhysicalVelocityX = 0;
        var art = new CreatureAnimationTiming[9];
        art[0] = new CreatureAnimationTiming() { ResourceType = 6, FrameCount = 45, FramesPerSecond = 30 };
        GameDatabase db = sim.Database;
        db = new GameDatabase(db.Terrain.Values, db.Rooms.Values, db.Creatures.Values, db.Variables,
            objects: db.Objects.Values.Select(o => o.ObjectId == HatcheryRules.EggObjectId ? o with { ArtSlots = art } : o),
            keeperSpells: db.KeeperSpells.Values);
        sim = new GameSimulation(db, sim.World, 7, SimulationSystems.Default());
        sim.Tick();
        ObjectState chicken = Assert.Single(sim.World.Objects, o => o.ObjectTypeId == HatcheryRules.ChickenObjectId);
        Assert.Equal(0, chicken.ProcessAgeTicks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachCoopOrTransitionedEggIsSteppedOnlyOnceInTheDefaultPipeline(bool coop)
    {
        (GameSimulation? sim, ObjectState? egg, ListEventSink _, CollisionRandom? rng) = Start(1, defaultSystems: true);
        ObjectState thing = egg;
        if (coop)
        {
            sim.World.RemoveObject(egg.Id);
            thing = sim.World.SpawnObject(sim.Database, HatcheryRules.CoopObjectId, Keeper,
                sim.World.TileIndex(new TilePos(2, 2)));
            thing.ProcessState = 29;
        }
        else
        {
            egg.PhysicalVelocityX = 2000;
        }

        var art = new CreatureAnimationTiming[9];
        art[0] = art[5] = new CreatureAnimationTiming() { ResourceType = 6, FrameCount = 45, FramesPerSecond = 30 };
        GameDatabase db = sim.Database;
        db = new GameDatabase(db.Terrain.Values, db.Rooms.Values, db.Creatures.Values, db.Variables,
            objects: db.Objects.Values.Select(o => o.ObjectId == thing.ObjectTypeId ? o with { ArtSlots = art } : o),
            keeperSpells: db.KeeperSpells.Values);
        sim = new GameSimulation(db, sim.World, new SimRandom(rng), SimulationSystems.Default());
        sim.Tick();
        Assert.Contains(thing, sim.World.Objects);
        Assert.Equal(coop ? (byte)29 : (byte)32, thing.ProcessState);
        Assert.Equal(coop ? 1 : 0, thing.ProcessAgeTicks);
    }
}
