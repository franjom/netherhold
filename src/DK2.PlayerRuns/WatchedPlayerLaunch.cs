// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using DK2.Data.Model;
using DK2.Presentation;

namespace DK2.PlayerRuns;

/// <summary>
/// A rendered game's request to let the campaign player play (the Godot adapter's <c>-- --campaign-player 3</c>), in
/// the harness's flag names: <c>--campaign-player &lt;keeper&gt;</c>, <c>--playbook &lt;file&gt;</c>,
/// <c>--player-knowledge &lt;dir|none&gt;</c>, <c>--player-max-ticks</c>, <c>--player-interval-ticks</c>,
/// <c>--player-max-actions</c>, <c>--player-stall-ticks</c>, <c>--player-retries</c>, <c>--player-finale-ticks</c>,
/// and <c>--player-out &lt;dir&gt;</c>, where the run's tables and hashes are written when the level ends. The harness's
/// wall-time, output and receipt flags have no meaning here.
/// </summary>
public sealed record WatchedPlayerLaunch(CampaignPlayerSpec Spec, string? OutputDirectory)
{
    /// <summary>The flags this launch reads, besides the level's own.</summary>
    public static readonly IReadOnlyList<string> Flags =
    [
        "--campaign-player", "--playbook", "--player-knowledge", "--player-max-ticks", "--player-interval-ticks",
        "--player-max-actions", "--player-stall-ticks", "--player-retries", "--player-finale-ticks", "--player-out",
    ];

    /// <summary>The launch <paramref name="args"/> ask for, or null when they name no <c>--campaign-player</c>. A relative
    /// path is taken from <paramref name="baseDirectory"/>: the Godot adapter passes the repository's root, since Godot runs
    /// in its project's folder whatever folder the command was typed in.</summary>
    /// <exception cref="ArgumentException">A flag is malformed, or a player flag comes without <c>--campaign-player</c>;
    /// the message names it.</exception>
    public static WatchedPlayerLaunch? Parse(IReadOnlyList<string> args, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(baseDirectory);
        if (Text(args, "--campaign-player") is not string who)
        {
            foreach (string arg in args)
            {
                if (arg != "--campaign-player" && Contains(Flags, arg))
                {
                    throw new ArgumentException($"{arg} needs --campaign-player.");
                }
            }

            return null;
        }

        // A misspelt limit must not silently fall back to its default, as in the harness.
        foreach (string arg in args)
        {
            if (arg.StartsWith("--player-", StringComparison.Ordinal) && !Contains(Flags, arg))
            {
                throw new ArgumentException($"{arg} is not a flag a watched run reads.");
            }
        }

        if (!byte.TryParse(who, NumberStyles.None, CultureInfo.InvariantCulture, out byte id) || !PlayerIds.IsKeeper(id))
        {
            throw new ArgumentException($"--campaign-player {who} is not a keeper.");
        }

        var defaults = new CampaignPlayerSpec(new PlayerId(id));
        int interval = Number(args, "--player-interval-ticks", defaults.IntervalTicks);
        if (interval > 40)
        {
            throw new ArgumentException($"--player-interval-ticks {interval} exceeds 40.");
        }

        string? knowledge = Text(args, "--player-knowledge");
        string? playbook = Text(args, "--playbook");
        string? output = Text(args, "--player-out");
        var spec = new CampaignPlayerSpec(new PlayerId(id), Number(args, "--player-max-ticks", defaults.MaxTicks),
            IntervalTicks: interval, MaxActions: Number(args, "--player-max-actions", defaults.MaxActions),
            StallTicks: Number(args, "--player-stall-ticks", defaults.StallTicks), Retries: Number(args, "--player-retries", defaults.Retries),
            FinaleTicks: Number(args, "--player-finale-ticks", defaults.FinaleTicks, allowZero: true),
            Knowledge: knowledge is null || knowledge == KeeperKnowledgeFile.None ? knowledge : Path.GetFullPath(knowledge, baseDirectory))
        {
            Playbook = playbook is null ? null : Path.GetFullPath(playbook, baseDirectory),
            GivenLimits = GivenLimits(args),
        };
        return new WatchedPlayerLaunch(spec, output is null ? null : Path.GetFullPath(output, baseDirectory));
    }

    /// <summary>The repository's root above <paramref name="path"/> (the folder holding <c>DK2.slnx</c>), or null outside
    /// one.</summary>
    public static string? RepositoryRoot(string path)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "DK2.slnx")))
            {
                return dir.FullName;
            }
        }

        return null;
    }

    /// <summary>The limits the arguments gave, of those a playbook's caps may stand in for.</summary>
    private static PlayerLimitFlags GivenLimits(IReadOnlyList<string> args)
    {
        PlayerLimitFlags given = PlayerLimitFlags.None;
        foreach ((string flag, PlayerLimitFlags limit) in CampaignPlayerSpec.CappedFlags)
        {
            if (Contains(args, flag))
            {
                given |= limit;
            }
        }

        return given;
    }

    /// <summary>A flag's value; a flag present without one (at the end, or followed by another flag) is malformed.</summary>
    private static string? Text(IReadOnlyList<string> args, string flag)
    {
        string? value = LaunchArguments.Value(args, flag);
        if (Contains(args, flag) && (value is null || value.Length == 0 || value.StartsWith("--", StringComparison.Ordinal)))
        {
            throw new ArgumentException($"{flag} needs a value.");
        }

        return value;
    }

    private static int Number(IReadOnlyList<string> args, string flag, int fallback, bool allowZero = false)
    {
        if (Text(args, flag) is not string text)
        {
            return fallback;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < (allowZero ? 0 : 1))
        {
            throw new ArgumentException($"{flag} {text} is not a {(allowZero ? "non-negative" : "positive")} whole number.");
        }

        return value;
    }

    private static bool Contains(IReadOnlyList<string> list, string item)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == item)
            {
                return true;
            }
        }

        return false;
    }
}
