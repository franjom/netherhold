// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Players;
using DK2.TestSupport;
using static DK2.Behavior.Tests.PlayerObservationTests;

namespace DK2.Behavior.Tests;

public class PlayerObservationLeverTests
{
    /// <summary>A Casino lever the hand may pull is captured as an input target of its own kind (Q956); the observation
    /// lists it as the object it is, with no action yet.</summary>
    [InstallFact]
    public void AUsableCasinoLeverIsObservedAsAnObject()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        byte claimed = db.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId;
        var tiles = new MapTile[16 * 16];
        Array.Fill(tiles, new MapTile(claimed, Viewer.Value, 0, 0));
        var world = WorldState.FromMap(db, new LevelMap(16, 16, tiles), [PlayerIds.Neutral, PlayerIds.Good, Viewer.Value],
            fogOfWarEnabled: false);
        for (int y = 7; y <= 9; y++)
        {
            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Casino), Viewer);
            }
        }

        var at = new TilePos(8, 8);
        ObjectState lever = world.SpawnObject(db, AutoFurnitureRules.CasinoLeverObjectId, Viewer, world.TileIndex(at));
        lever.AutoPlaced = true;
        Assert.Contains(PlayerInputSnapshot.Capture(new WorldView(db, Viewer), world, Viewer, db).Targets,
            t => t.Kind == PlayerInputTargetKind.CasinoLever && t.Id == lever.Id);

        PlayerObservationCapture capture = new PlayerObservationBuilder(db, Viewer).Capture(world, Stamp(world), []);

        PlayerVisibleThing seen = Assert.Single(capture.Observation.Things, t => t.Tile == at && t.Kind == PlayerThingKind.Object);
        Assert.Equal(((ObjectTypeId?)new ObjectTypeId(AutoFurnitureRules.CasinoLeverObjectId), Viewer, PlayerThingActions.None),
            (seen.ObjectType, seen.Owner, seen.Actions));
    }
}
