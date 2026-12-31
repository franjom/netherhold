// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Runtime.InteropServices;
using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>The rippling water (<see cref="WaterRippleField"/>), drawn while Sine Wave Water is off: its samples in a
/// texture that the liquids' shader reads, uploaded only when a height changed.</summary>
public partial class WorldScene
{
    private const int RippleFloats = 4;
    private readonly byte[] _rippleBytes = new byte[WaterRippleField.Size * WaterRippleField.Size * RippleFloats * sizeof(float)];
    private WaterRippleField? _ripples;
    private Image? _rippleImage;
    private ImageTexture? _rippleTexture;
    private bool _sineWaveWater;
    private int _rippleVersion;

    /// <summary>DK2's Sine Wave Water option: water swells by sine, or lies flat until a creature wades in it.</summary>
    public void SetSineWaveWater(bool enabled)
    {
        _sineWaveWater = enabled;
    }

    /// <summary>After each turn: the creatures that moved in water disturb it.</summary>
    public void CaptureWading(WorldState world)
    {
        _ripples?.Wade(world);
    }

    private void OpenRipples(GameDatabase database)
    {
        _ripples = new WaterRippleField(database);
        _rippleImage = Image.CreateEmpty(WaterRippleField.Size, WaterRippleField.Size, false, Image.Format.Rgbaf);
        _rippleTexture = ImageTexture.CreateFromImage(_rippleImage);
    }

    private void AdvanceRipples(WorldState world)
    {
        if (_sineWaveWater || _ripples == null)
        {
            return;
        }

        _ripples.Advance(world, new TilePos((int)MathF.Floor(Focus.X), (int)MathF.Floor(-Focus.Z)), _frameMilliseconds);
        if (_ripples.Version == _rippleVersion)
        {
            return;
        }

        _rippleVersion = _ripples.Version;
        Span<float> texels = MemoryMarshal.Cast<byte, float>(_rippleBytes.AsSpan());
        for (int y = 0; y < WaterRippleField.Size; y++)
        {
            for (int x = 0; x < WaterRippleField.Size; x++)
            {
                System.Numerics.Vector3 sample = _ripples.Sample(x, y);
                int at = ((y * WaterRippleField.Size) + x) * RippleFloats;
                texels[at] = sample.X;
                texels[at + 1] = sample.Y;
                texels[at + 2] = sample.Z;
            }
        }

        _rippleImage!.SetData(WaterRippleField.Size, WaterRippleField.Size, false, Image.Format.Rgbaf, _rippleBytes);
        _rippleTexture!.Update(_rippleImage);
    }
}
