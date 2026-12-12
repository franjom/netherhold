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

    private static AvailabilityState StampCast(AvailabilityState entry, GameTick tick)
    {
        uint turn = ManaRemovalLifecycle.Turn(tick);
        return entry with { LastCastTick = turn, LastCheckedTick = turn };
    }
}
