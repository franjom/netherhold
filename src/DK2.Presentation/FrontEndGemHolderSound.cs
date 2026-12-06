// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Data.Media;
using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>The gem holder's sound in the front end: the Hero Gate room's tick (<c>0x004DF6E0</c>) asks group <c>0x2EA</c>
/// once, when its age <c>+0x60</c> is 1 (<c>0x004DF7F0</c>), in the sound category at the definition <c>+0x10E</c> of the object
/// type 131 its slot <c>+0x4D</c> holds, at that object's position, and keeps the handle at the object's <c>+0x32</c>. There is
/// no retry. The shipped group is a stream (flags <c>0x06</c>), which re-picks at each clip's end until stopped, so the request carries
/// a voice and the voice stays bound for as long as the front end runs. Presentation only
/// (docs/research/functions/004DF6E0.md).</summary>
public static class FrontEndGemHolderSound
{
    /// <summary>The object type the room's slot <c>+0x4D</c> must hold (<c>0x004DF7F0</c>), the gem holder
    /// <see cref="FrontEndScenery"/> places on the room's second slab.</summary>
    public const byte HolderObjectType = 131;

    /// <summary>The holder's voice: bit 31 clear, so the world's voice locator leaves it where it was asked.</summary>
    public static SoundVoiceId Voice { get; } = new SoundVoiceId(0x7F000004);

    /// <summary>The request for the scenery's gem holder, in the view's space (x, height, -y in tiles); null when the scenery has
    /// none or its definition names no category.</summary>
    public static SoundRequest? Create(IReadOnlyList<FrontEndProp> scenery, GameDatabase database)
    {
        ArgumentNullException.ThrowIfNull(scenery);
        ArgumentNullException.ThrowIfNull(database);
        string category = database.ObjectById(HolderObjectType)?.SoundCategory ?? "";
        if (category.Length == 0)
        {
            return null;
        }

        foreach (FrontEndProp prop in scenery)
        {
            ObjectView holder = prop.View;
            if (holder.ObjectTypeId == HolderObjectType)
            {
                var place = new Vector3(holder.PosX / 4096f, holder.Height / 4096f, -holder.PosY / 4096f);
                return new SoundRequest(new SoundCategory(category.ToLowerInvariant()), new SoundId(0x2EA), place, Voice);
            }
        }

        return null;
    }
}
