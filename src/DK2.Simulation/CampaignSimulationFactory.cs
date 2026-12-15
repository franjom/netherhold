// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>Starts a campaign or My Pet Dungeon level from loaded records, including its player and party scripts.
/// The world takes the session's <see cref="GameMode"/>, which 0x0053A010 sets before the level loads (4 for My Pet Dungeon).</summary>
public static class CampaignSimulationFactory
{
    public static GameSimulation Create(
        GameDatabase database, LevelMap map, LevelDef level,
        IReadOnlyList<PlayerDef> players, IReadOnlyList<ThingRecord> things,
        IReadOnlyList<TriggerRecord> triggers, ulong seed, bool fogOfWarEnabled = false,
        GameMode gameMode = GameMode.Campaign, SkirmishSettings? skirmish = null)
    {
        return Create(database, map, level, players, things, triggers, new SimRandom(seed), fogOfWarEnabled, gameMode, skirmish);
    }

    /// <summary>As the seeded <see cref="Create(GameDatabase, LevelMap, LevelDef, IReadOnlyList{PlayerDef}, IReadOnlyList{ThingRecord}, IReadOnlyList{TriggerRecord}, ulong, bool, GameMode, SkirmishSettings)"/>,
    /// on the random stream <paramref name="random"/> (a watched campaign player run takes the harness's).</summary>
    public static GameSimulation Create(
        GameDatabase database, LevelMap map, LevelDef level,
        IReadOnlyList<PlayerDef> players, IReadOnlyList<ThingRecord> things,
        IReadOnlyList<TriggerRecord> triggers, SimRandom random, bool fogOfWarEnabled = false,
        GameMode gameMode = GameMode.Campaign, SkirmishSettings? skirmish = null)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (skirmish is not null && gameMode is not (GameMode.Skirmish or GameMode.Multiplayer))
        {
            throw new ArgumentException("Skirmish settings need the skirmish or multiplayer mode.", nameof(skirmish));
        }

        var world = WorldState.FromMap(database, map,
            players.Select(p => p.PlayerId), fogOfWarEnabled: fogOfWarEnabled || skirmish is not null, gameMode: gameMode);
        ThingProjection.Place(world, database, things,
            players.ToDictionary(p => p.PlayerId, p => p.StartingGold));
        if (skirmish is not null)
        {
            SkirmishStartupRules.Apply(world, database, skirmish, SkirmishStartupRules.ComputersOf(skirmish, players));
        }

        return new GameSimulation(database, world, random, SimulationSystems.Default(), Triggers(level, players, things, triggers));
    }

    /// <summary>A level's trigger tree, fresh: one per simulation, since the tree holds state.</summary>
    public static TriggerTree Triggers(LevelDef level, IReadOnlyList<PlayerDef> players,
        IReadOnlyList<ThingRecord> things, IReadOnlyList<TriggerRecord> triggers)
    {
        return new TriggerTree(triggers, level.TriggerId, things.OfType<HeroPartyThing>(),
            players.Select(p => new TriggerPlayerRoot(p.PlayerId, p.TriggerId)));
    }
}
