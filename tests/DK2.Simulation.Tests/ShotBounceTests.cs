// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The stepper's reflect arm for a shot with the bounce flag, the Grenade (<c>0x004B2030</c>).</summary>
public sealed class ShotBounceTests
{
    private const byte ShotType = 200, Keeper = PlayerIds.FirstKeeper;
    private const ushort HitSolidEffect = 77;

    /// <summary>Open ground from (1, 1) to (8, 8), rock round it and on the tiles in <paramref name="walls"/>.</summary>
    private static (GameSimulation Simulation, ShotState Shot, ListEventSink Events) Throw(
        int x, int y, int velX, int velY, uint flags = ShotRules.Bounces, params TilePos[] walls)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var definition = new ShotDef(new byte[239])
        {
            Name = "Bouncer", ShotId = ShotType, MeshResource = basis.Shots[4].MeshResource, Light = basis.Shots[4].Light,
            SoundCategory = "", Speed = 1228, Radius = 100, Health = 16, Flags = flags, HitSolidEffectId = HitSolidEffect,
        };
        var database = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, basis.Variables,
            objects: basis.Objects.Values, shots: basis.Shots.Values.Append(definition));
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(10, 10), [PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int ty = 0; ty < world.Height; ty++)
        {
            for (int tx = 0; tx < world.Width; tx++)
            {
                var at = new TilePos(tx, ty);
                bool open = tx is >= 1 and <= 8 && ty is >= 1 and <= 8 && !walls.Contains(at);
                world.Tile(at).TerrainId = open ? Dk2TerrainFixture.DirtPath : Dk2TerrainFixture.Rock;
            }
        }

        ShotState shot = ShotRules.Spawn(world, definition, Keeper, x, y, 0, 0, 0, FightTargetKind.None, 0, Keeper, -1, x, y);
        (shot.VelX, shot.VelY) = (velX, velY);
        var simulation = new GameSimulation(database, world, 1, [new NavigationRefresh(), new ShotSystem()]);
        var events = new ListEventSink();
        simulation.ObserveWith(events);
        return (simulation, shot, events);
    }

    private static int HitSolidEffects(ListEventSink events)
    {
        return events.Events.Count(e => e.EffectRequest?.EffectId == new EffectId(HitSolidEffect));
    }

    /// <summary>1228 a tick is two sub-steps. The second is refused and turns x round at half; the tick has nothing
    /// left, so the shot stands at the first. Nothing is asked for a bounce.</summary>
    [Fact]
    public void ABounceGoesOnFromTheLastFreeSubStepAndRaisesNothing()
    {
        (GameSimulation simulation, ShotState shot, ListEventSink events) = Throw(0x1400, 0x2800, -1228, 0);

        simulation.Tick();

        Assert.Equal((0x1400 - 614, 0x2800, 614, 0), (shot.PosX, shot.PosY, shot.VelX, shot.VelY));
        Assert.Equal(0, HitSolidEffects(events));

        simulation.Tick();
        Assert.Equal((0x1400, 614), (shot.PosX, shot.VelX));
    }

    /// <summary>Refused on the first of its two sub-steps, it flies the one left with the whole new velocity.</summary>
    [Fact]
    public void ABounceSpendsTheRestOfTheTickOnTheNewVelocity()
    {
        (GameSimulation simulation, ShotState shot, _) = Throw(0x1100, 0x2800, -1228, 0);

        simulation.Tick();

        Assert.Equal((0x1100 + 614, 614), (shot.PosX, shot.VelX));
    }

    /// <summary>One part of the velocity turns, never both: x when the way along y alone is free, a lone corner
    /// tile included, and y when it is not, though x is blocked as well.</summary>
    [Theory]
    [InlineData(0x4100, 0x4100, false, 450, -900)]
    [InlineData(0x1100, 0x1100, true, -900, 450)]
    public void OneAxisTurns(int x, int y, bool roomCorner, int velX, int velY)
    {
        (GameSimulation simulation, ShotState shot, _) = roomCorner
            ? Throw(x, y, -900, -900)
            : Throw(x, y, -900, -900, ShotRules.Bounces, new TilePos(3, 3));
        var first = new List<(int, int)>();
        simulation.ObserveWith(new BounceSink(() => first.Add((shot.VelX, shot.VelY))));

        simulation.Tick();

        Assert.Equal((velX, velY), first[0]);
    }

    /// <summary>A bounce that leaves less than 0x80 of DK2's velocity, 8 a tick, stops the shot as a wall does
    /// (<c>0x004B2617</c>).</summary>
    [Theory]
    [InlineData(-16, 8, 0)]
    [InlineData(-15, 0, 1)]
    public void ATooSlowBounceStopsTheShot(int velX, int left, int effects)
    {
        (GameSimulation simulation, ShotState shot, ListEventSink events) = Throw(0x1004, 0x2800, velX, 0);

        simulation.Tick();

        Assert.Equal((left, effects), (shot.VelX, HitSolidEffects(events)));
        Assert.Equal(0x1004, shot.PosX);
    }

    /// <summary>The sub-steps follow DK2's own length (<c>0x00555990</c>), short of the true one: 11600 each way is 16405 long,
    /// yet below 0x4000 by that routine, so the tick is one sub-step and the shot stays where it was.</summary>
    [Fact]
    public void TheSubStepsFollowTheOriginalLength()
    {
        (GameSimulation simulation, ShotState shot, _) = Throw(0x1200, 0x2800, -725, 725);

        simulation.Tick();

        Assert.Equal((0x1200, 0x2800, 362, 725), (shot.PosX, shot.PosY, shot.VelX, shot.VelY));
    }

    [Fact]
    public void AShotWithoutTheFlagStopsAtTheWall()
    {
        (GameSimulation simulation, ShotState shot, ListEventSink events) = Throw(0x1100, 0x2800, -1228, 0, flags: 0);

        simulation.Tick();

        Assert.Equal((0x1100, 0, 1), (shot.PosX, shot.VelX, HitSolidEffects(events)));
    }

    /// <summary>The walls a shot meets are the navigation bytes, which a whole simulation keeps current; a shot
    /// system on its own finds every tile solid.</summary>
    internal sealed class NavigationRefresh : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "navigation refresh";
            }
        }

        public void Execute(SimulationContext context)
        {
            context.Navigation.Refresh();
        }
    }

    private sealed class BounceSink : ISimulationEventSink
    {
        private readonly Action _bounced;

        public BounceSink(Action bounced)
        {
            _bounced = bounced;
        }

        public void Emit(in SimEvent simEvent)
        {
            if (simEvent.Kind == "shot_bounced")
            {
                _bounced();
            }
        }
    }
}
