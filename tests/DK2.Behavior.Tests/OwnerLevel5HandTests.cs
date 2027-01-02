// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class OwnerLevel5HandTests
{
    /// <summary>The Dark Elf the owner picked up still enters on turn 1246, now as creature 19: a room keeps its
    /// place in the walk when it is claimed, so the draws before it come in another order.</summary>
    private const int DarkElf = 19;

    private static InputJournal WithPickedUp(InputJournal journal, int recorded, int now)
    {
        using var stream = new MemoryStream();
        using (var writer = new InputJournalWriter(stream, journal.Header))
        {
            foreach (long tick in journal.FrameTicks)
            {
                writer.WriteFrame(tick, new InputFrame([.. journal.FrameAt(tick).All.Select(command =>
                    command is PickUpCreatureCommand pick && pick.CreatureId == recorded ? pick with { CreatureId = now } : command)]));
            }

            writer.WriteEnd(journal.TicksRun ?? 0, journal.EndReason ?? "");
            stream.Position = 0;
            return InputJournal.Read(stream);
        }
    }

    [InstallFact]
    public void TheOwnersDarkElfDropRetainsTheCameraAngleForDrawing()
    {
        const string fixture = "tests/DK2.Behavior.Tests/Fixtures/level5-owner-special/";
        var scenario = Scenario.Load(Dk2CaptureGate.PathFor(fixture + "level5.yaml"));
        scenario.DurationTicks = 1416;
        InputJournal journal;
        using (FileStream input = File.OpenRead(Dk2CaptureGate.PathFor(fixture + "input.journal")))
        {
            journal = WithPickedUp(InputJournal.Read(input), recorded: 18, now: DarkElf);
        }
        CreatureState? dropped = null;
        CreatureView? drawn = null;
        var runner = new ScenarioRunner(GameDatabaseLoader.Load(Dk2InstallGate.Path), Dk2InstallGate.Path);
        ScenarioResult result = runner.Replay(scenario, journal, new RunOptions
        {
            AfterTick = (_, sim) =>
            {
                if (sim.World.CurrentTick == new GameTick(1416))
                {
                    dropped = sim.World.Creatures.Single(c => c.Id == DarkElf);
                    drawn = new WorldView(sim.Database, PlayerIds.FirstKeeper).Creatures(sim.World).Single(c => c.Id == DarkElf);
                }
            }
        }, acceptOtherHashVersion: true);
        // Remake regression from the owner's commands; no claim of native drop timing.
        Assert.Equal(1416, result.TicksRun);
        Assert.NotNull(dropped);
        Assert.Equal((6, PlayerIds.FirstKeeper), (dropped.CreatureTypeId, (byte)dropped.OwnerPlayerId));   // the owner's Dark Elf
        Assert.Equal(1415, dropped.DroppedTick);
        Assert.True(dropped.LandingPending);
        Assert.Equal(256, dropped.PreviousHeading);
        Assert.Equal(0, dropped.Heading);
        Assert.NotNull(drawn);
        Assert.Equal(new Dk2Angle(256), drawn.Value.PreviousHeading);
        Assert.Equal(202.5f, PoseInterpolator.CreatureTurn(drawn.Value, .5f).Yaw, 3);
    }
}
