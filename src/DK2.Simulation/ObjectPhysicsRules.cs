// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The physical pass (<c>0x004B2030</c>) for an object, which <c>Object_Update</c> runs after the object's
/// process every update (<c>0x0049BD67</c>): the persistent vector moves the object a sixteenth of itself in
/// sub-steps, a sub-step into Solid terrain or into a closed door's body is reflected and halved, a small remainder
/// stops it, and each commit keeps (<c>0x1000</c> - air friction) / <c>0x1000</c> of the horizontal vector.
/// A slap is the writer of that vector for an ordinary object (<see cref="ObjectSlapRules"/>, Q949); an Egg keeps its
/// own pass (<see cref="EggLaunchRules"/>).</summary>
/// <remarks>Gravity (an object with mass above its floor, <c>0x004B7230</c>, <c>0x004B2069</c>) is built for the Bat,
/// made in the air, and the Rat, and for no other: ours keeps no height for most objects, and nothing but an Egg writes an object's
/// vertical vector, so the floor's vertical response (<c>0x0049CD70</c>) is not built. The temporary vector has no object writer here.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/object-drawing.md#8-furniture-eggs-and-chickens")]
public static class ObjectPhysicsRules
{
    /// <summary>The vector is in body units, a sixteenth of a position unit, as a creature's.</summary>
    private const int BodyUnitsPerPosition = 16;

    /// <summary>A horizontal vector whose |x| + |y| is below this, but not zero, is dropped with no move (<c>0x004B2617</c>).</summary>
    private const int MinimumMagnitude = 0x80;

    /// <summary>The position setter (<c>0x004B5020</c>) drops an object above three tiles to two (absolute heights).</summary>
    private const int CeilingHeight = 3 * Fp32.One;

    /// <inheritdoc cref="CeilingHeight"/>
    private const int AboveCeilingHeight = 2 * Fp32.One;

    /// <summary>Whether this pass moves the object: not an Egg, whose pass is its own, and not one in a hand or arms.</summary>
    public static bool Applies(ObjectState thing)
    {
        return thing.ObjectTypeId != HatcheryRules.EggObjectId && !thing.InHand && thing.CarriedByCreatureId < 0;
    }

    public static void Step(SimulationContext context, ObjectState thing)
    {
        if (thing.ObjectTypeId is RatRules.RatObjectId or BatRules.BatObjectId
            && thing.PosZ > FloorHeightRules.At(context.World, context.Database, thing.PosX, thing.PosY))
        {
            thing.PhysicalVelocityZ -= context.Database[VariableTypeId.GravityConstant] * 0x100;
        }

        int velocityX = thing.PhysicalVelocityX, velocityY = thing.PhysicalVelocityY, velocityZ = thing.PhysicalVelocityZ;
        if ((velocityX | velocityY | velocityZ) == 0)
        {
            return;
        }

        WorldState world = context.World;
        context.Navigation.Refresh();   // the reflect's position test reads the navigation grid
        if (thing.PosX == 0 && thing.PosY == 0)
        {
            // Ours keeps no point for most objects and draws them on their tile's centre (Q755); DK2's is there too.
            TilePos home = world.TilePosition(thing.TileIndex);
            thing.PosX = CreatureState.CentreOf(home.X);
            thing.PosY = CreatureState.CentreOf(home.Y);
        }

        int startX = thing.PosX, startY = thing.PosY, z = thing.PosZ;
        // 0x004B219A: an object already inside a door body may stay in one, but not enter another.
        bool insideDoor = DoorRules.BlocksAt(context, startX, startY, z, out _);
        int steps = CreaturePhysicsRules.SubStepCount(velocityX, velocityY, velocityZ);
        int baseX = startX, baseY = startY, baseZ = z, lastX = startX, lastY = startY, lastZ = z;
        int step = 1;
        while (step <= steps)
        {
            int deltaX = SubStepOffset(velocityX, step, steps), deltaY = SubStepOffset(velocityY, step, steps);
            int nextX = baseX + deltaX, nextY = baseY + deltaY, nextZ = baseZ + SubStepOffset(velocityZ, step, steps);
            if (!Blocked(context, nextX, nextY, nextZ, ref insideDoor))
            {
                (lastX, lastY, lastZ) = (nextX, nextY, nextZ);
                step++;
                continue;
            }

            // An ordinary object's +0x84 (0x0049CD00) breaks only an Egg; its +0x60 answers 1, the reflect arm: a move
            // along y alone from where it stands decides which component turns back, half as strong.
            int testY = startY + deltaY;
            if (!CreaturePhysicsRules.PositionAllows(world, context.Navigation, startX, testY)
                || (!insideDoor && DoorRules.BlocksAt(context, startX, testY, z, out _)))
            {
                thing.PhysicalVelocityY = -(thing.PhysicalVelocityY / 2);
                velocityY = -(velocityY / 2);
            }
            else
            {
                thing.PhysicalVelocityX = -(thing.PhysicalVelocityX / 2);
                velocityX = -(velocityX / 2);
            }

            (baseX, baseY, baseZ) = (lastX, lastY, lastZ);
            steps -= step;
            step = 1;
        }

        int magnitude = Math.Abs(thing.PhysicalVelocityX) + Math.Abs(thing.PhysicalVelocityY);
        if (magnitude != 0 && magnitude < MinimumMagnitude)
        {
            thing.PhysicalVelocityX = thing.PhysicalVelocityY = 0;
            return;
        }

        // 0x004B267C: a sixteenth that truncates to no change moves the height by the whole vector.
        if (lastZ == z)
        {
            lastZ = z + velocityZ;
        }

        Commit(context, thing, lastX, lastY, lastZ);
        int kept = Fp32.One - (ushort)(context.Database.ObjectById(thing.ObjectTypeId)?.AirFriction.Raw ?? 0);
        if (kept < 0)
        {
            kept = Fp32.One / 2;
        }

        thing.PhysicalVelocityX = thing.PhysicalVelocityX * kept / Fp32.One;
        thing.PhysicalVelocityY = thing.PhysicalVelocityY * kept / Fp32.One;
    }

