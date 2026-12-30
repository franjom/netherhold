// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Data.Model;

/// <param name="SpeechId">The Mentor bank's line for the briefing page, 0 for none.</param>
/// <param name="WonSpeechId">Its line for the statistics page of a won map, 0 for none.</param>
/// <param name="LostSpeechId">Its line for the statistics page of a map not won, 0 for none.</param>
public sealed record CampaignBriefing(CampaignSlot Slot, string Name, string Tagline,
    string MainObjective, IReadOnlyList<string> SubObjectives, ushort LevelFlags = 0, ushort SpeechId = 0,
    ushort WonSpeechId = 0, ushort LostSpeechId = 0)
{
    /// <summary>The briefing page's heading: an ordinary level quotes its name and appends the tagline; a secret
    /// or special level quotes the tagline alone. Mirrors the heading branch of 0x0053A280.</summary>
    public string Heading
    {
        get
        {
            if (IsSecretOrSpecial)
            {
                return $"\"{Tagline}\"";
            }

            return $"\"{Name}\" - {Tagline}";
        }
    }

    /// <summary>Level flags 0x20 (secret) or 0x40 (special), which 0x00535E10 copies to the front end's
    /// <c>+0x311B6</c> and <c>+0x311BA</c>: such a level shows one objective shot.</summary>
    public bool IsSecretOrSpecial
    {
        get
        {
            var flags = (BriefingLevelFlags)LevelFlags;
            return (flags & (BriefingLevelFlags.Secret | BriefingLevelFlags.Special)) != BriefingLevelFlags.None;
        }
    }

    [Flags]
    private enum BriefingLevelFlags : ushort
    {
        None = 0,
        Secret = 0x20,
        Special = 0x40
    }
}

public enum CampaignObjectiveShot : byte { First, Second }
