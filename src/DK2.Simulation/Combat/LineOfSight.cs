// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Navigation;

namespace DK2.Simulation.Combat;

/// <summary>What a tile does to a line of sight: the per-tile question DK2's line walker asks
/// (<c>0x004511A0</c>). Separate from the walker so the walk can be tested on a grid of bits.</summary>
public interface ISightBlocker
{
    /// <summary>True when the tile at (<paramref name="x"/>, <paramref name="y"/>) stops sight.</summary>
    bool Blocks(int x, int y);
}

/// <summary>DK2's line-of-sight test between two things (<c>0x004512F0</c>, called by every target
/// scan with its two flags at 0 and 1): a fixed-point walk along the straight line from one point
/// to the other, one tile boundary at a time, asking each tile entered whether it blocks. The
/// tile the walk starts in is never asked; the tile the target stands in is, when entered.
/// (docs/research/combat-acquisition.md §5)</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/combat-acquisition.md")]
public static class LineOfSight
{
    private const int TileMask = unchecked((int)0xFFFF0000);

    /// <summary>Whether <paramref name="grid"/> leaves the line from one position to the other
    /// clear. Positions are 1/4096-tile world units; the walk runs in 16.16 tile units, as the
    /// original shifts both points left by four before it starts.</summary>
    public static bool Clear(ISightBlocker grid, int fromX, int fromY, int toX, int toY)
    {
        int x = fromX << 4, y = fromY << 4;
        int dx = (toX << 4) - x, dy = (toY << 4) - y;

        while (true)
        {
            if ((((x + dx) ^ x) & TileMask) == 0 && (((y + dy) ^ y) & TileMask) == 0)
            {
                return true;
            }

            // Distance to the next boundary on each axis, and the parameter (2.14) at which the
            // line reaches it. Going backwards the boundary is the one just below the tile.
            int stepToX = 0x10000 - (x & 0xFFFF);
            int stepToY = 0x10000 - (y & 0xFFFF);
            int tx = int.MaxValue, ty = int.MaxValue;
            if (dx != 0)
            {
                if (dx < 0)
                {
                    stepToX = -(x & 0xFFFF) - 1;
                }

                tx = (stepToX << 14) / dx;
            }
            if (dy != 0)
            {
                if (dy < 0)
                {
                    stepToY = -(y & 0xFFFF) - 1;
                }

                ty = (stepToY << 14) / dy;
            }

            bool crossedX = false, crossedY = false;
            if (ty > tx)
            {
                int stepY = unchecked(tx * dy) >> 14;
                crossedX = true;
                y += stepY;
                dy -= stepY;
                x += stepToX;
                dx -= stepToX;
                if (stepY != 0 && stepY == stepToY)
                {
                    crossedY = true;
                }
            }
            else if (ty < tx)
            {
                int stepX = unchecked(ty * dx) >> 14;
                crossedY = true;
                x += stepX;
                dx -= stepX;
                y += stepToY;
                dy -= stepToY;
                if (stepX != 0 && stepX == stepToX)
                {
                    crossedX = true;
                }
            }
            else
            {
                x += stepToX;
                y += stepToY;
                dx -= stepToX;
                dy -= stepToY;
                crossedX = crossedY = true;
            }

            bool blocked;
            if (crossedX && crossedY)
            {
                // A corner: the two tiles the line brushes past decide first, and only when both
                // are clear is the tile entered diagonally asked itself.
                int sideX = dx > 0 ? x - 1 : x + 1;
                int sideY = dy > 0 ? y - 1 : y + 1;
                blocked = grid.Blocks(x >> 16, sideY >> 16)
                    || grid.Blocks(sideX >> 16, y >> 16)
                    || grid.Blocks(x >> 16, y >> 16);
            }
            else
            {
                blocked = grid.Blocks(x >> 16, y >> 16);
            }

            if (blocked)
            {
                return false;
            }
        }
    }
}

/// <summary>The per-tile rule as the running game has it (<c>0x004511A0</c> with its scans' flags 0
/// and 1): a solid navigation byte stops sight, and so does a door, but only while the tile's
/// navigation byte carries a door owner (<c>0x004528E0</c> tests that high nibble first), which is a
/// closed, completed door, or an open Secret Door an enemy has seen
/// (<see cref="DoorState.SeenWhileOpen"/>). Any other open door and a blueprint leave floor there
/// and let sight through. A barricade, which the scans look over, never stops it. With the first flag set, as the reach test
/// sets it when a door stands on the target's tile, no door stops sight: <see cref="SolidOnly"/>
/// (door-blocking.md section 4).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/door-blocking.md")]
public sealed class WorldSight : ISightBlocker
{
    private readonly WorldState _world;
    private readonly GameDatabase _database;
    private readonly ISightBlocker _solid;
    private byte[] _doorTiles = [];
    private DoorState?[] _doorAt = [];
    private int _doorsVersion = -1;

