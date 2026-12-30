// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The effects the front end's Hero Gate starts by itself (<c>0x004DF6E0</c>).</summary>
public sealed class FrontEndGateEffectsTests
{
    [InstallFact]
    public void TheHoldersBeamsAndSparklesStartOnTurnOneAndTheMistWithinEightTurns()
    {
        (GameDatabase database, WorldState world) = Load();
        var gate = new FrontEndGateEffects(world, database);
        var seen = new List<(long Turn, ViewEffectRequest Request)>();
        var due = new List<ViewEffectRequest>();
        for (long turn = 40; turn < 60; turn++)
        {
            due.Clear();
            gate.Collect(new GameTick(turn), due);
            seen.AddRange(due.Select(r => (turn - 40, r)));
        }

        // The turns worked out by hand from the draws of 0x004DF8FC-0x004DF947; the slabs are the room's (2, 7) to (4, 10).
        Assert.Equal(
        [
            (0, 348, 0x2800, 0x7800),
            (1, 348, 0x4800, 0x8800),
            (1, 349, 0x3800, 0x7800),
            (1, 350, 0x3800, 0x8000),
            (2, 348, 0x4800, 0x9800),
            (3, 360, 0x2800, 0x9800),
            (4, 348, 0x2800, 0x8800),
            (5, 348, 0x4800, 0x7800),
            (6, 348, 0x2800, 0xA800),
            (7, 348, 0x4800, 0xA800)
        ], seen.Select(s => ((int)s.Turn, (int)s.Request.EffectId.Value, s.Request.Position.X.Raw, s.Request.Position.Y.Raw)).Order());
    }

    [InstallFact]
    public void TheMenusStationLetsEveryGateEffectShow()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, GameSessionRequest.FrontEnd().LevelName);
        var station = FrontEndStation.Open(level, new CampaignProfile(), false, PlayerIds.FirstKeeper, 1);
        var due = new List<ViewEffectRequest>();
        station.GateEffects.Collect(new GameTick(0), due);
        station.GateEffects.Collect(new GameTick(8), due);
        var view = new WorldView(station.Simulation.Database);
        Assert.Equal(10, due.Count);
        Assert.All(due, request => Assert.True(WorldEffectVisibility.Effect(station.Simulation.World, view,
            station.Simulation.Navigation, PlayerIds.FirstKeeper, request)));
    }

    [InstallFact]
    public void ALateFirstFrameStillStartsEveryEffectOnce()
    {
        (GameDatabase database, WorldState world) = Load();
        var gate = new FrontEndGateEffects(world, database);
        var due = new List<ViewEffectRequest>();
        gate.Collect(new GameTick(0), due);
        gate.Collect(new GameTick(30), due);
        gate.Collect(new GameTick(31), due);
        Assert.Equal(10, due.Count);
    }

    [InstallFact]
    public void TheEffectsStillShowTenSecondsLaterAsTheyRenewThemselves()
    {
        (GameDatabase database, WorldState world) = Load();
        var gate = new FrontEndGateEffects(world, database);
        var due = new List<ViewEffectRequest>();
        gate.Collect(new GameTick(0), due);
        gate.Collect(new GameTick(8), due);
        foreach (ViewEffectRequest request in due)
        {
            var model = new RoomConstructionParticles(database, 7, () => new EffectTime(0));
            model.Request(request);
            for (int now = 50; now <= 10_000; now += 50)
            {
                model.AdvanceTo(new EffectTime(now + 1));
            }

            Assert.True(model.Particles.Count > 0, $"effect {request.EffectId.Value} is gone");
        }
    }

    private static (GameDatabase, WorldState) Load()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "FrontEnd3DLevel");
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "FrontEnd3DLevel")!;
        return (database, WorldState.FromMap(database, map, new byte[] { 1, 2, 3 }, fogOfWarEnabled: false));
    }
}
