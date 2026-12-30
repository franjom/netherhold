// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>
/// Horny's readiness voice: the block of <c>Player_UpdateFlagNotifications</c> (<c>0x004B9740</c>,
/// <c>0x004B9B25</c> to <c>0x004B9BD6</c>) that <c>Player_Tick</c> runs for every player each turn after
/// the trigger walk. Once per player (the latch, player <c>+0x76</c> bit <c>0x10000</c>), when the
/// Summon Horny spell (5) is AVAILABLE (3) and its mana cost is zero or not above the player's mana, the
/// manager is asked for group 1 of <c>SPEECH_HORNY</c> through slot <c>+0x24</c>: nonpositional, handle 0.
/// The function sits behind world option bit 2 (<c>+0x72A1</c>) and a playing player (<c>+0x19A == 0</c>),
/// the same two gates as <see cref="TimeLimitCountdown"/>. The block has no human, AI or local-player test,
/// so any playing keeper that meets the rule asks. That the local listener then hears a rival's request is
/// INFERRED: the manager's slot <c>+0x24</c> body is unread and may filter. What the record leaves unread
/// (the latch's other readers, the call at <c>0x004B9B2B</c>) is not mirrored.
/// </summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004B9740.md")]
public static class ReaperReadinessVoice
{
    /// <summary>World <c>+0xA3B7</c>, the category the world loads first (<c>0x0050A25A</c>).</summary>
    public const string Category = "SPEECH_HORNY";

    /// <summary>Group 1 of <see cref="Category"/> (the pushed event at <c>0x004B9BB9</c>, one sample).</summary>
    public const ThingSoundEvent Voice = (ThingSoundEvent)1;

    private const int AvailableState = 3;

    /// <summary>One player's pass, in its own frame before its mana is paid; the caller has tested both gates.</summary>
    internal static void Announce(SimulationContext context, PlayerId id)
    {
        WorldState world = context.World;
        // The latch is state, so it is set whether or not anything listens. The cost is read from definition 5 at the
        // time of the test (world vtable +0x110, +0x58).
        ref PlayerState player = ref world.Player(id);
        if (player.ReaperReadinessSpoken || context.Database.KeeperSpellById(ReaperRules.SpellId) is not { } spell
            || world.Availability(id, AvailabilityKind.Spell, ReaperRules.SpellId) != AvailableState
            || !CanAfford(spell.ManaCost, player.Mana))
        {
            return;
        }

        player.ReaperReadinessSpoken = true;
        ThingSoundRules.Request(context, nameof(ReaperReadinessVoice), new SoundSourceId(SoundSourceKind.Player, id.Value),
            Category, Voice, default, voiced: false, nonpositional: true);
    }

    /// <summary><c>Player_CanAffordMana</c> (<c>0x004C1740</c>): a zero cost passes, otherwise the cost must not exceed the mana.</summary>
    internal static bool CanAfford(int cost, int mana)
    {
        return cost == 0 || cost <= mana;
    }
}
