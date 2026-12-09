// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Players;

namespace DK2.PlayerRuns;

/// <summary>A campaign player configuration the run refuses before its first tick; the message says why.</summary>
public sealed class CampaignPlayerRefusedException : Exception
{
    public CampaignPlayerRefusedException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

/// <summary>
/// Builds the campaign player and its run options the one way every host does (<c>run --campaign-player</c> in the
/// harness, <c>--campaign-player</c> in the Godot adapter), so a watched game and a headless one face the same controller
/// under the same limits: <see cref="Prepare"/> resolves the knowledge, the level's research count and the playbook,
/// <see cref="PlayerRunFor"/> makes the controller.
/// </summary>
public static class CampaignPlayerSetup
{
    /// <summary>The map spec of a campaign level, as scenarios and playbooks name it (<c>campaign:level6b</c>).</summary>
    public const string CampaignPrefix = "campaign:";

    /// <summary>The random stream a level's run starts with under the harness's <c>random: dk2</c>, the one the campaign
    /// ladder plays: DK2's own generator seeded with <paramref name="seed"/>, 0 standing for DK2's level-start seed. A
    /// watched game seeded the same plays the harness's game.</summary>
    public static SimRandom LevelRandom(ulong seed)
    {
        return new SimRandom(new Dk2Lcg(seed == 0 ? Dk2Lcg.LevelStartSeed : (uint)seed));
    }

