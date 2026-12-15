// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

/// <summary>What the lobby put in one player's slot (<c>0x0075AF4B + (player - 3) * 4</c>,
/// docs/research/skirmish-startup.md section 5).</summary>
public readonly record struct SkirmishSlot
{
    private const byte NobodyValue = 9;
    private const byte HumanValue = 0xFF;

    private SkirmishSlot(byte value)
    {
        Value = value;
    }

    /// <summary>DK2's slot value: 0 to 8 a computer personality, 9 nobody, 0xFF a human.</summary>
    public byte Value { get; }

    /// <summary>Left as the level made the player, so a level's own computer flag stays.</summary>
    public static SkirmishSlot Human { get; } = new SkirmishSlot(HumanValue);

    /// <summary>Nobody plays it: its Heart is lost as the level starts.</summary>
    public static SkirmishSlot Empty { get; } = new SkirmishSlot(NobodyValue);

    public bool IsComputer
    {
        get
        {
            return Value < NobodyValue;
        }
    }

    /// <summary>A computer keeper of one of the nine lobby personalities, 0 (Master Keeper) to 8.</summary>
    public static SkirmishSlot Computer(byte personality)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(personality, NobodyValue);
        return new SkirmishSlot(personality);
    }
}
