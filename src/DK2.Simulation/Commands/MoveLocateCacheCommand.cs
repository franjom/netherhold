// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>Where the computer keepers' route questions left the navigation mesh's locate cache (<c>0x006E5AC0</c>). DK2's
/// keepers ask its one mesh inside the turn; ours ask a copy between turns, and this brings the sixteen triangles back before
/// anything else of the next turn (Q1994). It carries no keeper's intent; <paramref name="PlayerId"/> is the first of them.</summary>
public sealed record MoveLocateCacheCommand(PlayerId PlayerId, IReadOnlyList<int> Triangles) : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(Triangles.Count);
        foreach (int triangle in Triangles)
        {
            hash.Add(triangle);
        }
    }
}
