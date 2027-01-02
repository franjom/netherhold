// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Data.Media;

namespace DK2.Presentation;

/// <summary>One request to the player. <paramref name="Stop"/> ends the voice <paramref name="Voice"/> names and plays nothing: DK2's stop command on a
/// handle (slot <c>+0x38</c>); category and id are unused. <paramref name="HoldsOffset"/>: the sound keeps the offset from the listener it was asked at.
/// <paramref name="AtMusicSetting"/>: the volume is the music setting with no distance in it, the Heart's dance music (<c>0x004DA01D</c>).</summary>
public readonly record struct SoundRequest(SoundCategory Category, SoundId Id, Vector3? World = null, SoundVoiceId Voice = default, bool Subtitle = false, bool Stop = false, Vector3? VolumeAnchor = null, bool HoldsOffset = false, bool AtMusicSetting = false);

/// <summary>Retained requests; the host consumes and clears them after the frame's input/capture.</summary>
public sealed class SoundRequests
{
    private readonly List<SoundRequest> _pending = new List<SoundRequest>();
    public IReadOnlyList<SoundRequest> Pending
    {
        get
        {
            return _pending;
        }
    }

    public void Add(SoundRequest request)
    {
        _pending.Add(request);
    }

    public void Clear()
    {
        _pending.Clear();
    }
}
