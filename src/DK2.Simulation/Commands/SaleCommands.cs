// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>Sells this keeper's own door on a tile: game action <c>0x33</c>, which the hand posts for a press in
/// sell mode (<c>0x0040830D</c>) and <c>0x00513240</c> hands to <c>0x004C3670</c>.</summary>
public sealed record SellDoorCommand(PlayerId PlayerId, TilePos Tile) : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(Tile.X);
        hash.Add(Tile.Y);
    }
}

/// <summary>Sells this keeper's own trap on a tile: game action <c>0x35</c> (<c>0x00408371</c>), which
/// <c>0x005132A0</c> hands to <c>0x004C3A20</c>.</summary>
public sealed record SellTrapCommand(PlayerId PlayerId, TilePos Tile) : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(Tile.X);
        hash.Add(Tile.Y);
    }
}