    /// <summary>Where sub-step <paramref name="step"/> of <paramref name="steps"/> lies along one component, in position
    /// units: <c>(i · v / n) / 16</c>, each division rounded toward zero.</summary>
    private static int SubStepOffset(int velocity, int step, int steps)
    {
        return (int)((long)step * velocity / steps) / BodyUnitsPerPosition;
    }

    /// <summary>An object's sub-step test (<c>0x004B2150</c>-<c>0x004B2340</c>, class 1): off the map, terrain with the
    /// Solid flag, or a closed door's body entered from outside; a barricade's body never stops it. The portal-hole test
    /// is a creature's alone.</summary>
    private static bool Blocked(SimulationContext context, int x, int y, int z, ref bool insideDoor)
    {
        WorldState world = context.World;
        TilePos tile = CreatureState.TileOf(x, y);
        if (x < 0 || y < 0 || !world.Contains(tile))
        {
            return true;
        }

        bool solid = context.Database.TerrainById(world.Tile(tile).TerrainId).IsSolid;
        if (!DoorRules.BlocksAt(context, x, y, z, out DoorState? door))
        {
            insideDoor = false;
            return solid;
        }

        if (context.Database.Doors.TryGetValue(door!.DoorId, out DoorDef? definition)
            && (definition.Flags & DoorFlags.Barricade) == DoorFlags.Barricade)
        {
            return false;
        }

        return !insideDoor || solid;
    }

    /// <summary>The position setter (<c>0x004B5020</c>) for an object: the point, its tile, and a height raised to the
    /// floor (the vertical vector then spent) or dropped from above the ceiling.</summary>
    private static void Commit(SimulationContext context, ObjectState thing, int x, int y, int z)
    {
        WorldState world = context.World;
        thing.PosX = x;
        thing.PosY = y;
        TilePos tile = CreatureState.TileOf(x, y);
        thing.TileIndex = world.TileIndex(tile);
        int floor = FloorHeightRules.At(world, context.Database, x, y);
        if (z < floor)
        {
            z = floor;
            thing.PhysicalVelocityZ = 0;
        }
        else if (z > CeilingHeight)
        {
            z = AboveCeilingHeight;
        }

        thing.PosZ = z;
    }
}
