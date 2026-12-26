// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation;

/// <summary>Player_KeeperTick's ordinary-service branch, 0x004BB2AB-0x004BB2C3.
/// A recorded killer selects defeat until action 134 sets player +0x76 bit 22.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004BB2A0.md")]
public static class KeeperServiceRules
{
    public static bool CanRun(in PlayerState player)
    {
        return player.KilledByPlayerId == 0 || player.KeeperFrameAfterDefeat;
    }
}
