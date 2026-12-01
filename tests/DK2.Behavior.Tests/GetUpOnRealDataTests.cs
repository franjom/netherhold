// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>State 257's hold from the shipped Getup animations (ADR-0348, Q527): every length the
/// Level 1–3 captures measured, as the longest 257 run of a type that ends in a room drop.</summary>
public class GetUpOnRealDataTests
{
    [InstallTheory]
    [InlineData(5, 51, 8)]   // Warlock
    [InlineData(7, 69, 11)]  // Goblin
    [InlineData(10, 29, 5)]  // Troll
    [InlineData(12, 84, 13)] // Firefly
    [InlineData(14, 16, 4)]  // Dwarf
    [InlineData(29, 22, 4)]  // Lord of the Land
    public void TheShippedGetupAnimationGivesTheCapturedGetUpLength(byte creatureId, int frames, int capturedTicks)
    {
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "level3");
        CreatureDef definition = db.CreatureById(creatureId);
        Assert.Equal((frames, 30), (definition.GetUpFrames, definition.GetUpFramesPerSecond));
        Assert.Equal(capturedTicks, DropLandingRules.GetUpTicks(definition));
    }

    /// <summary>The same lengths from the production path: the stun's end starts action 53 on art 27
    /// (0x004811E5) and state 257 holds until the action runner ends it (0x00496AA0).</summary>
    [InstallTheory]
    [InlineData(5, 8)]   // Warlock
    [InlineData(7, 11)]  // Goblin
    [InlineData(10, 5)]  // Troll
    [InlineData(12, 13)] // Firefly
    [InlineData(14, 4)]  // Dwarf
    [InlineData(29, 4)]  // Lord of the Land
    public void TheGetUpActionHoldsState257ForTheCapturedLength(byte creatureId, int capturedTicks)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, "level3");
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "level3")!;
        var world = WorldState.FromMap(db, map, [PlayerIds.Unowned, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(db, creatureId, PlayerIds.FirstKeeper,
            new TilePos(6, 6)); // the status step alone runs: the tile does not enter the clock
        creature.Dk2StateId = DropLandingRules.StunnedState;
        creature.StateEnteredTick = -1;
        creature.StunTicks = 1;
        var simulation = new GameSimulation(db, world, 1, [new CreatureStatusSystem()]);
        simulation.Tick();
        Assert.Equal(DropLandingRules.GettingUpState, creature.Dk2StateId);
        int held = 1;
        while (creature.Dk2StateId == DropLandingRules.GettingUpState && held < 100)
        {
            simulation.Tick();
            held += creature.Dk2StateId == DropLandingRules.GettingUpState ? 1 : 0;
        }

        Assert.Equal(capturedTicks, held);
    }
}
