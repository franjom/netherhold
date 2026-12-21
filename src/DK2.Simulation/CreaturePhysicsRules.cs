// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;

namespace DK2.Simulation;

/// <summary>The persistent horizontal vector of the physical pass (<c>0x004B2030</c>, the arm DK2 runs
/// for every creature each update, between the state handler and the steering step), spent as
/// docs/research/door-push.md describes: sub-steps of a sixteenth of the vector, a wall or door body
/// reflecting and halving the component it stops, a commit that drops
/// <see cref="CreatureDef.AirFriction"/> of the horizontal vector. Gravity (<c>0x004B2069</c>-<c>0x004B20A5</c>):
/// a creature that is not flying (<c>vtable+0x88</c>) and stands above its floor gains
/// <see cref="VariableTypeId.GravityConstant"/> x 256 downward on the vertical vector, which no friction
/// damps; the commit's position setter (<c>0x004B5020</c>) clamps the height to the floor
/// (<see cref="FloorHeightRules"/>) and zeroes that vector, and every commit, a fall alone included, puts
/// the steering body back on the entity (Q795). The step back's impulse is the temporary vector, spent here
/// with the persistent one (<see cref="AddTemporaryImpulse"/>, Q947). The imp's creation fall, a party's arrival
/// and a hand drop's landing keep their own height rules.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/door-push.md")]
public static class CreaturePhysicsRules
{
    /// <summary>The navigation byte of a portal's centre hole, which the pass lets a creature leave but not enter.</summary>
    private const byte PortalHole = NavBytes.PortalHole;

    /// <summary>The vector is kept in body units, a sixteenth of a position unit: the commit writes the body's
    /// position as the entity's shifted left 4 (<c>0x004B2702</c>), and each sub-step spends a sixteenth.</summary>
    private const int BodyUnitsPerPosition = 16;

    /// <summary>A vector whose |x| + |y| is below this, but not zero, stops the creature instead of moving it
    /// (<c>0x004B25F0</c>–<c>0x004B2620</c>); in body units.</summary>
    private const int MinimumMagnitude = 128;

    /// <summary>The most sub-steps one pass splits the vector into.</summary>
    private const int MaxSubSteps = 16;

    /// <summary>One more sub-step for every quarter tile of travel the vector's length holds, in body units.</summary>
    private const int SubStepLength = Fp32.One / 4 * BodyUnitsPerPosition;

    /// <summary><see cref="VariableTypeId.GravityConstant"/> is in 256ths of the vertical vector's unit; the pass
    /// shifts it left 8 (<c>0x004B2069</c>–<c>0x004B20A5</c>).</summary>
    private const int GravityScale = 256;

    /// <summary>The position setter (<c>0x004B5020</c>) drops a creature above three tiles (absolute) to two;
    /// both are kept relative to the ordinary floor, as <see cref="CreatureState.PosZ"/> is.</summary>
    private const int CeilingHeight = (3 * Fp32.One) - FloorHeightRules.Ordinary;

    /// <inheritdoc cref="CeilingHeight"/>
    private const int AboveCeilingHeight = (2 * Fp32.One) - FloorHeightRules.Ordinary;

    /// <summary><c>0x004B1F60</c>: adds one turn's impulse to the temporary vector, which the creature's next
    /// physical pass spends with the persistent one and clears. The step back is its creature writer.</summary>
    public static void AddTemporaryImpulse(CreatureState creature, int velocityX, int velocityY)
    {
        creature.TemporaryVelocityX += velocityX;
        creature.TemporaryVelocityY += velocityY;
    }

    public static void Step(SimulationContext context, CreatureState creature)
    {
        // 0x004B20CF-0x004B20E2: the move is the persistent vector plus the temporary one, which every pass
        // clears. A reflect halves the persistent component and the summed one; the small-motion gate and the
        // friction read the persistent vector alone, so a pure impulse always commits and leaves nothing.
        int impulseX = creature.TemporaryVelocityX, impulseY = creature.TemporaryVelocityY;
        creature.TemporaryVelocityX = creature.TemporaryVelocityY = 0;
        if (!creature.TileLink.IsLinked)
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);

        bool ownsHeight = OwnsHeight(creature);
        int velocityZ = 0;
        if (ownsHeight)
        {
            int floor = creature.IsPitTransporting
                ? creature.PitTransportFloorHeight.Raw - FloorHeightRules.Ordinary
                : FloorHeightRules.RelativeAt(world, database, creature.PosX, creature.PosY);
            // Native raises a creature onto a higher floor when its position is set; ours' other position
            // writers do not ask the floor, so the pass catches it up first.
            if (!creature.IsPitTransporting && !PortalRules.IsHeroPortalArrival(creature) && creature.PosZ < floor)
            {
                SetHeight(world, database, creature, creature.PosZ);
            }

            if (creature.PosZ > floor && !WaterSpeedRules.IsFlying(definition, creature))
            {
                int gravity = unchecked((byte)database[VariableTypeId.GravityConstant]);
                creature.CreationVelocityZ -= gravity * GravityScale;
            }
            // 0x004B2740: on or below the floor the vertical vector is spent.
            if (creature.PosZ <= floor)
            {
                creature.CreationVelocityZ = 0;
            }

            velocityZ = creature.CreationVelocityZ;
        }

