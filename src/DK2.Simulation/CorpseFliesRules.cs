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

    /// <summary>One turn's asks for every corpse in the world.</summary>
    internal static void Update(SimulationContext context)
    {
        WorldState world = context.World;
        PlayerId viewer = world.LocalPlayerId;
        if (ReferenceEquals(context.Events, NullEventSink.Instance) || !world.HasPlayer(viewer)
            || world.Player(viewer).PossessedCreatureId == 0)
        {
            return;
        }

        for (int i = 0; i < world.Creatures.Count; i++)
        {
            CreatureState body = world.Creatures[i];
            if (CreatureDeathRules.IsCorpse(body))
            {
                ThingSoundRules.Request(context, nameof(CorpseFliesRules), new SoundSourceId(SoundSourceKind.Corpse, body.Id),
                    Category, ThingSoundEvent.CorpseFlies, new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(body.PosZ)));
            }
        }
    }
}