    // A tile's cached door: none, a door, or a barricade.
    private const byte NoDoor = 0, PlainDoor = 1, Barricade = 2;

    public WorldSight(WorldSteering navigation, WorldState world, GameDatabase database)
        : this(new SolidSight(navigation), world, database)
    {
    }

    private WorldSight(ISightBlocker solid, WorldState world, GameDatabase database)
    {
        _world = world;
        _database = database;
        _solid = solid;
    }

    /// <summary>Reads current navigation solidity without rebuilding the persistent routing mesh.
    /// Used by the creature fog step after terrain work; cached sight consumers keep their existing cadence.</summary>
    public static WorldSight ForCurrentTerrain(WorldState world, GameDatabase database)
    {
        return new WorldSight(new CurrentTerrainSight(world, database), world, database);
    }

    /// <summary>The same walk with the door test switched off: only a solid tile stops it.</summary>
    public ISightBlocker SolidOnly
    {
        get
        {
            return _solid;
        }
    }

    /// <summary>Whether any door, barricades included, stands on the tile.</summary>
    public bool DoorOn(int x, int y)
    {
        Sync();
        return x >= 0 && y >= 0 && x < _world.Width && y < _world.Height && _doorTiles[(y * _world.Width) + x] != NoDoor;
    }

    public bool Blocks(int x, int y)
    {
        if (_solid.Blocks(x, y))
        {
            return true;
        }

        Sync();
        if (x < 0 || y < 0 || x >= _world.Width || y >= _world.Height)
        {
            return false;
        }

        int index = (y * _world.Width) + x;
        // What the door's tile reads as is taken live: it changes without a change of the door list.
        return _doorTiles[index] == PlainDoor && _doorAt[index] is { UnderConstruction: false, ReadsAsFloor: false };
    }

    private void Sync()
    {
        if (_doorsVersion == _world.DoorsVersion && _doorTiles.Length == _world.TileCount)
        {
            return;
        }

        if (_doorTiles.Length != _world.TileCount)
        {
            _doorTiles = new byte[_world.TileCount];
            _doorAt = new DoorState?[_world.TileCount];
        }
        else
        {
            Array.Clear(_doorTiles, 0, _doorTiles.Length);
            Array.Clear(_doorAt, 0, _doorAt.Length);
        }
        foreach (DoorState door in _world.Doors)
        {
            if (!_world.Contains(door.X, door.Y))
            {
                continue;
            }

            bool barricade = _database.Doors.TryGetValue(door.DoorId, out DoorDef? definition)
                && (definition.Flags & DoorFlags.Barricade) != 0;
            int index = (door.Y * _world.Width) + door.X;
            _doorTiles[index] = barricade ? Barricade : PlainDoor;
            _doorAt[index] = door;
        }
        _doorsVersion = _world.DoorsVersion;
    }

    private sealed class CurrentTerrainSight : ISightBlocker
    {
        private readonly WorldState _world;
        private readonly GameDatabase _database;

        public CurrentTerrainSight(WorldState world, GameDatabase database)
        {
            _world = world;
            _database = database;
        }

        public bool Blocks(int x, int y)
        {
            if (!_world.Contains(x, y))
            {
                return true;
            }

            int index = (y * _world.Width) + x;
            ref readonly TileState tile = ref _world.TileAtIndex(index);
            bool solid = _database.TerrainById(tile.TerrainId).IsSolid;
            // Preserve CaptureNavigationBytes' override order; portal centres never replace solid terrain.
            if (solid && RoomIndex.RoomAt(_world, _database, index) is { Definition.Construction: TileConstruction.DoubleQuad } room
                && AutoFurnitureRules.FloorSlotSet(_world, room).Contains(index))
            {
                solid = false;
            }
            IReadOnlyList<NavStamp> stamps = _world.NavStamps;
            for (int i = 0; i < stamps.Count; i++)
            {
                NavStamp stamp = stamps[i];
                if (stamp.Tile == index && stamp.TerrainId == tile.TerrainId)
                {
                    solid = NavBytes.IsSolid(stamp.Byte);
                }
            }
            IReadOnlyList<DoorState> doors = _world.Doors;
            for (int i = 0; i < doors.Count; i++)
            {
                DoorState door = doors[i];
                if (door.X == x && door.Y == y && !door.UnderConstruction && !door.ReadsAsFloor)
                {
                    return false;
                }
            }
            return solid;
        }
    }

    private sealed class SolidSight : ISightBlocker
    {
        private readonly WorldSteering _steering;

        public SolidSight(WorldSteering navigation)
        {
            _steering = navigation;
        }

        public bool Blocks(int x, int y)
        {
            return NavBytes.IsSolid(_steering.NavByte(x, y));
        }
    }
}
