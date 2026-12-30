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

        Assert.Equal([349, 350], seen.Where(s => s.Request.EffectId.Value is 349 or 350)
            .Select(s => (int)s.Request.EffectId.Value).Order());
        Assert.All(seen.Where(s => s.Request.EffectId.Value is 349 or 350), s => Assert.Equal(1, s.Turn));
        (long Turn, ViewEffectRequest Request)[] mist = [.. seen.Where(s => s.Request.EffectId.Value is 348 or 360)];
        Assert.Equal(7, mist.Count(s => s.Request.EffectId.Value == 348));
        Assert.Single(mist, s => s.Request.EffectId.Value == 360);
        Assert.Equal(10, seen.Count);
        Assert.All(mist, s =>
        {
            int x = s.Request.Position.X.Raw, y = s.Request.Position.Y.Raw;
            Assert.Equal((0x800, 0x800), (x & 0xFFF, y & 0xFFF));
            Assert.InRange(s.Turn, 0, 7);
            Assert.Equal(FrontEndGateEffects.MistAge(x >> 12, y >> 12), s.Turn);
        });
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
        var model = new RoomConstructionParticles(database, 7, () => new EffectTime(0));
        foreach (ViewEffectRequest request in due)
        {
            model.Request(request);
        }

        for (int now = 50; now <= 10_000; now += 50)
        {
            model.AdvanceTo(new EffectTime(now + 1));
        }

        Assert.NotEmpty(model.Particles);
    }

    private static (GameDatabase, WorldState) Load()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "FrontEnd3DLevel");
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "FrontEnd3DLevel")!;
        return (database, WorldState.FromMap(database, map, new byte[] { 1, 2, 3 }, fogOfWarEnabled: false));
    }
}
