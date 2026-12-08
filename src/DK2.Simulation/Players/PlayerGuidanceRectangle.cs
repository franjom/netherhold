// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text.Json.Serialization;
using DK2.Core;

namespace DK2.Simulation.Players;

/// <summary>One persistent guidance rectangle in inclusive map tile coordinates (schema 16).</summary>
public readonly record struct PlayerGuidanceRectangle
{
    private readonly TilePos _min;
    private readonly TilePos _max;

    [JsonConstructor]
    public PlayerGuidanceRectangle(TilePos min, TilePos max)
    {
        _min = min;
        _max = max;
    }

    public TilePos Min
    {
        get
        {
            return _min;
        }
    }

    public TilePos Max
    {
        get
        {
            return _max;
        }
    }
}