        int velocityX = creature.PhysicalVelocityX + impulseX, velocityY = creature.PhysicalVelocityY + impulseY;
        if (velocityX == 0 && velocityY == 0 && velocityZ == 0)
        {
            return;
        }

        WorldSteering navigation = context.Navigation;
        int startX = creature.PosX, startY = creature.PosY, z = creature.PosZ;
        byte startNav = NavByteAt(navigation, startX, startY);
        // Set while the creature is inside a door body already: it may stay in one, but not enter another.
        bool insideDoor = DoorRules.BlocksAt(context, startX, startY, z, out _);

        int steps = SubStepCount(velocityX, velocityY, velocityZ);
        int baseX = startX, baseY = startY, lastX = startX, lastY = startY, baseZ = z, lastZ = z;
        int step = 1;
        do
        {
            int deltaX = SubStepOffset(velocityX, step, steps), deltaY = SubStepOffset(velocityY, step, steps);
            int nextX = baseX + deltaX, nextY = baseY + deltaY;
            int nextZ = baseZ + SubStepOffset(velocityZ, step, steps);
            bool blocked = Blocked(context, navigation, startNav, nextX, nextY, nextZ, ref insideDoor);
            if (!blocked)
            {
                lastX = nextX;
                lastY = nextY;
                lastZ = nextZ;
                step++;
                continue;
            }

            // The reflect arm (the creature's vtable +0x60 answers 1, +0x84 answers 0): a move along y alone
            // from where it stands decides which component turns back, half as strong.
            int testY = startY + deltaY;
            if (!PositionAllows(world, navigation, startX, testY)
                || (!insideDoor && DoorRules.BlocksAt(context, startX, testY, z, out _)))
            {
                creature.PhysicalVelocityY = -(creature.PhysicalVelocityY / 2);
                velocityY = -(velocityY / 2);
            }
            else
            {
                creature.PhysicalVelocityX = -(creature.PhysicalVelocityX / 2);
                velocityX = -(velocityX / 2);
            }

            baseX = lastX;
            baseY = lastY;
            baseZ = lastZ;
            steps -= step;
            step = 1;
        }
        while (step <= steps);

        int magnitude = Math.Abs(creature.PhysicalVelocityY) + Math.Abs(creature.PhysicalVelocityX);
        bool moves = (magnitude == 0 || magnitude >= MinimumMagnitude)
            && CommitAllowed(navigation, definition, creature, startNav, lastX, lastY);
        if (!moves)
        {
            creature.PhysicalVelocityX = creature.PhysicalVelocityY = 0;
            return;
        }