    /// <summary>Completes <paramref name="spec"/> for a run on <paramref name="mapSpec"/>: the repository's knowledge above
    /// <paramref name="knowledgeFrom"/> unless the spec names a directory or none (Task 3a); the level's researchable count
    /// from <paramref name="installDirectory"/>; the playbook (Task 3b), reviewed for this level, its caps standing in for
    /// limits not given. A playbook warning goes to <paramref name="warn"/>; a cap beyond
    /// <paramref name="durationTicks"/> (the scenario's, null when the host has none) is refused, as is a playbook or
    /// knowledge file that does not load.</summary>
    /// <exception cref="CampaignPlayerRefusedException">The run must not start; the message says why.</exception>
    public static CampaignPlayerSpec Prepare(CampaignPlayerSpec spec, string mapSpec, string knowledgeFrom, string? installDirectory,
        int? durationTicks, Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(mapSpec);
        ArgumentNullException.ThrowIfNull(warn);
        if (spec.Knowledge is null)
        {
            spec = spec with { Knowledge = KeeperKnowledgeFile.DefaultDirectory(knowledgeFrom) ?? KeeperKnowledgeFile.None };
        }
        // What the level lets the player research, read from its files as a player knows it (Task 3a).
        if (spec.Researchable is null && installDirectory is not null)
        {
            spec = spec with { Researchable = KeeperKnowledgeFile.ResearchableItems(installDirectory, mapSpec, spec.Player) };
        }

        if (spec.Playbook is string playbookPath)
        {
            PlaybookFile.Loaded playbook;
            try { playbook = PlaybookFile.Load(playbookPath, GameSimulation.CurrentHashVersion); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                throw new CampaignPlayerRefusedException(ex.Message, ex);
            }
            if (!string.Equals(playbook.Playbook.Level, mapSpec.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw new CampaignPlayerRefusedException($"the playbook is for {playbook.Playbook.Level}, the scenario plays {mapSpec}");
            }
            if (playbook.Playbook.Rules.Count > 0 && spec.KnowledgeDirectory is null)
            {
                throw new CampaignPlayerRefusedException(
                    $"the playbook asks for rules {string.Join(", ", playbook.Playbook.Rules)}, but the player reads no knowledge");
            }
            foreach (string warning in playbook.Warnings)
            {
                warn(warning);
            }

            spec = WithCaps(spec, playbook.Playbook.Caps) with { LoadedPlaybook = playbook };
            if (durationTicks is int duration && playbook.Playbook.Caps.MaxTicks is int capped
                && (spec.GivenLimits & PlayerLimitFlags.MaxTicks) == 0 && capped > duration)
            {
                throw new CampaignPlayerRefusedException(
                    $"the playbook's max-ticks {capped} exceeds the scenario's duration_ticks {duration}");
            }
        }
        if (spec.KnowledgeDirectory is string knowledgeDirectory)
        {
            try { KeeperKnowledgeFile.Load(knowledgeDirectory, spec.Researchable, spec.PlaybookRules); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
            {
                throw new CampaignPlayerRefusedException(ex.Message, ex);
            }
        }
        return spec;
    }

    /// <summary>The campaign player and its run options. <paramref name="database"/> is the game's database without the
    /// level's variables, as the harness's <c>run</c> passes it; <paramref name="stopRequested"/> is the host's budget.</summary>
    public static PlayerRunOptions PlayerRunFor(GameDatabase database, CampaignPlayerSpec spec, PlayerRunId id,
        Func<string?>? stopRequested)
    {
        IEnumerable<CreatureTypeId> workers = database.Creatures.Values
            .Where(c => (c.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker).Select(c => new CreatureTypeId(c.CreatureId));
        KeeperKnowledgeFile.Loaded? knowledge = spec.KnowledgeDirectory is string directory ? KeeperKnowledgeFile.Load(directory, spec.Researchable, spec.PlaybookRules) : null;
        var controller = new CampaignPlayer(new CampaignPlayerOptions(id, spec.Player, workers)
        {
            Knowledge = knowledge?.Knowledge ?? KeeperKnowledge.None,
            AttractionTargets = knowledge?.AttractionTargets ?? new Dictionary<RoomTypeId, int>(),
            TileTargets = knowledge?.TileTargets ?? new Dictionary<RoomTypeId, int>(),
            SlotTargets = knowledge?.SlotTargets ?? new Dictionary<RoomTypeId, int>(),
            // Definition data, as a player reads it off the level's variables: a heart stores on its
            // sixteen non-platform tiles (Q52, ADR-0027).
            GoldPerTreasuryTile = database[VariableTypeId.MaxGoldPerTreasuryTile],
            HeartGold = 16 * database[VariableTypeId.MaxGoldPerDungeonHeartTile],
            CombatPitMaxLevel = database[VariableTypeId.CombatPitMaxExperienceLevel],
            // A data set without the variable (a synthetic one) keeps the shipped 4.
            TrainingMaxLevel = database.Variables.TryGet(VariableTypeId.TrainingRoomMaxExperienceLevel, out int trainingCap) ? trainingCap : 4,
            FreeImps = database[VariableTypeId.MinimumImpThreshold],
            FightStyles = database.Creatures.Values.ToDictionary(c => new CreatureTypeId(c.CreatureId), c => c.FightStyle),
            CreatureNames = database.Creatures.Values.ToDictionary(c => new CreatureTypeId(c.CreatureId), c => c.Name),
            Fearless = database.Creatures.Values.Where(c => (c.Flags & CreatureFlags.IsFearless) != 0)
                .Select(c => new CreatureTypeId(c.CreatureId)).ToHashSet(),
            LairBeds = database.Creatures.Values.Where(LairRules.NeedsBed)
                .ToDictionary(c => new CreatureTypeId(c.CreatureId), c => new ObjectTypeId(c.LairObjectId)),
            HungryTypes = database.Creatures.Values.Where(CreatureHealthRules.CanGetHungry)
                .Select(c => new CreatureTypeId(c.CreatureId)).ToHashSet(),
            GoldObjects = database.Objects.Values.Where(o => o.IsGold).Select(o => new ObjectTypeId(o.ObjectId)).ToHashSet(),
            ResearchItems = spec.Researchable ?? 0,
            // The heroes worth converting (owner R10, rules R44): a player knows them by name.
            Converts = database.Creatures.Values.Where(c => c.Name is "Guard" or "Knight" or "Fairy" or "Giant" or "Royal Guard" or "Monk")
                .Select(c => new CreatureTypeId(c.CreatureId)).ToHashSet(),
            Heroes = database.Creatures.Values.Where(c => (c.Flags & CreatureFlags.IsGood) != 0)
                .Select(c => new CreatureTypeId(c.CreatureId)).ToHashSet(),
            // The heroes tortured for map information while the Prison has room (owner R72).
            Informants = database.Creatures.Values.Where(c => c.Name is "Wizard" or "Thief" or "Elven Archer")
                .Select(c => new CreatureTypeId(c.CreatureId)).ToHashSet(),
            AdvanceTicks = spec.IntervalTicks,
            StallWindowTicks = spec.StallTicks,
            RecoveryAttempts = spec.Retries,
            Playbook = spec.LoadedPlaybook?.Playbook,
            // The closed layout is every level's default (owner, 2026-12-08); a playbook may say `layout: base`.
            DefaultLayout = PlayerLayout.Closed,
            // Sleep, food and the Workshop before the Treasury (owner's Level 3 wins, 2026-12-08 and 12-09: Lair, Hatchery,
            // Workshop by turn 707, Treasury about 1000; was: Lair at turn 217, Hatchery 335,
            // Treasury 1014; the Heart holds 16,000 meanwhile). A playbook's rooms still replace these.
            Rooms = [RoomTypeId.Lair, RoomTypeId.Hatchery, RoomTypeId.Workshop, RoomTypeId.Treasury],
        });
        return new PlayerRunOptions(controller, spec.Player, id)
        {
            MaxTicks = spec.MaxTicks,
            FinaleTicks = spec.FinaleTicks,
            Limits = new PlayerSessionLimits(maxAdmittedActions: spec.MaxActions),
            StopRequested = stopRequested,
        };
    }

    /// <summary>The spec with each playbook cap standing in for a limit the command line did not give.</summary>
    public static CampaignPlayerSpec WithCaps(CampaignPlayerSpec spec, PlaybookCaps caps)
    {
        bool Free(PlayerLimitFlags limit)
        {
            return (spec.GivenLimits & limit) == 0;
        }

        return spec with
        {
            MaxTicks = caps.MaxTicks is int ticks && Free(PlayerLimitFlags.MaxTicks) ? ticks : spec.MaxTicks,
            MaxActions = caps.MaxActions is int actions && Free(PlayerLimitFlags.MaxActions) ? actions : spec.MaxActions,
            WallSeconds = caps.WallSeconds is int wall && Free(PlayerLimitFlags.WallSeconds) ? wall : spec.WallSeconds,
            OutputMiB = caps.OutputMiB is int mib && Free(PlayerLimitFlags.OutputMiB) ? mib : spec.OutputMiB,
        };
    }
}
