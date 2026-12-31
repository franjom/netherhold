// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>The hero walls' material phase, one for the whole session (<c>0x004C2620</c>).</summary>
public static class HeroWallMaterial
{
    private const int CampaignCycleLength = 20;

    /// <summary>The phase outside the campaign (modes 2 to 4, <c>0x004C2683</c>-<c>0x004C2729</c>). DK2 works it out from
    /// the level name, but the value is never under 1.0, so the material always shows its last frame
    /// (<c>0x0058637E</c>). Kept as in DK2, though it looks like a defect.</summary>
    public static readonly Fp32 OtherModesPhase = new Fp32(Fp32.One);

    /// <summary>The campaign's phase, from the profile's launched level number.</summary>
    public static Fp32 CampaignPhase(CampaignProfile profile)
    {
        if (profile is null)
        {
            throw new ArgumentNullException(nameof(profile));
        }

        return new Fp32(profile.LevelNumber % CampaignCycleLength * Fp32.One / CampaignCycleLength);
    }
}
