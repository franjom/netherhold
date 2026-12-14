// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>Campaign hero-wall material selection from the stored profile level number (004C2620).</summary>
public static class HeroWallMaterial
{
    private const int CampaignCycleLength = 20;

    public static Fp32 CampaignPhase(CampaignProfile profile)
    {
        if (profile is null)
        {
            throw new ArgumentNullException(nameof(profile));
        }

        return new Fp32(profile.LevelNumber % CampaignCycleLength * Fp32.One / CampaignCycleLength);
    }
}
