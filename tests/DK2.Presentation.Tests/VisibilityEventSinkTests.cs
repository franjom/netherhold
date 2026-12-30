// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public sealed class VisibilityEventSinkTests
{
    [Fact]
    public void SightAdmitsAnEffectInTheNextTickWithoutAFrameDrain()
    {
        (GameSimulation? simulation, WorldView? view) = Fixture();
        var received = new List<bool>();
        var sink = new VisibilityEventSink(view, simulation.World, new PlayerId(1),
            new VisibilityRecorder(view, simulation.World, new TilePos(10, 10), received));

        sink.Emit(Sight(simulation.CurrentTick, new TilePos(10, 10), 1));
        simulation.Run(1);
        sink.Emit(Effect(simulation.CurrentTick));

        Assert.Equal(new[] { false, true }, received);
    }

    /// <summary>A cast of Sight of Evil makes effect 45 at its tile's corner, two tiles high, for the caster's view alone
    /// (0x004485BA-0x004485FA, Q2436), once the region shows the tile.</summary>
    [Fact]
    public void ACastOfSightMakesItsSparkleForTheCaster()
    {
        (GameSimulation? simulation, WorldView? view) = Fixture();
        var events = new ListEventSink();
        var sink = new VisibilityEventSink(view, simulation.World, new PlayerId(1), events);

        sink.Emit(Sight(simulation.CurrentTick, new TilePos(10, 12), 2));
        Assert.DoesNotContain(events.Events, e => e.EffectRequest is not null);

        sink.Emit(Sight(simulation.CurrentTick, new TilePos(10, 12), 1));
        ViewEffectRequest sparkle = Assert.Single(events.Events, e => e.EffectRequest is not null).EffectRequest!.Value;
        Assert.Equal((new EffectId(45), new PlayerId(1)), (sparkle.EffectId, sparkle.Owner));
        Assert.Equal(new FpPosition3(new Fp32(10 << 12), new Fp32(12 << 12), new Fp32(0x2000)), sparkle.Position);
    }

    [Fact]
    public void ReplacementRegionIsAppliedBeforeForwardingItsEvent()
    {
        (GameSimulation? simulation, WorldView? view) = Fixture();
        var received = new List<bool>();
        var sink = new VisibilityEventSink(view, simulation.World, new PlayerId(1),
            new VisibilityRecorder(view, simulation.World, new TilePos(10, 10), received));
        sink.Emit(Sight(simulation.CurrentTick, new TilePos(10, 10), 1));
        simulation.Run(24);
        sink.Emit(Effect(simulation.CurrentTick));
        sink.Emit(Sight(simulation.CurrentTick, new TilePos(25, 25), 1));
        sink.Emit(Effect(simulation.CurrentTick));

        Assert.Equal(new[] { false, true, false, false }, received);
    }

    [Fact]
    public void PossessionChangesAreAppliedBeforeFilteringEachEffect()
    {
        (GameSimulation? simulation, WorldView? view) = Fixture();
        var received = new List<bool>();
        var sink = new VisibilityEventSink(view, simulation.World, new PlayerId(1),
            new VisibilityRecorder(view, simulation.World, new TilePos(10, 10), received));
        sink.Emit(Effect(simulation.CurrentTick));
        simulation.World.Player(new PlayerId(1)).PossessedCreatureId = 9;
        sink.Emit(Effect(simulation.CurrentTick));
        simulation.World.Player(new PlayerId(1)).PossessedCreatureId = 0;
        sink.Emit(Effect(simulation.CurrentTick));

        Assert.Equal(new[] { false, true, false }, received);
    }

    [Fact]
    public void AnotherViewersSightCannotReplaceTheLocalRegion()
    {
        (GameSimulation? simulation, WorldView? view) = Fixture();
        var received = new List<bool>();
        var sink = new VisibilityEventSink(view, simulation.World, new PlayerId(1),
            new VisibilityRecorder(view, simulation.World, new TilePos(10, 10), received));
        sink.Emit(Sight(simulation.CurrentTick, new TilePos(10, 10), 1));
        simulation.Run(24);
        sink.Emit(Sight(simulation.CurrentTick, new TilePos(25, 25), 2));
        sink.Emit(Effect(simulation.CurrentTick));

        Assert.Equal(new[] { false, true, true }, received);
    }

    private sealed class VisibilityRecorder : ISimulationEventSink
    {
        private readonly WorldView _view;
        private readonly WorldState _world;
        private readonly TilePos _tile;
        private readonly List<bool> _received;

        public VisibilityRecorder(WorldView view, WorldState world, TilePos tile,
                List<bool> received)
        {
            _view = view;
            _world = world;
            _tile = tile;
            _received = received;
        }

        public void Emit(in SimEvent simEvent)
        {
            // The cast's own sparkle, which the sink adds, is not one of the events under test.
            if (simEvent.EffectRequest is null)
            {
                _received.Add(_view.CanShowTile(_world, _tile));
            }
        }
    }

    private static SimEvent Sight(GameTick tick, TilePos tile, byte viewer)
    {
        return new SimEvent(tick, "test", "sight", "")
        {
            SightRegion = new SightRegionRequest(new PlayerId(viewer), tile, 64, 5),
        };
    }

    private static SimEvent Effect(GameTick tick)
    {
        return new SimEvent(tick, "test", "effect", "");
    }

    private static (GameSimulation Simulation, WorldView View) Fixture()
    {
        var terrain = new TerrainDef
        {
            Name = "Floor", TerrainId = 0, Flags = 0,
            StartingHealth = 1, MaxHealth = 1, GoldValue = 0, ManaGain = 0, MaxManaGain = 0,
            Damage = 0, MaxHealthTypeTerrainId = 0, DestroyedTypeTerrainId = 0,
            Depth = new Fp32(0), NameStringId = 0, TooltipStringId = 0,
        };
        var database = new GameDatabase([terrain], [], [], new GlobalVariables());
        MapTile[] tiles = [.. Enumerable.Repeat(new MapTile(0, 0, 0, 0), 900)];
        var world = WorldState.FromMap(database, new LevelMap(30, 30, tiles), [1, 2], true);
        return (new GameSimulation(database, world, 1, []), new WorldView(database, 1));
    }
}
