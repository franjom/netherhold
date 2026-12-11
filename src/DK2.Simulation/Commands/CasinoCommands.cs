// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>Switches this keeper's Casino room between generous and stingy when a lever is idle.
/// Action 113 (<c>0x00513E50</c>) selects an owned room object by thing id, then calls the room's
/// toggle (<c>0x004D69D0</c>). This adapter selects that object by tile; it need not be the lever.
/// The first idle lever starts every room lever's transition, so further pulls wait for completion.</summary>
public sealed record PullCasinoLeverCommand(PlayerId PlayerId, TilePos Tile) : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(Tile.X);
        hash.Add(Tile.Y);
    }
}
