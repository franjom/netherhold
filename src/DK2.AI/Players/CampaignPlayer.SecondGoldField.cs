// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    private const int SecondGoldSeparation = 10;
    private const int SecondGoldRouteCost = 40;
    private const int SecondGoldMarkLimit = 3;
    private const int SecondGoldWorkers = 2;
    private const int SecondGoldSearchTicks = 64;
    private const int SecondGoldOpeningTicks = 5000;

    private readonly HashSet<TilePos> _secondGoldMarks = [];
    private GoldApproach? _secondGoldField;
    private GameTick? _secondGoldSearch;
    private bool _openedSecondGoldField;

    private int ActiveDigMarkLimit
    {
        get
        {
            return _strategy.PlanGoldRoutes && _secondGoldField is not null && _secondGoldMarks.Count > 0
                ? Math.Max(_strategy.MaxOutstandingTags, _strategy.SecondFieldMarkLimit) : _strategy.MaxOutstandingTags;
        }
    }

    private int SecondGoldMarks(PlayerObservation observation)
    {
        return _secondGoldMarks.Count(tile => (observation.Tiles[tile].Flags & PlayerTileFlags.Tagged) != 0
            && !_guardExcavationMarks.Contains(tile)
            && !(_site is Site ordinary && tile.X >= ordinary.Corner.X && tile.X < ordinary.Corner.X + ordinary.Side
                && tile.Y >= ordinary.Corner.Y && tile.Y < ordinary.Corner.Y + ordinary.Side));
    }

    private int MarkSecondGoldField(PlayerObservation observation, List<PlayerAction> actions)
    {
        PlayerTileGrid grid = observation.Tiles;
        _secondGoldMarks.RemoveWhere(tile => (grid[tile].Flags & PlayerTileFlags.Tagged) == 0);
        foreach (TilePos mark in _secondGoldMarks.OrderBy(tile => tile.Y).ThenBy(tile => tile.X))
        {
            if (!GoldSafe(observation, mark) && Fits(actions, 1))
            {
                actions.Add(new PlayerAction.TagArea(mark, mark, Untag: true));
            }
        }
        if (!_strategy.PlanGoldRoutes || _strategy.Dig != DigMode.GoldFirst || !WorkersForParallelDigging(observation) || !Fits(actions, 1))
        {
            _secondGoldField = null;
            return 0;
        }
        if (_secondGoldField is GoldApproach old && (!IsGold(grid[old.Seam]) || !GoldPathClear(observation, old.Path)))
        {
            _secondGoldField = null;
        }
        if (observation.Stamp.Tick.Value >= SecondGoldOpeningTicks && !_openedSecondGoldField)
        {
            _secondGoldField = null;
            return 0;
        }
        if (_secondGoldField is null
            && (_secondGoldSearch is not GameTick searched || observation.Stamp.Tick.Value - searched.Value >= SecondGoldSearchTicks))
        {
            _secondGoldSearch = observation.Stamp.Tick;
            if (FindGoldApproach(observation, null, preferMarked: true) is GoldApproach primary)
            {
                _secondGoldField = FindGoldApproach(observation, null, separateFrom: primary);
            }
        }
        if (_secondGoldField is not GoldApproach front)
        {
            return 0;
        }

        int marked = 0;
        for (int i = front.Path.Count - 2; i >= 0 && _secondGoldMarks.Count < SecondGoldMarkLimit && Fits(actions, 1); i--)
        {
            TilePos at = front.Path[i];
            PlayerTile tile = grid[at];
            if ((tile.Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Diggable | PlayerTileFlags.Tagged))
                    != (PlayerTileFlags.Solid | PlayerTileFlags.Diggable) || actions.Contains(new PlayerAction.TagArea(at, at)))
            {
                continue;
            }
            actions.Add(new PlayerAction.TagArea(at, at));
            _secondGoldMarks.Add(at);
            marked++;
        }
        if (marked > 0)
        {
            _openedSecondGoldField = true;
            NoteMore($"separate gold field at {front.Seam}: {marked} approach marks");
        }
        return marked;
    }

    private TilePos? SecondGoldBirth(PlayerObservation observation)
    {
        if (!_strategy.PlanGoldRoutes || _strategy.Dig != DigMode.GoldFirst || _secondGoldField is not GoldApproach front
            || observation.Stamp.Tick.Value >= SecondGoldOpeningTicks && !_openedSecondGoldField
            || !IsGold(observation.Tiles[front.Seam]) || !GoldPathClear(observation, front.Path))
        {
            return null;
        }

        for (int i = 0; i + 1 < front.Path.Count; i++)
        {
            TilePos face = front.Path[i], birth = front.Path[i + 1];
            if ((observation.Tiles[face].Flags & PlayerTileFlags.Tagged) != 0 && !_refusedImpTiles.Contains(birth)
                && PlayerActionRoutines.IsOwnFloor(observation.Tiles[birth], observation.Stamp.Player)
                && GoldSafe(observation, birth))
            {
                return birth;
            }
        }
        return null;
    }
}
