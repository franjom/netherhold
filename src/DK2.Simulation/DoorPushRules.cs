// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;

namespace DK2.Simulation;

/// <summary>A closed, completed door pushes the creatures on its tile off it (door update
/// <c>0x004A55F0</c>, step 4, docs/research/door-push.md). A barricade reaches this step too: its
/// early return is after it. The push is not a move: it adds a vector to each creature's persistent
/// velocity (<c>0x004B1F20</c>), which <see cref="CreaturePhysicsRules"/> spends.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/door-push.md")]
public static class DoorPushRules
{
    /// <summary>The length of the push added each turn, <c>0x80</c> (<c>0x004A590A</c>).</summary>
    public const int PushLength = 0x80;

    /// <summary>The door's four neighbours in DK2's table <c>0x006BC350</c>: north, east, south, west.</summary>
    private static readonly (int X, int Y)[] Neighbours = [(0, -1), (1, 0), (0, 1), (-1, 0)];

    /// <summary>The door update's step 4: for each creature on the tile of a closed, built door, add
    /// <see cref="PushLength"/> along the direction from the push point to the creature. Every creature
    /// is pushed, whoever owns it, in any state.</summary>
    public static void PushCreaturesOff(SimulationContext context, DoorState door)
    {
        if (door.UnderConstruction || door.Open)
        {
            return;
        }

        WorldState world = context.World;
        WorldSteering navigation = context.Navigation;

        // A neighbour is open when it is not Solid in the navigation grid (world slot +0x208) and the
        // door test at its centre (0x004529A0, height 0) does not stop a creature there.
        Span<bool> open = stackalloc bool[4];
        for (int i = 0; i < 4; i++)
        {
            int nx = door.X + Neighbours[i].X, ny = door.Y + Neighbours[i].Y;
            open[i] = !NavBytes.IsSolid(navigation.NavByte(nx, ny))
                && !DoorRules.BlocksAt(context, CreatureState.CentreOf(nx), CreatureState.CentreOf(ny), 0, out _);
        }

        // The point the creatures are pushed away from: the tile's centre, moved half a tile toward every
        // closed side (0x004A5821-0x004A5864).
        int pointX = CreatureState.CentreOf(door.X), pointY = CreatureState.CentreOf(door.Y);
        if (!open[0])
        {
            pointY -= 0x800;
        }

        if (!open[1])
        {
            pointX += 0x800;
        }

        if (!open[2])
        {
            pointY += 0x800;
        }

        if (!open[3])
        {
            pointX -= 0x800;
        }

        bool onlyAlongX = !open[0] && !open[2];
        bool onlyAlongY = !open[1] && !open[3];

        int tileIndex = (door.Y * world.Width) + door.X;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.TileLink.TileIndex != tileIndex)
            {
                continue;
            }

            int dx = creature.PosX - pointX, dy = creature.PosY - pointY;
            if (onlyAlongX)
            {
                dy = 0; // walls north and south: the push runs along the passage
            }

            if (onlyAlongY)
            {
                dx = 0;
            }

            int length = IntegerMath.SquareRoot(unchecked((uint)((dx * dx) + (dy * dy))));
            if (length != 0)
            {
                dx = (dx << 7) / length;
                dy = (dy << 7) / length;
            }
            else
            {
                // On the point itself: along its own heading (the sine tables, as the flee step back).
                dx = (int)(((long)PushLength * TrapRules.Sine(creature.Heading)) >> 16);
                dy = -(int)(((long)PushLength * TrapRules.Cosine(creature.Heading)) >> 16);
                (dx, dy) = TowardAnOpenSide(open, dx, dy);
            }

            creature.PhysicalVelocityX += dx;
            creature.PhysicalVelocityY += dy;
        }
    }

    /// <summary>The speed of the locked door's shove, <c>0x2000</c> (<c>0x004A5E11</c>): a sixteenth of it, an eighth of a
    /// tile, a turn through the physical pass.</summary>
    public const int ShoveSpeed = 0x2000;

    /// <summary>The door update's lock mode 3 arm (<c>0x004A5D69</c>-<c>0x004A5E78</c>, after the death return): with the lock-pick
    /// countdown at 0, a built door that is not a barricade writes every creature on its tile that is not dying a
    /// persistent velocity of <see cref="ShoveSpeed"/> along the passage, toward the half of the tile it stands in, and
    /// zeroes its vertical one. The write replaces the vector, so step 4's push this turn is overwritten and nothing
    /// builds up over the turns the creature stays.</summary>
    /// <remarks>The heading is <c>0x600</c> (west) or <c>0x200</c> (east) across an east-west passage, by whether the
    /// x fraction is at most <c>0x800</c>; <c>0</c> (north) or <c>0x400</c> (south) across a north-south one, by y.
    /// DK2 tests the dying flag <c>+0x3E6</c> bit 21; ours is <see cref="CreatureDeathRules.IsDown"/>, as
    /// <see cref="Systems.DoorSystem.Eligible"/>'s is. A body has no state here; in DK2 it is not class 0.</remarks>
    public static void ShoveOffLocked(SimulationContext context, DoorState door, DoorDef definition)
    {
        if (door.LockMode != 3 || door.LockPickTicks != 0 || door.UnderConstruction
            || (definition.Flags & DoorFlags.Barricade) == DoorFlags.Barricade || DoorRules.IsDead(door))
        {
            return;
        }

        WorldState world = context.World;
        int tileIndex = (door.Y * world.Width) + door.X;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.TileLink.TileIndex != tileIndex || !CreatureStateMachine.HasState(creature)
                || CreatureDeathRules.IsDown(creature))
            {
                continue;
            }

            int heading = door.Orientation == 0
                ? ((creature.PosX & 0xFFF) <= 0x800 ? 0x600 : 0x200)
                : ((creature.PosY & 0xFFF) <= 0x800 ? 0 : 0x400);
            creature.PhysicalVelocityX = (int)(((long)ShoveSpeed * TrapRules.Sine(heading)) >> 16);
            creature.PhysicalVelocityY = -(int)(((long)ShoveSpeed * TrapRules.Cosine(heading)) >> 16);
            creature.CreationVelocityZ = 0;
        }
    }

    /// <summary>A deviation from <c>0x004A55F0</c> (ADR-0682, docs/research/door-push.md section 4): DK2 pushes
    /// a creature whose length from the push point is 0 (the point itself, or in a passage the whole centre
    /// line across it) along its heading whatever stands that way, and nothing in the pass
    /// frees one that is pushed into a wall. Ours keeps the heading unless it mainly faces a shut side
    /// and another side is open; then the push goes the other way, to the open side nearest the heading
    /// (ties in table order). With every side shut the heading stands.</summary>
    private static (int X, int Y) TowardAnOpenSide(ReadOnlySpan<bool> open, int dx, int dy)
    {
        int facing = Math.Abs(dx) >= Math.Abs(dy) ? (dx > 0 ? 1 : 3) : (dy > 0 ? 2 : 0);
        if (open[facing])
        {
            return (dx, dy);
        }

        int best = -1, bestDot = int.MinValue;
        for (int side = 0; side < 4; side++)
        {
            if (!open[side])
            {
                continue;
            }

            int dot = (dx * Neighbours[side].X) + (dy * Neighbours[side].Y);
            if (dot > bestDot)
            {
                best = side;
                bestDot = dot;
            }
        }

        return best < 0 ? (dx, dy) : (Neighbours[best].X * PushLength, Neighbours[best].Y * PushLength);
    }
}
