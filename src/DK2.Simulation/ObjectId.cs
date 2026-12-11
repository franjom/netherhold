// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

public readonly record struct ObjectId
{
    public ObjectId(int value)
    {
        Value = value;
    }
    public int Value { get; }
    public static ObjectId None { get; } = new ObjectId(-1);
}
