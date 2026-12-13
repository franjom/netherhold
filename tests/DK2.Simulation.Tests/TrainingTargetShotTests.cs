// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class TrainingTargetShotTests
{
    [Fact]
    public void PossessedCastMarkerAffectsTheHashAndSurvivesCopiesAndSnapshots()
    {
        (GameSimulation sim, ShotState shot, _) = Setup();
        ulong before = sim.StateHash();
        shot.CastByPossessed = true;

        Assert.NotEqual(before, sim.StateHash());
        var copied = WorldState.CopyOf(sim.World);
        Assert.True(Assert.Single(copied.Shots).CastByPossessed);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database);
        Assert.True(Assert.Single(restored.World.Shots).CastByPossessed);
        Assert.Equal(sim.StateHash(), restored.StateHash());
    }

    [Fact]
    public void TargetVirtualRadiusIsZeroAndTheOverlapBoundaryIsStrict()
    {
        (GameSimulation sim, ShotState shot, _) = Setup();
        ObjectState target = Target(sim, 4, 4);
        target.PosX += sim.Database.Shots[shot.ShotTypeId].Radius;
        Assert.Null(Find(sim, shot));
        target.PosX--;
        Assert.Same(target, Find(sim, shot));
    }

    [Fact]
    public void ObjectAndCreatureCountersDoNotAliasNativeThingTags()
    {
        (GameSimulation sim, ShotState shot, _) = Setup();
        CreatureState caster = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, 3, new TilePos(3, 4));
        ObjectState target = Target(sim, 4, 4);
        Assert.Equal(caster.Id, target.Id);
        shot.CasterId = caster.Id;
        shot.TargetKind = FightTargetKind.None;
        shot.TargetId = target.Id;
        Assert.Same(target, Find(sim, shot));
        shot.TargetKind = FightTargetKind.Creature;
        Assert.Null(Find(sim, shot));
    }

    [Fact]
    public void FilterUsesOnlyLiveOnMapTrainingTargetsInTileChainOrder()
    {
        (GameSimulation sim, ShotState shot, _) = Setup();
        WorldState world = sim.World;
        ObjectState target = Target(sim, 4, 4);
        ObjectState newer = Target(sim, 4, 4);
        world.SpawnObject(sim.Database, 14, 3, world.TileIndex(new TilePos(4, 4)));
        Assert.Same(newer, Find(sim, shot));
        newer.InHand = true;
        target.Health = 0;
        Assert.Same(target, Find(sim, shot));
        world.RemoveObject(target.Id);
        Assert.Null(Find(sim, shot));
    }

    [Theory]
    [InlineData(true, false, 2, true)]
    [InlineData(false, false, 2, false)]
    [InlineData(true, true, 2, false)]
    [InlineData(true, false, 0, false)]
    public void OnlyThePossessedNonforcedSearchRequestsTheEffect(bool possessed, bool forced, byte collide, bool expected)
    {
        (GameSimulation sim, ShotState shot, ListEventSink events) = Setup(collide);
        ObjectState target = Target(sim, 4, 4);
        int health = target.Health;
        shot.CastByPossessed = possessed;
        shot.ForcedCollision = forced;
        sim.Tick();
        Assert.Equal(expected, events.Events.Any(e => e.EffectRequest?.EffectId == new EffectId(1)));
        Assert.Equal(health, target.Health);
        Assert.Equal(0, target.ProcessState);
        Assert.Single(sim.World.Shots);
        Assert.Equal(FightTargetKind.None, shot.TargetKind);
    }

    [Fact]
    public void ProbeTargetSearchDoesNotStopDamageOrRequestAnEffect()
    {
        (GameSimulation sim, ShotState shot, ListEventSink events) = Setup();
        ObjectState target = Target(sim, 5, 4);
        target.PosX -= 7 * Fp32.One / 16;
        shot.CastByPossessed = true;
        shot.VelX = Fp32.One;
        int health = target.Health;
        int start = shot.PosX;
        sim.Tick();
        Assert.Equal(start + Fp32.One, shot.PosX);
        Assert.Equal(Fp32.One, shot.VelX);
        Assert.Equal(health, target.Health);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest?.EffectId == new EffectId(1));
        Assert.Single(sim.World.Shots);
    }

    private static ObjectState? Find(GameSimulation sim, ShotState shot)
    {
        return ShotRules.FindTrainingTarget(sim.World, shot, sim.Database.Shots[shot.ShotTypeId]);
    }

    private static ObjectState Target(GameSimulation sim, int x, int y)
    {
        ObjectState target = sim.World.SpawnObject(sim.Database, 29, 4, sim.World.TileIndex(new TilePos(x, y)));
        target.PosX = CreatureState.CentreOf(x);
        target.PosY = CreatureState.CentreOf(y);
        return target;
    }

    private sealed class PrepareNavigation : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "test_navigation";
            }
        }

        public void Execute(SimulationContext context)
        {
            context.Navigation.Refresh();
        }
    }

    private static (GameSimulation Simulation, ShotState Shot, ListEventSink Events) Setup(byte collide = 2)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        ShotDef definition = basis.Shots[Dk2TerrainFixture.FireballShotId] with
        {
            Flags = ShotRules.CountsDown | ShotRules.DiesOnThing,
            Health = 10,
            CollideType = collide,
            DamageType = ShotRules.ContactDamageType,
            ProcessType = 0,
            ShotProcessFlags = 0,
            Radius = Fp32.One / 8,
            GeneralEffectId = 0,
            CreationEffectId = 0,
            TimedEffectId = 0,
        };
        var database = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values,
            basis.Variables, objects: basis.Objects.Values, shots: [definition]);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(12, 12), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, (byte)3, (byte)4]);
        for (int y = 1; y < 11; y++)
        {
            for (int x = 1; x < 11; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
            }
        }
        ShotState shot = ShotRules.Spawn(world, definition, 3, CreatureState.CentreOf(4), CreatureState.CentreOf(4),
            100, 0, 0, FightTargetKind.None, -1, 0, -1, CreatureState.CentreOf(10), CreatureState.CentreOf(4));
        var simulation = new GameSimulation(database, world, 1, [new PrepareNavigation(), new ShotSystem()]);
        var events = new ListEventSink();
        simulation.ObserveWith(events);
        return (simulation, shot, events);
    }
}
