// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>Q1988: Level 17's last hero party asks condition 44 (<c>0x005185EB</c>) for its seven losses; that starts timer 0, and
/// at 360 seconds the level's own tree sends the party again.</summary>
public sealed class Level17LastPartyTests
{
    private const byte LastParty = 7;

    [InstallFact]
    public void TheLastPartyComesAgainSixMinutesAfterItsLastHeroFalls()
    {
        const string level = "Level17";
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, level);
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, level)!;
        List<ThingRecord> things = GameDatabaseLoader.LoadCampaignThings(install, level)!;
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, level)!, players.Select(p => p.PlayerId));
        ThingProjection.Place(world, database, things, players.ToDictionary(p => p.PlayerId, p => p.StartingGold));
        TriggerTree tree = CampaignSimulationFactory.Triggers(GameDatabaseLoader.LoadCampaignLevel(install, level)!, players, things,
            GameDatabaseLoader.LoadCampaignTriggers(install, level)!);
        var sim = new GameSimulation(database, world, 1, [new CreatureHealthSystem()], tree);
        CreatureState[] Alive()
        {
            return [.. world.Creatures.Where(c => c.PartyId == LastParty && c.Dk2StateId != CreatureStateMachine.NoState)];
        }

        // The script sends it at 1400 seconds once flag 0 has counted the seven parties before it.
        world.Triggers.Write(0, FlagWriteMode.Assign, 7);
        sim.Run(SimulationTiming.TicksPerSecond * 1395);
        Assert.Empty(Alive());
        sim.Run(SimulationTiming.TicksPerSecond * 10);
        CreatureState[] heroes = Alive();
        Assert.Equal(7, heroes.Length);
        foreach (CreatureState hero in heroes.Skip(1))
        {
            CreatureDeathRules.BecomeCorpse(world, database, hero);
        }

        sim.Run(SimulationTiming.TicksPerSecond * 400);
        Assert.Same(heroes[0], Assert.Single(Alive()));

        CreatureDeathRules.BecomeCorpse(world, database, heroes[0]);
        sim.Run(SimulationTiming.TicksPerSecond * 355);
        Assert.Empty(Alive());
        sim.Run(SimulationTiming.TicksPerSecond * 10);
        Assert.Equal(7, Alive().Length);
    }
}
