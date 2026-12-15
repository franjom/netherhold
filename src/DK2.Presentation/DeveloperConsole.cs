// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>The developer console's text, history and commands (ours, not DK2's). It runs the seven cheat
/// actions DK2 registers but never sends (cheats.md §8); a host draws <see cref="Output"/> and
/// <see cref="Entry"/>, types into it and queues what <see cref="Submit"/> returns.</summary>
/// <remarks>English until ADR-0587's catalog exists.</remarks>
public sealed class DeveloperConsole
{
    public const int MaximumEntryLength = 64;
    public const int OutputLines = 12;

    private static readonly (string Name, DeveloperCheat Cheat, string Help)[] Commands =
    [
        ("grant-all", DeveloperCheat.GrantEverything, "10,000 gold and mana, every room, spell, trap and door, blueprints finished, map revealed"),
        ("finish-traps", DeveloperCheat.CompleteTraps, "finish your trap blueprints"),
        ("finish-doors", DeveloperCheat.CompleteDoors, "finish your door blueprints"),
        ("invulnerable-heart", DeveloperCheat.HeartInvulnerable, "your Dungeon Heart takes no damage for the rest of the level"),
        ("kill-heroes", DeveloperCheat.KillHeroes, "kill every hero; one that heals on its own land survives there"),
        ("kill-creatures", DeveloperCheat.KillOthersCreatures, "kill every creature that is not yours, allies included; Imps on their own land survive"),
        ("destroy-hearts", DeveloperCheat.DestroyOtherHearts, "destroy every other keeper's Dungeon Heart, allies included"),
    ];

    private readonly List<string> _output = [];
    private readonly List<string> _history = [];
    private int _recall;

    public bool IsOpen { get; private set; }

    /// <summary>The text being typed.</summary>
    public string Entry { get; private set; } = "";

    /// <summary>The newest lines, oldest first.</summary>
    public IReadOnlyList<string> Output
    {
        get
        {
            return _output;
        }
    }

    public void Open()
    {
        IsOpen = true;
        Entry = "";
        _recall = _history.Count;
        if (_output.Count == 0)
        {
            Print("Type help for the commands. Using one marks this game as cheated.");
        }
    }

    public void Close()
    {
        IsOpen = false;
    }

    /// <summary>Takes a typed code point; control characters and what does not fit are ignored.</summary>
    public void Type(uint codePoint)
    {
        if (codePoint is < ' ' or 0x7F or > 0xFFFF or (>= 0xD800 and <= 0xDFFF) || Entry.Length >= MaximumEntryLength)
        {
            return;
        }

        Entry += (char)codePoint;
    }

    public void Backspace()
    {
        if (Entry.Length > 0)
        {
            Entry = Entry[..^1];
        }
    }

    /// <summary>Steps through the submitted lines, negative for older; past the newest is an empty entry.</summary>
    public void Recall(int step)
    {
        _recall = Math.Clamp(_recall + step, 0, _history.Count);
        Entry = _recall < _history.Count ? _history[_recall] : "";
    }

    /// <summary>Runs the entry, where a space may stand for the hyphen. Returns the command to queue for <paramref name="player"/>, or null when the
    /// line is not a cheat or <paramref name="mode"/> refuses one: multiplayer, as DK2 refuses its typed
    /// cheats (cheats.md §5).</summary>
    public DeveloperCheatCommand? Submit(PlayerId player, GameMode mode)
    {
        string line = Entry.Trim();
        Entry = "";
        if (line.Length == 0)
        {
            return null;
        }

        _history.Add(line);
        _recall = _history.Count;
        Print("> " + line);
        if (line.Equals("help", StringComparison.OrdinalIgnoreCase))
        {
            foreach ((string name, _, string help) in Commands)
            {
                Print($"{name}: {help}");
            }

            return null;
        }

        string wanted = line.Replace(' ', '-');
        foreach ((string name, DeveloperCheat cheat, _) in Commands)
        {
            if (!wanted.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (mode == GameMode.Multiplayer)
            {
                Print("Not available in multiplayer.");
                return null;
            }

            Print("Done on the next game turn.");
            return new DeveloperCheatCommand(player, cheat);
        }

        Print("Unknown command. Type help for the commands.");
        return null;
    }

    private void Print(string line)
    {
        if (_output.Count == OutputLines)
        {
            _output.RemoveAt(0);
        }

        _output.Add(line);
    }
}
