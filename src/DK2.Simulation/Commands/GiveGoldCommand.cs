// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>Action 119: the multiplayer panel's gold gift (0x00514100), the twin of <see cref="GiveManaCommand"/>.</summary>
public sealed record GiveGoldCommand(PlayerId PlayerId, PlayerId Target, GoldAmount Amount) : PlayerCommand(PlayerId)
{
    private const int WordBits = sizeof(ushort) * 8;

    /// <summary>The packet's unused upper target word is echoed in the issuer's notification.</summary>
    public ushort TargetHighWord { get; init; }

    public int TargetMessageData
    {
        get
        {
            return unchecked((int)((uint)TargetHighWord << WordBits | Target.Value));
        }
    }

    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add(Target.Value);
        hash.Add(Amount.Value);
        hash.Add(TargetHighWord);
    }
}
