// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>Action 63: slap a live object through hand state 6 (0x005136E0).</summary>
public sealed record SlapObjectCommand(PlayerId PlayerId, ObjectId ObjectId, Dk2Angle? Angle = null)
    : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(ObjectId.Value);
        hash.Add(Angle.HasValue);
        if (Angle is Dk2Angle angle)
        {
            hash.Add(angle.Raw);
        }
    }
}
