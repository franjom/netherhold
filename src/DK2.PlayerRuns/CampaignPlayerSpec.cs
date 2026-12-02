// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.PlayerRuns;

/// <summary>The player-run limits a playbook's caps may stand in for (Task 3b).</summary>
[Flags]
public enum PlayerLimitFlags : byte { None = 0, MaxTicks = 1, MaxActions = 2, WallSeconds = 4, OutputMiB = 8 }

/// <summary>A campaign player run's settings, from the harness command line or the Godot adapter's launch arguments; test
/// policy, not DK2 rules.</summary>
public sealed record CampaignPlayerSpec(
    Data.Model.PlayerId Player, int MaxTicks = 14400, int WallSeconds = 600, int IntervalTicks = 4,
    int MaxActions = 4096, int StallTicks = 1200, int Retries = 3, int FinaleTicks = 400, int OutputMiB = 64,
    string? Receipt = null, string? Knowledge = null, int? Researchable = null)
{
    /// <summary>The knowledge directory the player reads (Task 3a), or null for none; <c>run</c> fills in
    /// the repository's <c>knowledge/</c> unless <c>--player-knowledge</c> names one or <c>none</c>.</summary>
    public string? KnowledgeDirectory
    {
        get
        {
            return Knowledge is null || Knowledge == KeeperKnowledgeFile.None ? null : Knowledge;
        }
    }

    /// <summary>The level's playbook file (Task 3b, <c>--playbook</c>), or null for none.</summary>
    public string? Playbook { get; init; }

    /// <summary>The limits the command line gave; a playbook's cap replaces only the others.</summary>
    public PlayerLimitFlags GivenLimits { get; init; }

    /// <summary>The playbook once <c>run</c> has loaded and reviewed it; null without one.</summary>
    public PlaybookFile.Loaded? LoadedPlaybook { get; init; }

    /// <summary>The knowledge rules the playbook switches on.</summary>
    public IReadOnlyList<string> PlaybookRules
    {
        get
        {
            return LoadedPlaybook?.Playbook.Rules ?? [];
        }
    }

    /// <summary>The limit flags a playbook's caps stand in for, each with its bit.</summary>
    public static readonly IReadOnlyList<(string Flag, PlayerLimitFlags Limit)> CappedFlags =
    [
        ("--player-max-ticks", PlayerLimitFlags.MaxTicks), ("--player-max-actions", PlayerLimitFlags.MaxActions),
        ("--player-wall-seconds", PlayerLimitFlags.WallSeconds), ("--player-output-mib", PlayerLimitFlags.OutputMiB),
    ];

    /// <summary>Bytes kept back from the output budget for the final journal record and report.</summary>
    public const long ReserveBytes = 1024 * 1024;

    public long OutputBytes
    {
        get
        {
            return (long)OutputMiB * 1024 * 1024;
        }
    }
}
