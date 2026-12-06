// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>
/// Locks or unlocks one of this keeper's Prisons (action <c>0x7C</c>, <c>0x00514280</c>).
///
/// <para>The hand sends it for a click on the Prison Door Bar, object 116
/// (<c>Hand_Click</c>, <c>0x00407C92</c>), after <c>0x0049C160</c> has passed the object for the
/// clicking keeper. The handler refuses unless the thing is a live object the sender owns whose
/// <c>+0x138</c> names a room, then runs <c>Prison_ToggleDoor</c> (<c>0x004E3680</c>). Ours, not
/// DK2's: naming the bar by its tile, the Prison's door, as <see cref="PullCasinoLeverCommand"/>
/// names a lever.</para>
/// </summary>
public sealed record TogglePrisonCommand(PlayerId PlayerId, TilePos Tile) : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(Tile.X);
        hash.Add(Tile.Y);
    }
}
