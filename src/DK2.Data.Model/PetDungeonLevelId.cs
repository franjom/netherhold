// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;

namespace DK2.Data.Model;

public readonly record struct PetDungeonLevelId
{
    /// <summary>The level numbers the "mpd%u" names cover: the six choices and the shipped, unselectable mpd7.</summary>
    public const byte First = 1;
    public const byte Last = 7;

    public PetDungeonLevelId(byte value)
    {
        if (value is < First or > Last)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        Value = value;
    }

    public static bool TryCreate(int value, out PetDungeonLevelId level)
    {
        level = value is >= First and <= Last ? new PetDungeonLevelId((byte)value) : None;
        return level != None;
    }

    public static readonly PetDungeonLevelId None = default;
    public byte Value { get; }
    public string LevelName
    {
        get
        {
            return Value == 0 ? "" : "mpd" + Value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
