// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Data.Campaign;

/// <summary>The six shipped choices and the seven stored unlock entries (0x00561870, 0x00561890).</summary>
public static class PetDungeonProgression
{
    public const int SelectableLevelCount = 6;

    /// <summary>The profile's stored unlock entries; the setter 0x00561890 accepts indices below seven.</summary>
    public const int StoredEntryCount = 7;

    public static bool CanSelect(CampaignProfile profile, PetDungeonLevelId level)
    {
        ArgumentNullException.ThrowIfNull(profile);
        int index = level.Value - 1;
        return index >= 0 && index < SelectableLevelCount && index < profile.PetDungeonLevelsCompleted.Count
            && profile.PetDungeonLevelsCompleted[index] != 0;
    }

    /// <summary>0x004BE630 passes the one-based played number directly to the zero-based profile writer.</summary>
    public static CampaignProfile RecordResult(CampaignProfile profile, PetDungeonLevelId level, bool won)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!won || profile.IsUserPetDungeon || level == PetDungeonLevelId.None || level.Value >= StoredEntryCount)
        {
            return profile;
        }

        uint[] entries = [.. profile.PetDungeonLevelsCompleted];
        if (level.Value >= entries.Length || entries[level.Value] == 1)
        {
            return profile;
        }

        entries[level.Value] = 1;
        return profile with { PetDungeonLevelsCompleted = Array.AsReadOnly(entries) };
    }
}
