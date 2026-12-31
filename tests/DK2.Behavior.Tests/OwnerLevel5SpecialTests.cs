// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class OwnerLevel5SpecialTests
{
    [InstallFact]
    public void TheOwnersObjectOneIsHauledAndStoredOnALibraryShelfBeforeTick4000()
    {
        const string fixture = "tests/DK2.Behavior.Tests/Fixtures/level5-owner-special/";
        var scenario = Scenario.Load(Dk2CaptureGate.PathFor(fixture + "level5.yaml"));
        InputJournal journal;
        using (FileStream input = File.OpenRead(Dk2CaptureGate.PathFor(fixture + "input.journal")))
        {
            journal = WithoutTheLiftOfTheCarrier(InputJournal.Read(input));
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
        Assert.Equal(4000, result.TicksRun);
        Assert.Equal(new GameTick(3681), pickedUp);
        Assert.Equal(12, carrier);
        Assert.Equal(new GameTick(3763), stored);
        Assert.NotNull(finalBox);
        Assert.Equal(128, finalBox.ObjectTypeId);
        Assert.Equal(PlayerIds.FirstKeeper, finalBox.OwnerPlayerId);
        Assert.False(finalBox.BeingDragged);
        Assert.Equal(1434, finalBox.StoredRoomAnchorTileIndex);
        Assert.Equal(new TilePos(7, 29), finalTile);
        Assert.True(validShelf);
    }

    /// <summary>The owner's hand picks Imp 12 up at tick 3710. Since a payday's draws go to the newest creature first
    /// (Q1476) that Imp is the one carrying the box then, so this one recorded lift is left out.</summary>
    private static InputJournal WithoutTheLiftOfTheCarrier(InputJournal recorded)
    {
        using var copy = new MemoryStream();
        int left = 0;
        using (var writer = new InputJournalWriter(copy, recorded.Header))
        {
            foreach (long tick in recorded.FrameTicks.Order())
            {
                PlayerCommand[] kept = [.. recorded.FrameAt(tick).All.Where(c => !(tick == 3710
                    && c is PickUpCreatureCommand { CreatureId: 12 }))];
                left += recorded.FrameAt(tick).All.Count - kept.Length;
                writer.WriteFrame(tick, InputFrame.Of(kept));
            }

            writer.WriteEnd(recorded.TicksRun!.Value, recorded.EndReason!);
        }

        Assert.Equal(1, left);
        copy.Position = 0;
        return InputJournal.Read(copy);
    }
}
