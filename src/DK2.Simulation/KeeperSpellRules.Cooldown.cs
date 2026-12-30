// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

public static partial class KeeperSpellRules
{
    private static int FindSpellEntry(PlayerState player, byte spellId)
    {
        for (int i = 0; i < player.Availabilities.Count; i++)
        {
            AvailabilityState entry = player.Availabilities[i];
            if (entry.Kind == AvailabilityKind.Spell && entry.TypeId == spellId)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>The loaded spell cooldown, in simulation ticks, from its raw fixed-point seconds.</summary>
    public static long CooldownTicks(int cooldownRaw)
    {
        return (uint)unchecked(cooldownRaw * SimulationTiming.OriginalTicksPerGameSecond) >> 12;
    }

    /// <summary>0x004BE390: zero means never cast; other stamps store DK2's turn (tick + 1).
    /// Equality with the cooldown duration is ready.</summary>
    public static long CooldownRemaining(AvailabilityState entry, KeeperSpellDef spell, GameTick tick)
    {
        if (entry.LastCastTick == 0)
        {
            return 0;
        }
        int elapsedTicks = CooldownElapsedTicks(entry.LastCastTick, tick);
        return Math.Max(0, CooldownTicks(spell.CooldownRaw) - elapsedTicks);
    }

    /// <summary>The native SUB wraps before its signed comparison, including when the game-turn clock wraps after 2^32 turns.</summary>
    public static int CooldownElapsedTicks(long lastCastTurn, GameTick tick)
    {
        return unchecked((int)(ManaRemovalLifecycle.Turn(tick) - (uint)lastCastTurn));
    }

    /// <summary>The keeper frame's walk over its spells (<c>0x004BB592</c>-<c>0x004BB609</c>): while the keeper cannot pay a cast
    /// spell's own price (record <c>+0x58</c>, never Create Imp's scaled one), its cast stamp moves on with the turn, so the recharge stands still.</summary>
    public static void HoldUnaffordableRecharges(GameDatabase database, in PlayerState player, uint turn)
    {
        for (int i = 0; i < player.Availabilities.Count; i++)
        {
            AvailabilityState entry = player.Availabilities[i];
            if (entry.Kind != AvailabilityKind.Spell || entry.LastCastTick == 0
                || database.KeeperSpellById(entry.TypeId) is not { } spell)
            {
                continue;
            }

            long cast = ReaperReadinessVoice.CanAfford(spell.ManaCost, player.Mana)
                ? entry.LastCastTick
                : unchecked((uint)entry.LastCastTick + (turn - (uint)entry.LastCheckedTick));
            player.Availabilities[i] = entry with { LastCastTick = cast, LastCheckedTick = turn };
        }
    }

    private static AvailabilityState StampCast(AvailabilityState entry, GameTick tick)
    {
        uint turn = ManaRemovalLifecycle.Turn(tick);
        return entry with { LastCastTick = turn, LastCheckedTick = turn };
    }
}