        creature.PosX = lastX;
        creature.PosY = lastY;
        if (ownsHeight)
        {
            // 0x004B267C: a sixteenth that truncates to no change moves the height by the whole vector.
            if (lastZ == z)
            {
                lastZ = z + velocityZ;
            }

            SetHeight(world, database, creature, lastZ);
        }
        int kept = KeptAfterFriction(definition);
        creature.PhysicalVelocityX = creature.PhysicalVelocityX * kept / Fp32.One;
        creature.PhysicalVelocityY = creature.PhysicalVelocityY * kept / Fp32.One;
        // The pass writes the body's position from the entity's (+0x1A8/+0x1AC, 0x004B2702).
        WorldSteering.SyncBody(creature);
    }

    /// <summary>One sub-step per <see cref="SubStepLength"/> of the vector's length, plus one, at most
    /// <see cref="MaxSubSteps"/>. The length is read unsigned (<c>SHR</c> at <c>0x004B211F</c>).</summary>
    internal static int SubStepCount(int velocityX, int velocityY, int velocityZ)
    {
        uint length = (uint)IntegerMath.Length(velocityX, velocityY, velocityZ);
        return (int)Math.Min(MaxSubSteps, (length / SubStepLength) + 1);
    }

    /// <summary>Where sub-step <paramref name="step"/> of <paramref name="steps"/> lies along one component,
    /// in position units: <c>(i · v / n) / 16</c>, each division rounded toward zero.</summary>
    private static int SubStepOffset(int velocity, int step, int steps)
    {
        return (int)((long)step * velocity / steps) / BodyUnitsPerPosition;
    }

    /// <summary>The share of the horizontal vector a commit keeps, out of <see cref="Fp32.One"/>: one less the
    /// definition's <see cref="CreatureDef.AirFriction"/>, or half when the friction is above one.</summary>
    private static int KeptAfterFriction(CreatureDef definition)
    {
        int kept = Fp32.One - (ushort)definition.AirFriction;
        return kept < 0 ? Fp32.One / 2 : kept;
    }

    private static byte NavByteAt(WorldSteering navigation, int x, int y)
    {
        TilePos tile = CreatureState.TileOf(x, y);
        return navigation.NavByte(tile.X, tile.Y);
    }

    /// <summary>The height half of the position setter (<c>0x004B5020</c>): below the floor it is raised to
    /// it and the vertical vector is zeroed; above <see cref="CeilingHeight"/> it drops to
    /// <see cref="AboveCeilingHeight"/>.</summary>
    internal static void SetHeight(WorldState world, GameDatabase database, CreatureState creature, int z)
    {
        int floor = FloorHeightRules.RelativeAt(world, database, creature.PosX, creature.PosY);
        if (creature.IsPitTransporting)
        {
            creature.PitTransportFloorHeight = new Fp32(floor + FloorHeightRules.Ordinary);
        }

        if (z < floor)
        {
            z = floor;
            creature.CreationVelocityZ = 0;
        }
        else if (z > CeilingHeight)
        {
            z = AboveCeilingHeight;
        }
        creature.PosZ = z;
    }

    /// <summary>Whether the generic height rules own this creature's height: not while the imp's creation
    /// fall, a party's arrival, a hand drop's landing, the hand or possession move it by their own rules; nor a body's sink and rise
    /// (<see cref="CorpseSinkRules"/>), whose z leaves the floor.</summary>
    public static bool OwnsHeight(CreatureState creature)
    {
        return creature.BodySinkState == 0 && !creature.ArrivalHeightActive && !creature.LandingPending && !creature.InHand && !creature.Possessed
        && creature.Dk2StateId != ImpCreationRules.FallingState;
    }

    /// <summary>One sub-step's stop test (<c>0x004B2150</c>–<c>0x004B2340</c>): off the map, a creature not
    /// standing in a portal hole stepping into one, terrain with the Solid flag, or a door body entered
    /// from outside; a barricade's body never stops it here (the walk's solid test does). The door test
    /// takes the sub-step's point, its height included (<c>0x004B2250</c>-<c>0x004B231D</c>).</summary>
    private static bool Blocked(
        SimulationContext context, WorldSteering navigation, byte startNav, int x, int y, int z, ref bool insideDoor)
    {
        WorldState world = context.World;
        TilePos tile = CreatureState.TileOf(x, y);
        if (!world.Contains(tile))
        {
            return true;
        }

        if (startNav != PortalHole && navigation.NavByte(tile.X, tile.Y) == PortalHole)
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
            && ((definition.Flags & DoorFlags.Barricade) == DoorFlags.Barricade))
        {
            return false;
        }

        return !insideDoor || solid;
    }

    /// <summary>The thing-position test <c>0x004B35C0</c>: on the map and not Solid in the navigation grid.</summary>
    internal static bool PositionAllows(WorldState world, WorldSteering navigation, int x, int y)
    {
        TilePos tile = CreatureState.TileOf(x, y);
        return world.Contains(tile) && !NavBytes.IsSolid(navigation.NavByte(tile.X, tile.Y));
    }

    /// <summary>The commit's last gate (<c>0x004B263D</c>, <c>0x004B265C</c>): the creature may step from its own
    /// tile to its own, or to the tile it ends on (<c>0x0048EBF0</c>, with option bits 1 and 2 clear and respect-doors
    /// from the creature's last route word). A creature that cannot even stay where it stands, inside a
    /// locked own door, is moved regardless.</summary>
    internal static bool CommitAllowed(WorldSteering navigation, CreatureDef definition, CreatureState creature, int x, int y)
    {
        return CommitAllowed(navigation, definition, creature, NavByteAt(navigation, creature.PosX, creature.PosY), x, y);
    }

    private static bool CommitAllowed(
        WorldSteering navigation, CreatureDef definition, CreatureState creature, byte startNav, int x, int y)
    {
        // Not DK2's: no flight across a live Heart's keep-out disk either (ADR-0830).
        if (!navigation.CanMove(new Fixed16Vector(creature.PosX << 4, creature.PosY << 4), new Fixed16Vector(x << 4, y << 4)))
        {
            return false;
        }

        bool flies = WaterSpeedRules.IsFlying(definition, creature);
        MoverProfile profile = WorldSteering.ProfileOf(definition, creature.OwnerPlayerId, creature.RouteOptions & MoveOptions.Loose);
        if (flies)
        {
            profile = profile with { CanWalkOnWater = true, CanWalkOnLava = true };
        }

        if (MeshRouter.TransitionCost(startNav, startNav, profile) == 0)
        {
            return true;
        }

        return MeshRouter.TransitionCost(NavByteAt(navigation, x, y), startNav, profile) != 0;
    }
}
