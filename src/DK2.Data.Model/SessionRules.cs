// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Data.Model;

/// <summary>The two session settings DK2 applies by editing the definitions it has loaded, blocks 5 and 6
/// of the mode start <c>0x0050C800</c> (docs/research/skirmish-startup.md section 2). A game stores them and
/// plays on <see cref="GameDatabase.ForSession"/>.</summary>
public sealed record SessionRules
{
    /// <summary>The level as authored: every campaign game, and a skirmish with nothing changed.</summary>
    public static SessionRules Unchanged { get; } = new SessionRules();

    /// <summary><c>0x0075AE93</c>: <c>DigEnemyWallHealth</c> becomes 0 (<c>0x0050C924</c>), and a digger that is
    /// no Imp digs nothing at all (<c>0x00496E68</c>).</summary>
    public bool ImpenetrableWalls { get; init; }

    public GoldDensity GoldDensity { get; init; } = GoldDensity.Normal;
}
