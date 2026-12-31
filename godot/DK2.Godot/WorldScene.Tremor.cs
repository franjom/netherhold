// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Runtime.InteropServices;
using DK2.Presentation;
using DK2.Simulation;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>The shaking inside a Tremor (<see cref="TremorField"/>), handed to the world's shaders (Tremor.gdshaderinc)
/// anew each frame while one lasts.</summary>
public partial class WorldScene
{
    private static readonly StringName TremorBoundsParameter = "dk2_tremor_bounds";
    private TremorField? _tremor;
    private Image? _tremorImage;
    private ImageTexture? _tremorTexture;
    private byte[] _tremorBytes = [];

    private void OpenTremor(int width, int height)
    {
        _tremor = new TremorField(width, height);
        _tremorBytes = new byte[_tremor.Width * _tremor.Height * 3 * sizeof(float)];
        _tremorImage = Image.CreateEmpty(_tremor.Width, _tremor.Height, false, Image.Format.Rgbf);
        _tremorTexture = ImageTexture.CreateFromImage(_tremorImage);
        Global("dk2_tremor_field", RenderingServer.GlobalShaderParameterType.Sampler2D, _tremorTexture);
        Global("dk2_tremor_bounds", RenderingServer.GlobalShaderParameterType.Ivec4, TremorBounds(_tremor));
    }

    private void AdvanceTremor(WorldState world)
    {
        if (_tremor == null)
        {
            return;
        }

        bool shook = _tremor.Shaking;
        _tremor.Advance(world.Tremors);
        if (!_tremor.Shaking)
        {
            if (shook)
            {
                RenderingServer.GlobalShaderParameterSet(TremorBoundsParameter, TremorBounds(_tremor));
            }

            return;
        }

        MemoryMarshal.AsBytes(_tremor.Offsets).CopyTo(_tremorBytes);
        _tremorImage!.SetData(_tremor.Width, _tremor.Height, false, Image.Format.Rgbf, _tremorBytes);
        _tremorTexture!.Update(_tremorImage);
        RenderingServer.GlobalShaderParameterSet(TremorBoundsParameter, TremorBounds(_tremor));
    }

    private static Vector4I TremorBounds(TremorField tremor)
    {
        (int west, int north, int east, int south) = tremor.Bounds;
        return new Vector4I(west, north, east, south);
    }
}
