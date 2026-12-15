// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>Level 15a's eleven heroes that arrive lying down, the only shipped use of trigger action 1's
/// <c>Flag</c> bit 7 (docs/research/trigger-dispatch-tables.md).</summary>
public sealed class CollapsedArrivalOnRealDataTests
{
    private const string Level = "Level15a";
    private const byte GateFlag = 19, GateValue = 3;
    private const byte Knight = 13, Dwarf = 14, Monk = 19, Fairy = 20;

    [InstallFact]
    public void Level15asElevenHeroesArriveDyingOnASixthOfTheirHealth()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, Level);
        List<TriggerRecord> triggers = GameDatabaseLoader.LoadCampaignTriggers(install, Level)!;
        Assert.Equal(11, triggers.OfType<ActionTriggerRecord>()
            .Count(r => r.Type == 1 && (r.Parameters["Flag"] & CreatureDeathRules.ArrivesCollapsedFlag) != 0));
        GameSimulation sim = CampaignSimulationFactory.Create(db,
            GameDatabaseLoader.LoadCampaignMap(install, Level)!,
            GameDatabaseLoader.LoadCampaignLevel(install, Level)!,
            GameDatabaseLoader.LoadCampaignPlayers(install, Level)!,
            GameDatabaseLoader.LoadCampaignThings(install, Level)!, triggers, 1);
        sim.Run(8);
        Assert.DoesNotContain(sim.World.Creatures, CreatureDeathRules.IsDying);

        sim.World.Triggers.Write(GateFlag, FlagWriteMode.Assign, GateValue);
        sim.Tick();

        (byte Type, int Window)[] lying = [.. sim.World.Creatures.Where(CreatureDeathRules.IsDying)
            .Select(c => (c.CreatureTypeId, CreatureDeathRules.DyingCountdown(db, c))).Order()];
        Assert.Equal(
            [
                (Knight, 666), (Knight, 666), (Knight, 666), (Knight, 666), (Dwarf, 166),
                (Monk, 416), (Monk, 416), (Fairy, 250), (Fairy, 250), (Fairy, 250), (Fairy, 250),
            ], lying);

        // Past the ordinary 240 turns the Knights are still there to be carried off.
        sim.Run(400);
        Assert.Equal(4, sim.World.Creatures.Count(c => c.CreatureTypeId == Knight
            && (c.Flags & CreatureDeathRules.ArrivesCollapsedFlag) != 0
            && !CreatureDeathRules.IsCorpse(c)));
    }
}
