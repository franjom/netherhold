// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>Creature trigger action 21 (<c>0x0049ADCF</c>) on the two levels that ship it: the keeper starts inside its
/// creature (Q1051).</summary>
public sealed class ScriptedPossessionTests
{
    [InstallTheory]
    [InlineData("Secret2")]
    [InlineData("Secret3")]
    public void TheLevelStartsWithItsCreaturePossessed(string level)
    {
        GameSimulation sim = Create(level);
        sim.Run(3 * SimulationTiming.TicksPerSecond);
        CreatureState creature = Assert.Single(sim.World.Creatures, c => c.Possessed);
        Assert.Equal(PlayerIds.FirstKeeper, creature.OwnerPlayerId);
        Assert.Equal(creature.Id, sim.World.Player(PlayerIds.FirstKeeper).PossessedCreatureId);
    }

    /// <summary>What a thrown worker's blow asks of a Boulder (<c>0x004B2D26</c>): without the flag it would take nothing (Q2241).</summary>
    [InstallFact]
    public void TheShippedBoulderIsDamageable()
    {
        Assert.Equal(ObjectFlags.Damageable, GameDatabaseLoader.Load(Dk2InstallGate.Path).ObjectById(BoulderRules.ObjectId)!.Flags & ObjectFlags.Damageable);
    }

    private static GameSimulation Create(string name)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, name);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, name)!;
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, name)!;
        List<ThingRecord> things = GameDatabaseLoader.LoadCampaignThings(install, name)!;
        LevelDef level = GameDatabaseLoader.LoadCampaignLevel(install, name)!;
        List<TriggerRecord> triggers = GameDatabaseLoader.LoadCampaignTriggers(install, name)!;
        return CampaignSimulationFactory.Create(db, map, level, players, things, triggers, 1);
    }
}
