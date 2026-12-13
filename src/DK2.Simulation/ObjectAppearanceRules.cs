// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Persistent draw-state writes by object initialization and Library admission/release.</summary>
public static class ObjectAppearanceRules
{
    public const int BirthPickupLift = 819;
    public const int StoredSpecialScale = 2400;
    public const int StoredSpecialLift = 4864;
    public const int ReleasedLibraryLift = 682;
    private const ObjectFlags FloatingPickups = ObjectFlags.TypeSpecial | ObjectFlags.TypeSpellBook | ObjectFlags.TypeCrate;

    public static void Initialize(ObjectDef definition, ObjectState thing)
    {
        if ((definition.Flags & FloatingPickups) != 0)
        {
            thing.DrawHeightOffset = new Fp32(BirthPickupLift);
        }
    }

    public static void StoreSpecial(ObjectState thing)
    {
        thing.RenderScaleOverride = new Fp32(StoredSpecialScale);
        thing.DrawHeightOffset = new Fp32(StoredSpecialLift);
    }

    public static void ReleaseLibrary(ObjectDef definition, ObjectState thing)
    {
        thing.DrawHeightOffset = new Fp32(ReleasedLibraryLift);
        if (definition.IsSpecial)
        {
            thing.RenderScaleOverride = new Fp32(Fp32.One);
        }
    }
}
