// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

public readonly record struct TrapInstanceId
{
    public TrapInstanceId(int value)
    {
        Value = value;
    }
    public int Value { get; }
    public static TrapInstanceId None { get; } = new TrapInstanceId(-1);
}
