// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Buffers.Binary;

namespace DK2.Data.Save;

/// <summary>The keeper's camera in a saved session: DK2 saves its camera's whole state (<c>0x004499A0</c>, read back by
/// <c>0x004499E0</c>), of which ours keeps the focus and zoom in 1/4096 tile, the yaw and the view.
/// The followed creature, the letterbox count and a running path are not kept (Q2457).</summary>
/// <param name="View">The camera mode: 3 Isometric, 4 Oblique, 5 Top Down.</param>
public sealed record SavedCamera(int X, int Y, int Height, int Zoom, ushort Yaw, byte View)
{
    private const int Size = 19;

    internal byte[] ToBytes()
    {
        byte[] bytes = new byte[Size];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, X);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), Y);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), Height);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), Zoom);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(16), Yaw);
        bytes[18] = View;
        return bytes;
    }

    internal static SavedCamera FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Size)
        {
            throw new InvalidDataException("A saved camera has the wrong length.");
        }

        var camera = new SavedCamera(BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]),
            BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]), BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[16..]), bytes[18]);
        if (camera.Zoom <= 0 || camera.View is not (3 or 4 or 5))
        {
            throw new InvalidDataException("A saved camera is out of range.");
        }

        return camera;
    }
}
