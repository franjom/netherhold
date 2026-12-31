// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.Numerics;
using DK2.Core;

namespace DK2.Presentation;

/// <summary>The flicker of the wall torches (<c>0x005723D0</c>, Q2280): each light with flag 2 has a factor on its
/// intensity (<c>+0x2C</c>), 1 when its cell is built, that every update of the cell moves by a random step of up to an
/// eighth either way and holds between a half and 1. A torch's light lies in its floor tile, so the factor is kept a tile.
/// Deviates: DK2 steps once a drawn frame, at a rate that is not known (Q604); ours at most once in
/// <see cref="StepMilliseconds"/>, as its effects.</summary>
public sealed class ClassicTorchFlicker
{
    public const long StepMilliseconds = 50;
    private const float Reach = 0.125f, Lowest = 0.5f;
    private readonly int _width;
    private readonly float[] _factors;
    /// <summary>The view stream <c>0x00765210</c>, which starts at 0; no simulation draw is taken.</summary>
    private uint _random;
    private long _steppedAt = long.MinValue;

    public ClassicTorchFlicker(int width, int height)
    {
        _width = width;
        _factors = new float[checked(width * height)];
        Reset();
    }

    /// <summary>The factor of each tile's torch, row by row.</summary>
    public ReadOnlySpan<float> Factors
    {
        get
        {
            return _factors;
        }
    }

    /// <summary>Moves with every change of a factor.</summary>
    public uint Revision { get; private set; }

    /// <summary>Whether <paramref name="light"/> flickers: a torch without Cheap Lighting.</summary>
    public static bool Flickers(in ClassicPointLight light)
    {
        return (light.Flags & ClassicLightFlags.Flicker) != 0;
    }

    /// <summary>The factor on <paramref name="light"/>'s intensity.</summary>
    public float Of(in ClassicPointLight light)
    {
        if (!Flickers(light))
        {
            return 1;
        }

        int index = ((int)MathF.Floor(-light.Position.Z) * _width) + (int)MathF.Floor(light.Position.X);
        return (uint)index < (uint)_factors.Length ? _factors[index] : 1;
    }

    internal void Reset()
    {
        Array.Fill(_factors, 1f);
        Revision++;
    }

    /// <summary>A cell was built: its torch is a new light at full strength (<c>0x00599B42</c>).</summary>
    internal void Restart(int index)
    {
        if (_factors[index] != 1)
        {
            _factors[index] = 1;
            Revision++;
        }
    }

    /// <summary>Whether a step is due at <paramref name="now"/>; a due one is counted as taken.</summary>
    internal bool Due(EffectTime now)
    {
        if (_steppedAt != long.MinValue && now.Milliseconds >= _steppedAt && now.Milliseconds - _steppedAt < StepMilliseconds)
        {
            return false;
        }

        _steppedAt = now.Milliseconds;
        return true;
    }

    /// <summary>One update of the torch in cell <paramref name="index"/> (<c>0x0057246B</c>-<c>0x005724DD</c>).</summary>
    internal void Step(int index)
    {
        _random = BitOperations.RotateRight(unchecked((_random * 9377) + 0x24DF), 13);
        float step = (_random * (2 * Reach / 4294967296f)) - Reach;
        _factors[index] = Math.Clamp(_factors[index] + step, Lowest, 1);
        Revision++;
    }
}
