// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text.Json;
using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Players;

namespace DK2.Behavior.Tests;

public class PlayerGuidanceObservationTests
{
    [Fact]
    public void ActiveGuidanceSurvivesFogWithoutRevealingHiddenWorld()
    {
        (GameDatabase database, WorldState world) = PlayerObservationTests.World();
        PlayerObservationTests.AddHiddenDifferences(database, world);
        var min = new TilePos(6, 1);
        var max = new TilePos(7, 2);
        Enable(database, world, 1, min, max);
        var simulation = new GameSimulation(database, world, 1, []);
        ulong before = simulation.StateHash();

        PlayerObservation observation = Observe(database, world);

        Assert.Equal(new PlayerGuidanceRectangle(min, max), Assert.Single(observation.GuidanceRectangles));
        Assert.Equal(default, observation.Tiles[min]);
        Assert.Equal(default, observation.Tiles[max]);
        Assert.Empty(observation.Things);
        Assert.Empty(observation.EnemyTraps);
        Assert.Empty(observation.Doors);
        Assert.Empty(observation.Rooms);
        Assert.Equal(before, simulation.StateHash());
        Assert.False(world.Tile(min).IsExploredBy(PlayerObservationTests.Viewer));
    }

    [Fact]
    public void ClearingAndExpiryRemoveGuidanceFromLaterCapturesOnly()
    {
        (GameDatabase database, WorldState world) = PlayerObservationTests.World();
        Enable(database, world, 1, new TilePos(1, 1), new TilePos(2, 2));
        Enable(database, world, 2, new TilePos(5, 1), new TilePos(6, 2), 1);
        var builder = new PlayerObservationBuilder(database, PlayerObservationTests.Viewer);
        PlayerObservation first = builder.Capture(world, PlayerObservationTests.Stamp(world), []).Observation;
        Assert.Equal(2, first.GuidanceRectangles.Count);

        world.TileHighlights.Set(world, new ActionPointId(1), 0);
        Assert.Equal(new PlayerGuidanceRectangle(new TilePos(5, 1), new TilePos(6, 2)),
            Assert.Single(builder.Capture(world, PlayerObservationTests.Stamp(world, 2), []).Observation.GuidanceRectangles));
        world.TileHighlights.AdvanceTick();
        Assert.Empty(builder.Capture(world, PlayerObservationTests.Stamp(world, 3), []).Observation.GuidanceRectangles);
        Assert.Equal(2, first.GuidanceRectangles.Count);
    }

    [Fact]
    public void GuidanceUsesRenderedMapBoundsAndDeduplicatesAfterClipping()
    {
        (GameDatabase database, WorldState world) = PlayerObservationTests.World();
        Enable(database, world, 1, new TilePos(6, 1), new TilePos(20, 20));
        Enable(database, world, 2, new TilePos(6, 1), new TilePos(7, 2));
        Enable(database, world, 3, new TilePos(20, 20), new TilePos(30, 30));
        Enable(database, world, 4, new TilePos(7, 2), new TilePos(6, 1));

        Assert.Equal(new PlayerGuidanceRectangle(new TilePos(6, 1), new TilePos(7, 2)),
            Assert.Single(Observe(database, world).GuidanceRectangles));
    }

    [Fact]
    public void GuidanceInputIsCopiedAndCannotBeMutatedThroughObservation()
    {
        var expected = new PlayerGuidanceRectangle(new TilePos(1, 2), new TilePos(3, 4));
        PlayerGuidanceRectangle[] input = [expected];
        (GameDatabase _, WorldState world) = PlayerObservationTests.World();
        var observation = new PlayerObservation { Stamp = PlayerObservationTests.Stamp(world), GuidanceRectangles = input };
        input[0] = default;
        Assert.Equal(expected, Assert.Single(observation.GuidanceRectangles));
        Assert.Throws<NotSupportedException>(() => ((IList<PlayerGuidanceRectangle>)observation.GuidanceRectangles)[0] = default);
        Assert.Empty(new PlayerObservation { Stamp = observation.Stamp }.GuidanceRectangles);
        Assert.Throws<ArgumentNullException>(() => new PlayerObservation { Stamp = observation.Stamp, GuidanceRectangles = null! });
    }

    [Fact]
    public void Schema16JsonCarriesInclusiveGuidanceBounds()
    {
        (GameDatabase _, WorldState world) = PlayerObservationTests.World();
        var observation = new PlayerObservation
        {
            Stamp = PlayerObservationTests.Stamp(world),
            GuidanceRectangles = [new PlayerGuidanceRectangle(new TilePos(5, 1), new TilePos(7, 2))],
        };
        string json = JsonSerializer.Serialize(new { Schema = PlayerObservation.SchemaVersion, observation.GuidanceRectangles });
        using var document = JsonDocument.Parse(json);
        Assert.Equal(17, document.RootElement.GetProperty("Schema").GetInt32());   // guidance since 16; own door blueprints since 17
        PlayerGuidanceRectangle[] restored = JsonSerializer.Deserialize<PlayerGuidanceRectangle[]>(
            document.RootElement.GetProperty("GuidanceRectangles").GetRawText())!;
        Assert.Equal(new PlayerGuidanceRectangle(new TilePos(5, 1), new TilePos(7, 2)), Assert.Single(restored));
    }

    private static PlayerObservation Observe(GameDatabase database, WorldState world)
    {
        return new PlayerObservationBuilder(database, PlayerObservationTests.Viewer)
            .Capture(world, PlayerObservationTests.Stamp(world), []).Observation;
    }

    private static void Enable(GameDatabase database, WorldState world, byte id, TilePos min, TilePos max, short durationTicks = -1)
    {
        ThingProjection.Place(world, database, [new ActionPointThing(new byte[24])
        {
            ActionPointId = id, StartX = min.X, StartY = min.Y,
            EndX = max.X, EndY = max.Y, Name = "guidance fixture",
        }]);
        world.TileHighlights.Set(world, new ActionPointId(id), durationTicks);
    }
}
