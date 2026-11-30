// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;

namespace DK2.Data.Model;

public readonly record struct PetDungeonLevelId
{
    public PetDungeonLevelId(byte value)
    {
        if (value is < 1 or > 7)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        Value = value;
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
