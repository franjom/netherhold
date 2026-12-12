// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>Action 64: slap a trap immediately, aiming along the supplied heading
/// (<c>0x00513730</c>). The reaction counts for the trap's owner.</summary>
public sealed record SlapTrapCommand(PlayerId PlayerId, TrapInstanceId TrapId, Dk2Angle Heading = default)
    : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(TrapId.Value);
        hash.Add(Heading.Raw);
    }
}
