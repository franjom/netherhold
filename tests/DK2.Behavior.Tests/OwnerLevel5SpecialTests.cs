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
        // The owner's commands end before turn 4000; the Imps need longer to open the way to the box.
        scenario.DurationTicks = 5000;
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
        ScenarioResult result = runner.Replay(scenario, journal, new RunOptions
        {
            AfterTick = (_, sim) =>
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
        }, acceptOtherHashVersion: true);

        // Remake regression from the owner's commands; these are not native DK2 tick measurements.
        // Every change to the order of the random draws moves them: 703's recharge turns (Q1773), and 704's
        // room order and Training Target draw (Q733, Q1348), after which nothing interrupts the carrier.
        Assert.Equal(5000, result.TicksRun);
        Assert.Equal(new GameTick(3224), pickedUp);
        Assert.Equal(39, carrier);
        Assert.Equal(new GameTick(3283), stored);
        Assert.NotNull(finalBox);
        Assert.Equal(128, finalBox.ObjectTypeId);
        Assert.Equal(PlayerIds.FirstKeeper, finalBox.OwnerPlayerId);
        Assert.False(finalBox.BeingDragged);
        Assert.Equal(1434, finalBox.StoredRoomAnchorTileIndex);
        Assert.Equal(new TilePos(7, 29), finalTile);
        Assert.True(validShelf);
    }
}
