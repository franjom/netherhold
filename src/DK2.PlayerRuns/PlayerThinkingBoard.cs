// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using System.Text;
using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.PlayerRuns;

/// <summary>One routine's latest note: what the controller last said about it, and on which decision's tick.</summary>
public readonly record struct PlayerRoutineNote(string Routine, bool Acted, string Note, GameTick Tick);

/// <summary>
/// What a watched run's controller is thinking, for the watcher's overlay: each routine's latest note (the
/// <see cref="PlayerDecision.Thoughts"/> the harness writes to <c>player-thinking.tsv</c>), in the order the routines
/// first spoke, and the player's own count of gold, Imps and fighters from its last observation. Reads the coordinator's
/// decisions incrementally; a debugging aid, not part of any run's evidence.
/// </summary>
public sealed class PlayerThinkingBoard
{
    private readonly PlayerRunCoordinator _coordinator;
    private readonly HashSet<CreatureTypeId> _workers;
    private readonly List<PlayerRoutineNote> _notes = [];
    private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);
    private int _decisionsRead;

    /// <param name="workers">The creature types the player counts as Imps (the database's worker flag).</param>
    public PlayerThinkingBoard(PlayerRunCoordinator coordinator, IEnumerable<CreatureTypeId> workers)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _workers = [.. workers ?? throw new ArgumentNullException(nameof(workers))];
    }

    public IReadOnlyList<PlayerRoutineNote> Notes
    {
        get
        {
            return _notes;
        }
    }

    /// <summary>The decisions read so far; it changes when <see cref="Update"/> found a new one.</summary>
    public int Decisions
    {
        get
        {
            return _decisionsRead;
        }
    }

    /// <summary>Reads the decisions made since the last call; true when there was one.</summary>
    public bool Update()
    {
        IReadOnlyList<PlayerDecisionRecord> decisions = _coordinator.Decisions;
        if (_decisionsRead == decisions.Count)
        {
            return false;
        }

        for (; _decisionsRead < decisions.Count; _decisionsRead++)
        {
            PlayerDecisionRecord decision = decisions[_decisionsRead];
            foreach (PlayerThought thought in decision.Thoughts)
            {
                var note = new PlayerRoutineNote(thought.Routine, thought.Acted, thought.Note, decision.Tick);
                if (_index.TryGetValue(thought.Routine, out int at))
                {
                    _notes[at] = note;
                }
                else
                {
                    _index[thought.Routine] = _notes.Count;
                    _notes.Add(note);
                }
            }
        }

        return true;
    }

    /// <summary>The overlay's text: the tick, the player's gold, Imps and fighters as it last saw them, its state, then one
    /// line per routine.</summary>
    public string Describe(GameTick tick, string? ended)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"campaign player {_coordinator.Options.Player.Value}  tick {tick.Value}");
        if (_coordinator.LastObservation is PlayerObservation seen)
        {
            int imps = 0, fighters = 0;
            foreach (PlayerCreatureSummary creature in seen.Creatures)
            {
                if (_workers.Contains(creature.Type))
                {
                    imps++;
                }
                else
                {
                    fighters++;
                }
            }

            text.Append(CultureInfo.InvariantCulture,
                $"  gold {seen.Gold.Value}  imps {imps}  fighters {fighters}  (seen at tick {seen.Stamp.Tick.Value})");
        }

        text.Append('\n').Append(ended is null ? "playing" : "stopped: " + ended).Append(CultureInfo.InvariantCulture,
            $"  decisions {_decisionsRead}\n");
        foreach (PlayerRoutineNote note in _notes)
        {
            text.Append(CultureInfo.InvariantCulture, $"{note.Tick.Value,6} {(note.Acted ? '*' : ' ')} {note.Routine}: {note.Note}\n");
        }

        return text.ToString();
    }
}
