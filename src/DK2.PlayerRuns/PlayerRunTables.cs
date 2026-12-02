// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using System.Text;
using DK2.Simulation.Players;

namespace DK2.PlayerRuns;

/// <summary>A player run's decision and action tables (what the controller saw and sent), written by any host that
/// drives a <see cref="PlayerRunCoordinator"/>: the harness beside its journal, the Godot adapter's watched run to its
/// <c>--player-out</c> folder. Evidence files are created new, never overwritten.</summary>
public static class PlayerRunTables
{
    public const string DecisionsFile = "player-decisions.tsv", ActionsFile = "player-actions.tsv";

    /// <summary>Writes <see cref="DecisionsFile"/> and <see cref="ActionsFile"/> for <paramref name="decisions"/> into
    /// <paramref name="directory"/>, creating it.</summary>
    public static void Write(string directory, IReadOnlyList<PlayerDecisionRecord> decisions)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        Directory.CreateDirectory(directory);
        var table = new StringBuilder("tick\trevision\tadvance_ticks\trequests\tcommands\treason\n");
        foreach (PlayerDecisionRecord d in decisions)
        {
            table.Append(CultureInfo.InvariantCulture, $"{d.Tick.Value}\t{d.Revision.Value}\t{d.AdvanceTicks}\t{d.Requests.Count}\t{d.Commands}\t{Tsv(d.Reason)}\n");
        }

        WriteNew(Path.Combine(directory, DecisionsFile), Encoding.UTF8.GetBytes(table.ToString()));

        var actions = new StringBuilder("action_id\tdecided_tick\tkind\taction\tstatus\treason\tscheduled_tick\n");
        foreach (PlayerDecisionRecord d in decisions)
        {
            for (int i = 0; i < d.Requests.Count; i++)
            {
                PlayerRequest q = d.Requests[i];
                PlayerReceipt r = d.Receipts[i];
                actions.Append(CultureInfo.InvariantCulture,
                    $"{q.Id.Value}\t{d.Tick.Value}\t{q.Action.Kind}\t{Tsv(q.Action.ToString())}\t{r.Status}\t{r.Reason}\t{r.ScheduledTick?.Value}\n");
            }
        }

        WriteNew(Path.Combine(directory, ActionsFile), Encoding.UTF8.GetBytes(actions.ToString()));
    }

    /// <summary>Evidence is never overwritten.</summary>
    public static void WriteNew(string path, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(bytes);
    }

    /// <summary>A table cell: tabs and line breaks become spaces.</summary>
    internal static string Tsv(string? text)
    {
        return (text ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
    }
}
