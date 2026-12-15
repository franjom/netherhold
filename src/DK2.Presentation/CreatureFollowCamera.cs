// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Combat;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;

namespace DK2.Presentation;

/// <summary>How the ordinary camera turns while it follows a creature (camera <c>+0xE02</c>, the arm
/// <c>0x0044CAF5</c>–<c>0x0044CD9F</c> of <c>Camera_Update</c>): the finale's Reaper and a queried creature. DK2 keeps
/// a viewpoint (<c>+0xE04</c>) and turns to look from it toward the creature. The viewpoint stays, however far the
/// creature goes, while no solid tile hides it; then the farthest tile in sight within three replaces it. The caller
/// moves the focus. The first viewpoint is taken to be (0, 0); DK2's starting value is not read.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/classic-camera.md")]
public sealed class CreatureFollowCamera
{
    private const int ViewpointRadius = 3;
    private const int MaximumTurn = 0x20;
    private const int LongestElapsedMilliseconds = 1000;

    private WorldState? _world;
    private WorldSight? _sight;
    private WorldSteering? _navigation;
    private int _viewX, _viewY;
    private long _frameTicks;

    /// <summary>The viewpoint, in position units.</summary>
    internal (int X, int Y) Viewpoint
    {
        get
        {
            return (_viewX, _viewY);
        }
    }

    /// <summary>One host frame. DK2 turns once a drawn frame with no elapsed-time factor; ours once per
    /// <see cref="ClassicCameraControls.NativeFramePeriod"/> (ADR-0828), so the turn does not follow the host's frame
    /// rate. Returns whether the heading changed.</summary>
    public bool Advance(ClassicCamera camera, WorldState world, GameDatabase database, CreatureState creature, TimeSpan elapsed)
    {
        if (_world != world)
        {
            _world = world;
            _navigation = new WorldSteering(database, world);
            _sight = new WorldSight(_navigation, world, database);
        }

        long longest = LongestElapsedMilliseconds * TimeSpan.TicksPerMillisecond;
        _frameTicks += Math.Clamp(elapsed.Ticks, 0, longest);
        if (_frameTicks < ClassicCameraControls.NativeFramePeriod.Ticks)
        {
            return false;
        }

        _navigation!.Refresh(); // its own copy, so the simulation's mesh is not touched
        int before = camera.Yaw.Value;
        for (; _frameTicks >= ClassicCameraControls.NativeFramePeriod.Ticks; _frameTicks -= ClassicCameraControls.NativeFramePeriod.Ticks)
        {
            Step(camera, creature);
        }

        return camera.Yaw.Value != before;
    }

    private void Step(ClassicCamera camera, CreatureState creature)
    {
        int x = creature.PosX, y = creature.PosY;
        if ((_viewX == x && _viewY == y) || !LineOfSight.Clear(_sight!.SolidOnly, x, y, _viewX, _viewY))
        {
            (_viewX, _viewY) = FarthestInSight(x, y);
        }

        if (_viewX == x && _viewY == y)
        {
            camera.Face(new Dk2Angle(Bearing.HalfTurn)); // 0x0044CD71: nowhere to look from
            return;
        }

        int yaw = camera.Yaw.Value & Bearing.Mask;
        int gap = (Bearing.Of(x - _viewX, y - _viewY) & Bearing.Mask) - yaw;
        if (gap >= Bearing.HalfTurn)
        {
            gap -= Bearing.Turn;
        }
        else if (gap < -Bearing.HalfTurn)
        {
            gap += Bearing.Turn;
        }

        int turn = Math.Clamp(gap / 8, -MaximumTurn, MaximumTurn);
        camera.Face(new Dk2Angle((ushort)((yaw + turn) & Bearing.Mask)));
    }

    /// <summary><c>0x00452710</c> with a radius of 3: the tile centre farthest from the point's tile, on the map, not
    /// solid and in sight with closed doors blocking; the first found wins a tie, from the high corner down, y then x.
    /// The point itself when there is none.</summary>
    private (int X, int Y) FarthestInSight(int x, int y)
    {
        int tileX = x >> 12, tileY = y >> 12, farthest = 0;
        (int X, int Y) best = (x, y);
        for (int dy = ViewpointRadius; dy >= -ViewpointRadius; dy--)
        {
            for (int dx = ViewpointRadius; dx >= -ViewpointRadius; dx--)
            {
                int distance = (dx * dx) + (dy * dy);
                int atX = CreatureState.CentreOf(tileX + dx), atY = CreatureState.CentreOf(tileY + dy);
                if (distance <= farthest || !_world!.Contains(tileX + dx, tileY + dy)
                    || _sight!.SolidOnly.Blocks(tileX + dx, tileY + dy) || !LineOfSight.Clear(_sight, x, y, atX, atY))
                {
                    continue;
                }

                farthest = distance;
                best = (atX, atY);
            }
        }

        return best;
    }
}
