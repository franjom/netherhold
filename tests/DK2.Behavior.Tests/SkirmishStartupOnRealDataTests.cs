// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>The lobby's defaults and the skirmish start on shipped maps (docs/research/skirmish-startup.md).</summary>
public sealed class SkirmishStartupOnRealDataTests
{
    private static readonly PlayerId Second = new PlayerId(4);
    private static readonly PlayerId Third = new PlayerId(5);

    /// <summary>The types each list offers, by the definitions' own filters.</summary>
    [InstallFact]
    public void TheListsOfferTheTypesTheDefinitionFiltersPass()
    {
        var settings = SkirmishSettings.ForMap(GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Circlet"));

        Assert.Equal([3, 4, 5, 6, 7, 10, 11, 12, 22, 23, 24, 45], settings.CreaturePools.Select(r => (int)r.TypeId));
        Assert.Equal([1, 2, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17], settings.Rooms.Select(r => (int)r.TypeId));
        Assert.Equal([1, 2, 3, 4, 5, 6], settings.Doors.Select(r => (int)r.TypeId));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 16], settings.Traps.Select(r => (int)r.TypeId));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13], settings.Spells.Select(r => (int)r.TypeId));
    }

    /// <summary>Every keeper starts on the lobby's pools and rooms, whatever the level gave it.</summary>
    [InstallTheory]
    [InlineData("Circlet")]
    [InlineData("Siege")]
    [InlineData("TrapTime")]
    public void EveryKeeperStartsOnTheLobbysPoolsAndRooms(string level)
    {
        (GameSimulation sim, GameDatabase db, SkirmishSettings settings) = Start(level);
        WorldState world = sim.World;

        foreach (PlayerId keeper in world.ActivePlayerOrder.Where(p => p.IsKeeper))
        {
            Assert.All(settings.CreaturePools, row => Assert.Equal(row.Value, PortalRules.PoolRemaining(world, db, keeper, row.TypeId)));
            Assert.All(settings.Rooms, row => Assert.Contains(world.Player(keeper).Availabilities,
                a => a.Kind == AvailabilityKind.Room && a.TypeId == row.TypeId && a.Value == row.Value));
        }
    }

    [InstallFact]
    public void AnUntouchedCircletIsTheHumanAgainstOneComputer()
    {
        (GameSimulation sim, _, SkirmishSettings settings) = Start("Circlet");

        sim.Run(8);

        Assert.Equal([Second], SkirmishStartupRules.ComputersOf(settings, GameDatabaseLoader.LoadCampaignPlayers(Dk2InstallGate.Path, "Circlet")!));
        Assert.Equal(PlayerStatus.Conquered, sim.World.Player(Third).Status);
        Assert.True(sim.World.Player(Second).HeartHealth > 0);
        Assert.True(sim.World.Player(new PlayerId(PlayerIds.FirstKeeper)).HeartHealth > 0);
    }

    private static (GameSimulation Sim, GameDatabase Db, SkirmishSettings Settings) Start(string level)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, level);
        var settings = SkirmishSettings.ForMap(db);
        return (CampaignSimulationFactory.Create(db,
            GameDatabaseLoader.LoadCampaignMap(install, level)!,
            GameDatabaseLoader.LoadCampaignLevel(install, level)!,
            GameDatabaseLoader.LoadCampaignPlayers(install, level)!,
            GameDatabaseLoader.LoadCampaignThings(install, level)!,
            GameDatabaseLoader.LoadCampaignTriggers(install, level)!, 1,
            fogOfWarEnabled: true, gameMode: GameMode.Skirmish, skirmish: settings), db, settings);
    }
}
