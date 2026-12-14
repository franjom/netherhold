// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    /// <summary>How many tiles of the way out, from the Heart's wall onward, no room or room wall may cover.</summary>
    private const int WayOutCorridorTiles = 10;

    /// <summary>The way out of a closed dungeon toward the playbook's nearest take target that rooms must leave open, or an empty
    /// list when none is kept: the first <see cref="WayOutCorridorTiles"/> tiles of a straight line from the Heart's centre
    /// along the axis the target lies furthest along, past the Heart's floor and ending before water, lava or rock that cannot
    /// be dug. In the closed layout a room's walls are never broken, and Level 5's rooms, planned while the land was still fog,
    /// walled the Heart in on every side (hash 606, seeds 3 and 5: the Treasury east, the Lair and a Hatchery south, the
    /// Workshop west), so no route reached the hero Prison at (24,42); the owner's dungeon kept a corridor south. Only the
    /// scanned and fogged sites of <see cref="ChooseRoomSite"/> are held to it; a guidance rectangle and the guard rooms'
    /// own squares are not.</summary>
    private List<TilePos> WayOutCorridor(PlayerObservation observation, TilePos home, out TilePos goal)
    {
        goal = default;
        if (!ClosedLayout || _strategy.TakeAt.Count == 0) { return []; }
        PlayerTileGrid grid = observation.Tiles;
        if (!grid.Contains(home) || grid[home].Room != RoomTypeId.DungeonHeart) { return []; }
        // The target nearest the Heart, not the playbook's itinerary order: kept toward Level 6b's first target, (15,73) some
        // 40 tiles west, the corridor crowded out its Workshop and Treasury and the level went from 3 wins in 6 to 1 (seeds
        // 1-6, 2026-12-14); toward the nearest one it changed nothing there.
        goal = _strategy.TakeAt[0];
        for (int i = 1; i < _strategy.TakeAt.Count; i++)
        {
            if (PlayerActionRoutines.DistanceSquared(_strategy.TakeAt[i], home) < PlayerActionRoutines.DistanceSquared(goal, home)) { goal = _strategy.TakeAt[i]; }
        }
        if (!grid.Contains(goal) || goal == home || grid[goal].Owner == observation.Stamp.Player) { return []; }
        var corridor = new List<TilePos>(WayOutCorridorTiles);
        // Straight out along the axis the target lies furthest along: a slanting line ruled out the sites on both of its
        // sides (Level 5 seed 1, 2026-12-14: the Lair waited until tick 2073 and the dungeon fell at 4131).
        TilePos step = Math.Abs(goal.X - home.X) > Math.Abs(goal.Y - home.Y)
            ? new TilePos(Math.Sign(goal.X - home.X), 0) : new TilePos(0, Math.Sign(goal.Y - home.Y));
        TilePos at = home;
        while (corridor.Count < WayOutCorridorTiles)
        {
            at = new TilePos(at.X + step.X, at.Y + step.Y);
            if (!grid.Contains(at)) { break; }
            PlayerTile tile = grid[at];
            if (tile.IsKnown && (tile.Flags & PlayerTileFlags.Solid) == 0 && tile.Room == RoomTypeId.DungeonHeart) { continue; }
            if (tile.IsKnown && ((tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) != 0
                || (tile.Flags & (PlayerTileFlags.Solid | PlayerTileFlags.Diggable)) == PlayerTileFlags.Solid)) { break; }
            corridor.Add(at);
        }
        return corridor;
    }

    /// <summary>Whether <paramref name="candidate"/>'s floor or ring covers a tile of the kept <paramref name="corridor"/> that
    /// the room it grows from (<paramref name="original"/>) does not cover already: a room placed before the corridor was kept
    /// may still grow away from it.</summary>
    private static bool ClosesWayOut(List<TilePos> corridor, Site candidate, Site? original)
    {
        foreach (TilePos at in corridor)
        {
            if (Covers(candidate, at) && !(original is Site previous && Covers(previous, at))) { return true; }
        }
        return false;

        static bool Covers(Site site, TilePos at)
        {
            return at.X >= site.Corner.X - 1 && at.X <= site.Corner.X + site.Width
                && at.Y >= site.Corner.Y - 1 && at.Y <= site.Corner.Y + site.Height;
        }
    }

    /// <summary>The refusal last told for each room, so the thought is written when it changes, not on every call.</summary>
    private readonly Dictionary<RoomTypeId, (int Refused, TilePos Goal)> _wayOutTold = [];
}
