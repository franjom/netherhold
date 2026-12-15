// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Data.Model;

/// <summary>The lobby's gold density (<c>0x0075AEA5</c>): what a Gold seam is worth against the level's
/// own value (<c>0x0050C93A</c>).</summary>
public enum GoldDensity : byte
{
    Halved = 0,
    Normal = 1,
    Doubled = 2,
}
