// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class OwnerLevel5SpecialTests
{
    [InstallFact]
    public void TheOwnersObjectOneIsHauledAndStoredOnALibraryShelf()
    {
        const string fixture = "tests/DK2.Behavior.Tests/Fixtures/level5-owner-special/";
        var scenario = Scenario.Load(Dk2CaptureGate.PathFor(fixture + "level5.yaml"));
        InputJournal journal;
        using (FileStream input = File.OpenRead(Dk2CaptureGate.PathFor(fixture + "input.journal")))
        {
            journal = InputJournal.Read(input);
        }
        GameTick? pickedUp = null, stored = null;
        int carrier = -1;
        ObjectState? finalBox = null;
        TilePos finalTile = default;
        bool validShelf = false;
        var runner = new ScenarioRunner(GameDatabaseLoader.Load(Dk2InstallGate.Path), Dk2InstallGate.Path);
        GameSimulation? played = null;
        ScenarioResult result = runner.Replay(scenario, journal, new RunOptions
        {
            AfterTick = (_, sim) =>
            {
                played = sim;
                Watch(sim);
            }
        }, acceptOtherHashVersion: true);
        Assert.Equal(4000, result.TicksRun);
        Assert.NotNull(played);
        // The recorded commands end here; an Imp is on its way to the box, so play on without commands until it is stored.
        played.ProfileWith(NullSimulationProfiler.Instance);
        for (int turn = 0; turn < 400 && stored is null; turn++)
        {
            played.Tick();
            Watch(played);
        }

        void Watch(GameSimulation sim)
        {
            ObjectState box = sim.World.ObjectById(1)!;
            if (pickedUp is null && box.BeingDragged)
            {
                pickedUp = sim.World.CurrentTick;
                carrier = box.CarriedByCreatureId;
            }
            if (stored is null && box.StoredRoomAnchorTileIndex >= 0)
            {
                stored = sim.World.CurrentTick;
            }
            finalBox = box;
            finalTile = sim.World.TilePosition(box.TileIndex);
            RoomInstance? room = RoomIndex.RoomAt(sim.World, sim.Database, box.TileIndex);
            validShelf = room?.Definition.TypeId == RoomTypeId.Library
                && AutoFurnitureRules.IsFloorSlot(sim.World, room, box.TileIndex);
        }

        // Remake regression from the owner's commands; these are not native DK2 tick measurements.
        Assert.Equal(new GameTick(4140), pickedUp);
        Assert.Equal(25, carrier);
        Assert.Equal(new GameTick(4199), stored);
        Assert.NotNull(finalBox);
        Assert.Equal(128, finalBox.ObjectTypeId);
        Assert.Equal(PlayerIds.FirstKeeper, finalBox.OwnerPlayerId);
        Assert.False(finalBox.BeingDragged);
        Assert.Equal(1434, finalBox.StoredRoomAnchorTileIndex);
        Assert.Equal(new TilePos(7, 29), finalTile);
        Assert.True(validShelf);
    }
}
