// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

public sealed partial class CampaignPlayer
{
    // Leave room for an attacker to move during the landing stun. Creature reach and speed are not in the view.
    private const int DefenceLandingClearanceTiles = 2;

    private bool IsSafeDefenceLanding(PlayerObservation observation, TilePos at, bool allowsRoom = false)
    {
        PlayerTileGrid grid = observation.Tiles;
        if (!grid.Contains(at) || _noDrop.Contains(at) || RoadCastleClosed(at))
        {
            return false;
        }
        PlayerTile tile = grid[at];
        return PlayerActionRoutines.IsOwnFloor(tile, observation.Stamp.Player) && (allowsRoom || tile.Room == default)
            && !PlayerActionRoutines.ThreatNear(observation, at, DefenceLandingClearanceTiles)
            && !observation.EnemyTraps.Any(trap => InReach(at.X - trap.Tile.X, at.Y - trap.Tile.Y, trap.ReachTiles));
    }

    private TilePos? SafeDefenceLanding(PlayerObservation observation, TilePos toward)
    {
        PlayerTileGrid grid = observation.Tiles;
        TilePos? best = null;
        long bestDistance = long.MaxValue;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                long distance = PlayerActionRoutines.DistanceSquared(at, toward);
                if (distance < bestDistance && IsSafeDefenceLanding(observation, at))
                {
                    best = at;
                    bestDistance = distance;
                }
            }
        }
        return best;
    }

    private TilePos? DefenceFormationDrop(PlayerObservation observation, TilePos enemy, TilePos home, FightStyle style)
    {
        TilePos ideal = PlayerActionRoutines.FormationPoint(enemy, home, style);
        TilePos? landing = SafeDefenceLanding(observation, ideal);
        if (style is FightStyle.Flanker or FightStyle.Blitzer && (landing is not TilePos behind || Chebyshev(behind, ideal) > 2
            || PlayerActionRoutines.DistanceSquared(behind, home) <= PlayerActionRoutines.DistanceSquared(enemy, home)))
        {
            landing = SafeDefenceLanding(observation, PlayerActionRoutines.FormationPoint(enemy, home, FightStyle.Blocker));
        }
        return landing;
    }

    private (TilePos Tile, RoomTypeId Room)? _defenceCareDrop;

    private bool SendToFood(PlayerObservation observation, PlayerThingHandle handle, TilePos at, List<PlayerAction> actions)
    {
        if (PlayerActionRoutines.NearestRoomTile(observation, RoomTypeId.Hatchery, at, _noDrop) is not TilePos to
            || !IsSafeDefenceLanding(observation, to, allowsRoom: true)
            || !observation.Things.Any(thing => thing.Handle == handle && (thing.Actions & PlayerThingActions.PickUp) != 0))
        {
            return false;
        }
        actions.Add(new PlayerAction.PickUp(handle));
        _defenceCareDrop = (to, RoomTypeId.Hatchery);
        Note($"bring a hungry defender at {at} to the Hatchery at {to}");
        return true;
    }

    private bool DropDefenceCare(PlayerObservation observation, TilePos home, List<PlayerAction> actions)
    {
        if (_defenceCareDrop is not { } care)
        {
            return false;
        }
        if (observation.HandCount == 0)
        {
            _defenceCareDrop = null;
            return false;
        }

        TilePos? safe = IsSafeDefenceLanding(observation, care.Tile, allowsRoom: true)
            && observation.Tiles[care.Tile].Room == care.Room ? care.Tile : SafeDefenceLanding(observation, home);
        if (safe is TilePos at && (observation.Offers.Actions & PlayerActionKinds.DropAt) != 0)
        {
            actions.Add(new PlayerAction.DropAt(at));
            _lastDrop = (at, observation.HandCount);
            _lastDropTick = observation.Stamp.Tick;
            Note($"drop the defender headed for care at {at}");
        }
        else
        {
            Note("wait with a defender in hand for safe access to care");
        }
        return true;
    }
}
