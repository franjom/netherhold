// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class ReaperIdleTests
{
    [Fact]
    public void GreetingCompletionWaitsUntilNextTurnBeforeTheFirstIdleChoice()
    {
        (GameSimulation sim, CreatureState reaper, Dk2Lcg _) = Start();
        StatePlacement.Place(reaper, 237);
        reaper.ReaperStateAgeTicks = 1;
        GameSimulation lifecycle = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database,
            [new CreatureUpdateSystem(new ReaperSystem(), new CreatureJobSystem())]);
        var random = (Dk2Lcg)lifecycle.Rng.Algorithm;
        uint seed = random.Seed;
        lifecycle.Tick();
        CreatureState arrived = lifecycle.World.Creatures[0];
        Assert.Equal(238, arrived.Dk2StateId);
        Assert.Equal(0u, arrived.ReaperStateAgeTicks);
        Assert.Equal(seed, random.Seed);
    }
    private static (GameSimulation Sim, CreatureState Reaper, Dk2Lcg Random) Start(uint seed = 1, bool longArt = false, ushort effect = 0)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (longArt)
        {
            slots[25] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 100, FramesPerSecond = 20 };
        }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = 54, Flags = CreatureFlags.IsHorny, ArtSlots = slots, SoundCategory = "REAPER" };
        GameDatabase basis = Dk2TerrainFixture.Database(definition);
        var database = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, basis.Variables,
            objects: basis.Objects.Values.Select(o => o.ObjectId == HatcheryRules.ChickenObjectId
                ? o with { ReaperEncounterEffectId = effect, SoundCategory = "CHICKEN" } : o));
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState reaper = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(2, 2));
        StatePlacement.Place(reaper, 238);
        var random = new Dk2Lcg(seed);
        var sim = new GameSimulation(database, world, new SimRandom(random), [new CreatureJobSystem()]);
        random.Reseed(seed);
        return (sim, reaper, random);
    }

    [Fact]
    public void BusyIdleEnablesCombatWithoutDrawingRandomOrTakingOrdinaryJobs()
    {
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start();
        reaper.ActionUntilTick = 20;
        sim.Tick();
        Assert.Equal(238, reaper.Dk2StateId);
        Assert.True(reaper.ReaperCanAcquireFight);
        Assert.True(reaper.ReaperIsAttackable);
        Assert.Equal(1u, random.Seed);
    }

    [Fact]
    public void IdleZeroRollEntersChickenChooserWithOneDraw()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(3) != 0) { seed++; }
        var expected = new Dk2Lcg(seed);
        expected.NextInt(3);
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed);
        sim.Tick();
        Assert.Equal(239, reaper.Dk2StateId);
        Assert.Equal(expected.Seed, random.Seed);
    }

    [Fact]
    public void IdleWithoutVictimsDepartsAfterNonzeroRoll()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(3) == 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed);
        sim.Tick();
        Assert.Equal(242, reaper.Dk2StateId);
    }

    [Fact]
    public void ChickenWorkWaitsUntilNinthTurnAndDoesNotFeedOrDelete()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(3) != 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed);
        ObjectState chicken = sim.World.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId,
            PlayerIds.Neutral, 2 * sim.World.Width + 2);
        chicken.Health = 100;
        chicken.PosX = chicken.PosY = CreatureState.CentreOf(2);
        StatePlacement.Place(reaper, 240);
        random.Reseed(seed);
        sim.Tick();
        sim.Tick();
        Assert.Equal(45, CreatureCurrentAction.IndexOf(reaper, sim.Database.CreatureById(reaper.CreatureTypeId), sim.CurrentTick));
        int health = reaper.Health;
        sim.Run(8);
        Assert.Equal(100, chicken.Health);
        sim.Tick();
        Assert.Equal(0, chicken.Health);
        Assert.Contains(chicken, sim.World.Objects);
        Assert.Equal(health, reaper.Health);
        Assert.False(chicken.DeathEffectCleared);
    }

    [Fact]
    public void LongChickenActionRetainsItsTargetAcrossStateChangeAndSave()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(3) != 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed, longArt: true);
        ObjectState chicken = sim.World.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId,
            PlayerIds.Neutral, 2 * sim.World.Width + 2);
        chicken.Health = 100;
        StatePlacement.Place(reaper, 240);
        random.Reseed(seed);
        sim.Run(2);
        Assert.Equal(25, reaper.ActionArtSlot);
        Assert.Equal(2, reaper.ActionCount);
        ObjectState replacement = Bird(sim, new TilePos(2, 2));
        chicken.TileIndex = 3 * sim.World.Width + 3;
        chicken.PosX = chicken.PosY = CreatureState.CentreOf(3);
        StatePlacement.Place(reaper, 238);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new CreatureJobSystem()]);
        restored.Run(9);
        CreatureState copy = restored.World.Creatures[0];
        Assert.Equal(0, restored.World.Objects[0].Health);
        Assert.Equal(100, restored.World.ObjectById(replacement.Id)!.Health);
        Assert.Equal(45, CreatureCurrentAction.IndexOf(copy, sim.Database.CreatureById(copy.CreatureTypeId), restored.CurrentTick));
        Assert.Equal(238, copy.Dk2StateId);
    }

    [Fact]
    public void StartingTravelCancelsChickenWorkBeforeItCanKillItsSavedTarget()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(3) != 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed, longArt: true);
        ObjectState chicken = Bird(sim, new TilePos(2, 2));
        StatePlacement.Place(reaper, 240);
        random.Reseed(seed);
        sim.Run(2);
        Assert.Equal(45, CreatureCurrentAction.IndexOf(reaper, sim.Database.CreatureById(reaper.CreatureTypeId), sim.CurrentTick));
        CreatureStateMachine.BeginTravel(new StateHookContext(sim.World, sim.Database), reaper, 6, 238);
        Assert.Equal(IdleActionId.None, reaper.IdleAction);
        reaper.ActionUntilTick = 100;
        sim.Run(9);
        Assert.Equal(100, chicken.Health);
    }

    [Fact]
    public void EncounterEntryWithNoChickenReturnsToIdleWithoutRandom()
    {
        const uint seed = 1;
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start();
        StatePlacement.Place(reaper, 240);
        random.Reseed(seed);
        sim.Tick();
        Assert.Equal(238, reaper.Dk2StateId);
        Assert.Equal(1u, random.Seed);
    }

    /// <summary>State 6's arrival (0x00470C80) at path progress 1.0 stops the body before the resume state, so a
    /// finished route left loaded with speed on it does not carry the Reaper on.</summary>
    [Fact]
    public void IdleArrivalStopsTheBodyBeforeTheResumeState()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(2) == 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed);
        ObjectState chicken = sim.World.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId,
            PlayerIds.Neutral, 2 * sim.World.Width + 3);
        chicken.PosX = CreatureState.CentreOf(3);
        chicken.PosY = CreatureState.CentreOf(2);
        StatePlacement.Place(reaper, 239);
        random.Reseed(seed);
        sim.Tick();
        Assert.Equal(6, reaper.Dk2StateId);
        GameSimulation arriving = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new CreatureJobSystem()]);
        CreatureState walker = arriving.World.Creatures[0];
        walker.Body.PathFinished = true;
        walker.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(0x100, 0x100);
        arriving.Tick();
        Assert.Equal(240, walker.Dk2StateId);
        Assert.Equal(DK2.Simulation.Steering.Fixed16Vector.Zero, walker.Body.Vel);
    }

    [Fact]
    public void ChooserScaresNearbyChickenAndRoutesWithPlainOptions()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(2) == 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed);
        ObjectState chicken = sim.World.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId,
            PlayerIds.Neutral, 2 * sim.World.Width + 3);
        chicken.PosX = CreatureState.CentreOf(3);
        chicken.PosY = CreatureState.CentreOf(2);
        StatePlacement.Place(reaper, 239);
        random.Reseed(seed);
        sim.Tick();
        Assert.Equal(6, reaper.Dk2StateId);
        Assert.Equal(240, reaper.UtilityNewState);
        Assert.True(chicken.ChickenScared);
        Assert.Equal((byte)ChickenProcess.Reaction, chicken.ProcessState);
        Assert.Equal(Navigation.MoveOptions.Plain, reaper.RouteOptions);
        GameSimulation moving = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database,
            [new CreatureUpdateSystem(new TravelArrivalSystem(), new CreatureJobSystem(), new CreatureMovementSystem())]);
        CreatureState arriving = moving.World.Creatures[0];
        arriving.PosX = chicken.PosX;
        arriving.PosY = chicken.PosY;
        arriving.StopMoving();
        var sounds = new ListEventSink();
        moving.ObserveWith(sounds);
        moving.Tick();
        Assert.Equal(240, arriving.Dk2StateId);
        Assert.Equal(0u, arriving.ReaperStateAgeTicks);
        Assert.DoesNotContain(sounds.Events, e => e.ThingSound?.Event == ThingSoundEvent.ReaperChickenEncounter);
        moving.Tick();
        Assert.Equal(1u, arriving.ReaperStateAgeTicks);
        Assert.Contains(sounds.Events, e => e.ThingSound?.Event == ThingSoundEvent.ReaperChickenEncounter);
    }

    [Fact]
    public void NearbySearchSkipsOriginAndAnAirborneFirstChickenInsteadOfReadingTheNextChicken()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(2) == 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed);
        ObjectState origin = Bird(sim, new TilePos(2, 2));
        ObjectState older = Bird(sim, new TilePos(3, 2));
        ObjectState airborne = Bird(sim, new TilePos(3, 2));
        airborne.PosZ = 2 * Fp32.One;   // an object's height is the absolute one; its floor is at one tile
        ObjectState next = Bird(sim, new TilePos(3, 3));
        next.PosZ = Fp32.One;
        StatePlacement.Place(reaper, 239);
        random.Reseed(seed);
        sim.Tick();
        Assert.True(next.ChickenScared);
        Assert.False(origin.ChickenScared);
        Assert.False(older.ChickenScared);
        Assert.False(airborne.ChickenScared);
    }

    private static ObjectState Bird(GameSimulation sim, TilePos at)
    {
        ObjectState chicken = sim.World.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId,
            PlayerIds.Neutral, at.Y * sim.World.Width + at.X);
        chicken.PosX = CreatureState.CentreOf(at.X);
        chicken.PosY = CreatureState.CentreOf(at.Y);
        chicken.Health = 100;
        return chicken;
    }

    [Fact]
    public void NearbySearchSkipsSolidCellsBeforeChoosingABird()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(2) == 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed);
        ObjectState blocked = Bird(sim, new TilePos(3, 2));
        ObjectState reachable = Bird(sim, new TilePos(3, 3));
        sim.World.Tile(3, 2).TerrainId = Dk2TerrainFixture.Rock;
        StatePlacement.Place(reaper, 239);
        random.Reseed(seed);
        sim.Tick();
        Assert.True(reachable.ChickenScared);
        Assert.False(blocked.ChickenScared);
    }

    [Fact]
    public void EntrySoundsUseTheNewestChickenPoseAndDoNotDrawRandom()
    {
        const uint seed = 1;
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start();
        Bird(sim, new TilePos(2, 2));
        ObjectState newest = Bird(sim, new TilePos(2, 2));
        newest.PosX += 100;
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        StatePlacement.Place(reaper, 240);
        random.Reseed(seed);
        sim.Tick();
        ThingSoundRequest[] sounds = [.. sink.Events.Where(e => e.ThingSound.HasValue).Select(e => e.ThingSound!.Value)];
        Assert.Equal(new ushort[] { 0x323, 0x111 }, sounds.Select(s => (ushort)s.Event));
        Assert.All(sounds, sound => Assert.Equal(new Fp32(newest.PosX), sound.Position.X));
        Assert.Equal(1u, random.Seed);
    }

    [Fact]
    public void EncounterEffectPrecedesTheChoiceAndBusyTurnsEmitNothing()
    {
        uint seed = 1;
        while (new Dk2Lcg(seed).NextInt(3) == 0) { seed++; }
        (GameSimulation sim, CreatureState reaper, Dk2Lcg random) = Start(seed, effect: 73);
        Bird(sim, new TilePos(2, 2));
        var sink = new EffectProbe(random);
        sim.ObserveWith(sink);
        StatePlacement.Place(reaper, 240);
        random.Reseed(seed);
        sim.Run(2);
        Assert.Equal(seed, Assert.Single(sink.Seeds));
        reaper.ActionUntilTick = 100;
        sim.Tick();
        Assert.Single(sink.Seeds);
    }

    private sealed class EffectProbe : ISimulationEventSink
    {
        private readonly Dk2Lcg _random;
        public List<uint> Seeds { get; } = [];
        public EffectProbe(Dk2Lcg random)
        {
            _random = random;
        }
        public void Emit(in SimEvent entry)
        {
            if (entry.EffectRequest.HasValue)
            {
                Seeds.Add(_random.Seed);
            }
        }
    }
}





