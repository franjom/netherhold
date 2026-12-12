// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

/// <summary>Session setting 0x0075AE9F; modes 2/3 select the Heart's reward branch.</summary>
public enum HeartDefeatDisposition : byte
{
    None = 0,
    RandomSpecials = 1,
    TransferDungeon = 2,
}
