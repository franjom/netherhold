// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>
/// The flies over a corpse while the local keeper possesses a creature: the first thing
/// <c>DeadBody_Update</c> (<c>0x004B12D0</c>) asks after its carried test, before any room, Graveyard or
/// lifetime handling. While the local player's <c>+0x134</c> (the possessed creature) is non-zero, a body
/// whose handle <c>+0x12E</c> is 0 asks slot <c>+0x20</c> for event <c>0x152</c> in <c>OBJECT_FLIES</c>
/// (<c>0x006E5048</c>, set from that name by <c>0x004B1980</c>) at its position <c>+0x1A</c>, and
/// otherwise slot <c>+0x30</c> replays the handle there; the result is stored at <c>+0x12E</c>, so a
/// sample that ended is asked for again on the next update. There is no test of the carried flag, a
/// room, the fog or the body's state, and nothing stops the voice when possession ends.
/// Ours asks every turn with the body's own voice: the listener retains the voice while it plays,
/// asks again once it has ended, and moves it with the body (<c>VoiceLocator</c>).
/// </summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004B12D0.md")]
public static class CorpseFliesRules
{
    /// <summary>The category name <c>0x004B1980</c> looks up into <c>0x006E5048</c>.</summary>
    public const string Category = "OBJECT_FLIES";

    /// <summary>The flies' effect (<c>Flies Effect</c>, 52).</summary>
    public const ushort FliesEffect = 52;

    /// <summary>One turn's asks for every corpse in the world.</summary>
    internal static void Update(SimulationContext context)
    {
        WorldState world = context.World;
        PlayerId viewer = world.LocalPlayerId;
        bool buzz = !ReferenceEquals(context.Events, NullEventSink.Instance) && world.HasPlayer(viewer)
            && world.Player(viewer).PossessedCreatureId != 0;

        for (int i = 0; i < world.Creatures.Count; i++)
        {
            CreatureState body = world.Creatures[i];
            if (!CreatureDeathRules.IsCorpse(body))
            {
                continue;
            }

            AskEffect(context, body);
            if (buzz)
            {
                ThingSoundRules.Request(context, nameof(CorpseFliesRules), new SoundSourceId(SoundSourceKind.Corpse, body.Id),
                    Category, ThingSoundEvent.CorpseFlies, new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(body.PosZ)));
            }
        }
    }

    /// <summary>The settled arm's effect (<c>0x004B160D</c>-<c>0x004B1643</c>, KB 004B12D0): off water (terrain <c>+0x17B</c> bit <c>0x80</c>
    /// under the body) and when <c>(turn - 6 x thing id) &amp; 0xF</c> is 0, effect 52 at the body's position, heading 0, owner the body's
    /// owner word. It sits before the carried test, so a carried body asks too, and has no possession gate. It is reached only while the body's
    /// <c>+0x134</c> is 0 and it is not on a Prison or Combat Pit floor slot (<c>0x00454110</c>): there DK2 asks effect 329 (Sinking/rising body
    /// effect), sets <c>+0x134</c> to 1, sinks the body 0x400 a turn, at the bottom relocates it to a random tile of the room that is neither a floor
    /// nor a wall slot (<c>0x004E8430</c>, one world-stream draw) and raises it again (state 2), skipping the lifetime count all the while
    /// (<c>0x004B13CF</c>-<c>0x004B14A5</c>, <c>0x004B14E1</c>-<c>0x004B1527</c>). That sink and relocation are not modelled: ours asks no effect 52
    /// for such a body and neither sinks nor moves it. The phase uses ours' creature id where DK2 has the body's own thing id. The z is the creature's,
    /// one tile over its floor-relative height, as other creature effects.</summary>
    private static void AskEffect(SimulationContext context, CreatureState body)
    {
        if (((context.Tick.Value - (6L * body.Id)) & 0xF) != 0)
        {
            return;
        }

        WorldState world = context.World;
        if (world.Contains(body.Tile))
        {
            if ((context.Database.TerrainById(world.Tile(body.Tile).TerrainId).Flags & TerrainFlags.Water) == TerrainFlags.Water)
            {
                return;
            }

            // A body on a Prison or Combat Pit floor slot takes the sinking arm instead (0x004B14E1-0x004B1527).
            int tile = world.TileIndex(body.Tile);
            if (RoomIndex.RoomAt(world, context.Database, tile) is { } room
                && room.Definition.TypeId is RoomTypeId.Prison or RoomTypeId.CombatPit
                && AutoFurnitureRules.IsFloorSlot(world, room, tile))
            {
                return;
            }
        }

        context.RequestEffect(nameof(CorpseFliesRules), new ViewEffectRequest(new EffectId(FliesEffect), body.BodyOwnerPlayerId,
            new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(body.PosZ + FloorHeightRules.Ordinary))));
    }
}
