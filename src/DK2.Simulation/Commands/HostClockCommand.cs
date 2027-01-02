// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>The PC's local clock as the host read it, for the one thing DK2's turn asks it here: the Saturday-night dance
/// (<c>0x0050A850</c>, <see cref="SaturdayDanceRules"/>). DK2 reads the clock inside the turn; ours never does, so a replay
/// repeats the recorded times. The host sends it only when it changes something. <paramref name="Weekday"/> counts from
/// Sunday, 0, to Saturday, 6. <paramref name="PlayerId"/> is the host's own player.</summary>
public sealed record HostClockCommand(PlayerId PlayerId, byte Weekday, byte Hour, byte Minute, byte Second) : PlayerCommand(PlayerId)
{
    public byte Weekday { get; } = Checked(Weekday, 6, nameof(Weekday));

    public byte Hour { get; } = Checked(Hour, 23, nameof(Hour));

    public byte Minute { get; } = Checked(Minute, 59, nameof(Minute));

    public byte Second { get; } = Checked(Second, 59, nameof(Second));

    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(Weekday);
        hash.Add(Hour);
        hash.Add(Minute);
        hash.Add(Second);
    }

    private static byte Checked(byte value, byte last, string name)
    {
        return value <= last ? value : throw new ArgumentOutOfRangeException(name, value, $"A clock's {name} ends at {last}.");
    }
}
