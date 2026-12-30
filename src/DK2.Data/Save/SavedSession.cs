// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Data.Save;

/// <summary>Our save header; GameMode and ReturnPageId retain their byte/word on-disk widths.</summary>
public sealed record SavedSessionHeader(string LevelName, byte GameMode, ushort ReturnPageId,
    DateTime SavedAtUtc, string DisplayName)
{
    public const byte TerrainImportMode = 128;
    public const byte PetDungeonMode = 4;
}

/// <param name="Keepers">The computer keepers' state in their own layout, null when none was saved.</param>
/// <param name="Camera">The keeper's camera, null when none was saved: the level's start then.</param>
public sealed record SavedSession(SavedSessionHeader Header, byte[] Snapshot, CampaignProfile Profile, byte[]? Keepers = null,
    SavedCamera? Camera = null);
/// <summary>One file in the save folder. A file whose header cannot be read is still listed, with no
/// header and the reason it would be refused, so the player sees why it cannot be loaded (ADR-0588).</summary>
public sealed record SavedSessionEntry(string Path, SavedSessionHeader? Header, SaveIncompatibleException? Refusal = null)
{
    public bool Readable
    {
        get
        {
            return Header is not null;
        }
    }

    public string DisplayName
    {
        get
        {
            return Header?.DisplayName ?? System.IO.Path.GetFileNameWithoutExtension(Path);
        }
    }
}
