// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Players;

namespace DK2.Behavior.Tests;

/// <summary>Doors in the observation: built doors on visible tiles, and the keeper's own door blueprints, which its screen
/// shows (owner, Level 4, 2026-12-09: the bot's Wooden Door blueprint); another keeper's blueprint stays hidden. The door
/// is invented.</summary>
public class PlayerObservationDoorTests
{
    private const byte Wooden = 1;

    [Fact]
    public void TheKeepersOwnDoorBlueprintIsShownAndAnotherKeepersIsNot()
    {
        GameDatabase basic = PlayerObservationTests.Database();
        var door = new DoorDef() { Name = "Wooden Door", DoorId = Wooden, Health = 1000, GoldCost = 250, ManufactureRequired = 1000 };
        var database = new GameDatabase(basic.Terrain.Values, basic.Rooms.Values, basic.Creatures.Values, basic.Variables,
            basic.KeeperSpells.Values, basic.Objects.Values, doors: [door]);
        int width = PlayerObservationTests.Width, height = PlayerObservationTests.Height;
        var tiles = new MapTile[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                tiles[y * width + x] = new MapTile(PlayerObservationTests.DirtPath, x < PlayerObservationTests.Seen ? (byte)3 : (byte)4, 0, 0);
            }
        }

        var world = WorldState.FromMap(database, new LevelMap(width, height, tiles), [3, 4], fogOfWarEnabled: true);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < PlayerObservationTests.Seen; x++)
            {
                world.Tile(x, y).SetExploredBy(3);
            }
        }

        ThingProjection.Place(world, database,
        [
            new DoorThing(new byte[20]) { X = 1, Y = 1, PlayerId = 3, DoorId = Wooden, Flags = 1, Unknown_0011 = new byte[3] },   // own blueprint
            new DoorThing(new byte[20]) { X = 2, Y = 1, PlayerId = 4, DoorId = Wooden, Flags = 1, Unknown_0011 = new byte[3] },   // enemy blueprint
            new DoorThing(new byte[20]) { X = 3, Y = 1, PlayerId = 4, DoorId = Wooden, Flags = 1, Unknown_0011 = new byte[3] },   // enemy, built
        ]);
        world.Doors.Single(d => d.X == 1).UnderConstruction = true;
        world.Doors.Single(d => d.X == 1).LockMode = 3;   // a blueprint shows no lock, whatever its mode
        world.Doors.Single(d => d.X == 2).UnderConstruction = true;
        world.Doors.Single(d => d.X == 3).UnderConstruction = false;

        PlayerObservation observation = new PlayerObservationBuilder(database, PlayerObservationTests.Viewer)
            .Capture(world, PlayerObservationTests.Stamp(world), []).Observation;

        Assert.Equal([new TilePos(1, 1), new TilePos(3, 1)], observation.Doors.Select(d => d.Tile).OrderBy(t => t.X));
        Assert.Equal(new PlayerId(3), observation.Doors.Single(d => d.Tile.X == 1).Owner);
        Assert.False(observation.Doors.Single(d => d.Tile.X == 1).Locked);
        Assert.True(observation.Doors.Single(d => d.Tile.X == 1).Blueprint);
        Assert.False(observation.Doors.Single(d => d.Tile.X == 3).Blueprint);
        Assert.Equal(PlayerActionKinds.None, observation.Offers.Actions & PlayerActionKinds.ToggleLock);   // no lock to toggle yet
    }
}
