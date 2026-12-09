// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>
/// The sink and rise of a dead body on a Prison or Combat Pit floor slot: the <c>+0x134</c> arms of <c>DeadBody_Update</c>
/// (<c>0x004B12D0</c>, <c>0x004B13CF</c>-<c>0x004B1527</c>), all returning before the flies and the lifetime count. State 0 on such a cell
/// asks effect <c>0x149</c> and starts state 1; state 1 lowers z 0x400 a turn and, when that would go negative, sets state 2 and z 0 and
/// (still on such a cell) moves the body to a <c>0x004E8430</c> tile at sub-tile (0x400, 0x400), heading 0x300, asking again; state 2
/// raises z 0x400 a turn to 0x1000 and clears the state. DK2's z is absolute, 0x1000 at the ordinary floor, so it is
/// <c>PosZ + 0x1000</c> here; a carried body's z is its carrier's (<c>0x0048B5F0</c> copies the whole point). An imp's selection never
/// tests <c>+0x134</c> (<c>0x0046D3C0</c>, <c>0x0046CF40</c>), so a sinking body can be picked up. Ours runs in the thing pass between the
/// action points (list 5) and the effect generators (7), walking the body list (6) newest first like the creature list.
/// </summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004B12D0.md")]
public static class CorpseSinkRules
{
    /// <summary>The sinking and rising body effect (<c>Sinking/ rising body effect</c>, 329).</summary>
    public const ushort SinkEffect = 0x149;

    /// <summary>The step of a turn in z (<c>0x004B13DC</c>, <c>0x004B14AE</c>).</summary>
    public const int Step = 0x400;

    /// <summary>The heading the relocation gives the body (<c>0x004B145B</c>, <c>0x004B1461</c>).</summary>
    public const int RelocatedHeading = 0x300;

    private const int Rising = 2;
    private const int Sinking = 1;

    /// <summary>One turn of one body's sink arm. True when the arm took the update, which then returns before the flies and the lifetime
    /// count; false when the body is not in the arm and DK2 goes on to its settled arm.</summary>
    internal static bool Update(SimulationContext context, CreatureState body)
    {
        WorldState world = context.World;
        CreatureState? carrier = body.CarriedByCreatureId >= 0 ? world.CreatureById(body.CarriedByCreatureId) : null;
        int z = (carrier?.PosZ ?? body.PosZ) + FloorHeightRules.Ordinary;

        switch (body.BodySinkState)
        {
            case Sinking:
                z -= Step;
                if (z >= 0)
                {
                    Store(body, z);
                    break;
                }

                body.BodySinkState = Rising;
                Store(body, 0);
                if (FloorSlotRoom(context, body) is { } slotRoom
                    && RoomWalkRules.RoomPoint(world, context.Database, slotRoom, context.Rng) is int tile)
                {
                    Relocate(context, body, world.TilePosition(tile));
                }

                break;
            case Rising:
                z += Step;
                if (z > FloorHeightRules.Ordinary)
                {
                    z = FloorHeightRules.Ordinary;
                    body.BodySinkState = 0;
                }

                Store(body, z);
                break;
            default:
                if (FloorSlotRoom(context, body) is null)
                {
                    return false;
                }

                Request(context, body, z, body.Heading);
                body.BodySinkState = Sinking;
                break;
        }

        // The arm returns before the lifetime count (0x004B16C0).
        if (body.BodyLifetimeTurnsSkipped < SimulationTiming.TicksPerSecond)
        {
            body.BodyLifetimeTurnsSkipped++;
        }

        context.CorpseSinkTurnThisTick.Add(body);
        return true;
    }

    /// <summary>The Prison or Combat Pit whose floor slot the body's cell is (<c>0x004B14E5</c>-<c>0x004B14F9</c>); null for any other cell.</summary>
    private static RoomInstance? FloorSlotRoom(SimulationContext context, CreatureState body)
    {
        WorldState world = context.World;
        if (!world.Contains(body.Tile))
        {
            return null;
        }

        // 0x00454110 takes the interior cell of either type (its default arm), the set RoomInstance.IsInterior holds.
        int tile = world.TileIndex(body.Tile);
        return RoomIndex.RoomAt(world, context.Database, tile) is { } room
            && room.Definition.TypeId is RoomTypeId.Prison or RoomTypeId.CombatPit
            && room.IsInterior(tile)
            ? room
            : null;
    }

    /// <summary>The raw setter (<c>0x004B5570</c>): the height as given, the body relinked by the position's setters.</summary>
    private static void Store(CreatureState body, int z)
    {
        body.PosZ = z - FloorHeightRules.Ordinary;
    }

    private static void Relocate(SimulationContext context, CreatureState body, TilePos tile)
    {
        body.PosX = body.LastPosX = (tile.X << 12) + 0x400;
        body.PosY = body.LastPosY = (tile.Y << 12) + 0x400;
        body.LastPosZ = body.PosZ;
        body.Heading = RelocatedHeading;
        Request(context, body, 0, RelocatedHeading);
    }

    private static void Request(SimulationContext context, CreatureState body, int z, int heading)
    {
        context.RequestEffect(nameof(CorpseSinkRules), new ViewEffectRequest(new EffectId(SinkEffect), body.BodyOwnerPlayerId,
            new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(z)), new Dk2Angle((ushort)heading)));
    }
}
