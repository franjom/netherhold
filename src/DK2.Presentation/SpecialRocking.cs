// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Presentation;

/// <summary>The private hover rotation in 0x004B4430. Refreshes follow host input, including while paused.</summary>
public sealed class SpecialRocking
{
    public const int HostRefreshes = 3;
    private const int FullTurn = 2048;
    private const int JitterRange = 50;
    private const int HalfRange = JitterRange / 2;
    private readonly Dk2Lcg _random;
    private Dk2Angle _basePitch;
    private Dk2Angle _baseRoll;
    private bool _ready;
    private bool _hasPose;

    public SpecialRocking()
    {
        _random = new Dk2Lcg(0);
    }

    public Dk2Angle Pitch { get; private set; }
    public Dk2Angle Roll { get; private set; }

    public void Refresh(in ObjectView pose)
    {
        Refresh(MeshAngle(pose.Pitch), MeshAngle(pose.Roll));
    }

    public void Refresh(Dk2Angle pitch, Dk2Angle roll)
    {
        if (!_ready)
        {
            if (!_hasPose)
            {
                Pitch = pitch;
                Roll = roll;
                _hasPose = true;
            }
            _basePitch = Pitch;
            _baseRoll = Roll;
            _ready = true;
            return;
        }

        // The first draw rotates the unused middle angle; static meshes draw only the other two.
        _ = _random.NextInt(JitterRange);
        Roll = Offset(_baseRoll, _random.NextInt(JitterRange));
        Pitch = Offset(_basePitch, _random.NextInt(JitterRange));
    }

    /// <summary>Immediate art installation resets the private seed and capture flag, retaining the current angles.</summary>
    public void Reset()
    {
        _random.Reseed(0);
        _ready = false;
    }

    public RenderEuler Apply(in RenderEuler ordinary)
    {
        if (!_hasPose)
        {
            return ordinary;
        }
        RenderEuler rocked = MeshOrientation.Mesh(0, Pitch.Value, Roll.Value);
        return ordinary with { Pitch = rocked.Pitch, Roll = rocked.Roll };
    }

    private static Dk2Angle Offset(Dk2Angle basis, int draw)
    {
        return new Dk2Angle((ushort)((basis.Value + FullTurn + draw - HalfRange) % FullTurn));
    }

    private static Dk2Angle MeshAngle(int value)
    {
        return new Dk2Angle((ushort)((value % FullTurn + FullTurn) % FullTurn));
    }
}
