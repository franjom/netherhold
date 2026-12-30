// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.AI;

/// <summary>This keeper's marks on gold rock as they stand within its turn, which DK2 keeps as the kind-2
/// list of the player's dig pool (count <c>+0x467C</c>, head <c>+0x465A</c>).</summary>
/// <remarks>DK2 marks and unmarks at once; our commands land next turn, so the marks are the view's
/// less those this turn's commands took off, and <see cref="Any"/> counts those they set. A tile holds
/// one order for all players: where two keepers mark one tile, the later mark sets its place in both
/// lists (Q2452).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/computer-keeper-messages.md")]
public sealed class KeeperGoldMarks
{
    private readonly KeeperView _view;
    private readonly List<PlayerCommand> _commands;

    /// <param name="commands">The turn's commands so far; unmarks are added to it.</param>
    public KeeperGoldMarks(KeeperView view, List<PlayerCommand> commands)
    {
        _view = view;
        _commands = commands;
    }

    /// <summary>Whether any gold rock is marked: the test both gold steps and the room planner's cost
    /// arm make (<c>0x00501158</c>, <c>0x005011D1</c>, <c>0x004FC9A1</c>).</summary>
    public bool Any
    {
        get
        {
            return Newest() is not null
                || _commands.Any(c => c is TagTilesCommand { Tagged: true } tag && tag.Tiles.Any(_view.IsGoldRock));
        }
    }

    /// <summary>Unmarks one tile, the list's head, its newest (<c>0x00500CB6</c>, <c>0x004FA7C0</c>).</summary>
    /// <remarks>DK2's loop means to unmark them all, but the handler frees the entry the loop then asks
    /// for the next one, and <c>0x00507E90</c> refuses a freed entry (DK2-186).</remarks>
    public void UnmarkNewest()
    {
        if (Newest() is TilePos tile)
        {
            _commands.Add(new TagTilesCommand(_view.PlayerId, [tile], false));
        }
    }

    /// <summary>The newest of the marks the turn began with that no command has taken off.</summary>
    private TilePos? Newest()
    {
        TilePos? newest = null;
        int order = -1;
        for (int i = 0; i < _view.TileCount; i++)
        {
            TilePos p = _view.FromIndex(i);
            if (_view.IsTaggedByMe(p) && _view.IsGoldRock(p) && _view.Tile(p).TagOrder > order && !Unmarked(p))
            {
                (newest, order) = (p, _view.Tile(p).TagOrder);
            }
        }

        return newest;
    }

    /// <summary>Whether a command of this turn has taken the tile's mark off.</summary>
    public bool Unmarked(TilePos p)
    {
        return _commands.Any(c => c is TagTilesCommand { Tagged: false } tag && tag.Tiles.Contains(p));
    }
}
