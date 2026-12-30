// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text;
using DK2.Data.Media;

namespace DK2.Presentation.Tests;

/// <summary>Small SFX and bank maps written in the shipped layout (<see cref="SfxMap.Read"/>, <see cref="BankMap.Read"/>), so the
/// player's rules are tested without an install.</summary>
internal static class SoundMapBytes
{
    /// <summary>A group: its id, priority (group word <c>+4</c>), flag word (<c>+8</c>: <c>0x08</c> loops, <c>0x200</c> is head-relative)
    /// and items.</summary>
    public sealed record Group(uint Id, uint Priority, ushort Flags, params Item[] Items);

    /// <summary>An item: its distance maximum in mixer units (float <c>+0x22</c>), its samples (one-based entry, one-based archive,
    /// cumulative weight), its links (one-based target, inclusive intensity range), its volume (bytes <c>+0x0C</c> and <c>+0x0D</c>,
    /// both <paramref name="Volume"/>; 127 is full scale), its cumulative item threshold (<c>+0x1E</c>), its delay endpoints in
    /// milliseconds (<c>+0x10</c>, <c>+0x12</c>) and its signed pitch endpoints (<c>+0x0E</c>, <c>+0x0F</c>). A
    /// <paramref name="Parameter"/> id (<c>+0x16</c>) makes the volume run from 0 to <paramref name="Volume"/> by that parameter (gate <c>+0x18</c>).</summary>
    public sealed record Item(float Maximum, (uint Entry, uint Archive, uint Weight)[] Samples,
        (uint Target, byte Minimum, byte Maximum)[]? Links = null, byte Volume = 127, ushort Threshold = 0xFFFF,
        ushort DelayMinimum = 0, ushort DelayMaximum = 0, sbyte PitchMinimum = 0, sbyte PitchMaximum = 0,
        byte Parameter = 0);

    /// <summary>The shipped effects maps' event mask: master and effects (<see cref="SoundEvent.Mask"/>).</summary>
    public const byte EffectsMask = 0x09;

    public static SoundMaps Maps(string archive, params Group[] groups)
    {
        return new SoundMaps(Bank(archive), Sfx(groups));
    }

    public static SoundMaps Maps(string archive, byte mask, params Group[] groups)
    {
        return new SoundMaps(Bank(archive), Sfx(mask, groups));
    }

    public static SfxMap Sfx(params Group[] groups)
    {
        return Sfx(EffectsMask, groups);
    }

    public static SfxMap Sfx(byte mask, params Group[] groups)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            Header(writer, 0xE9612C00, 0xB00009B4);
            writer.Write(1u);
            writer.Write((uint)groups.Length);
            writer.Write(0u);              // the group-list pointer, fixed up at load
            writer.Write((ushort)mask);    // record +8: the volume-class mask
            writer.Write(new byte[14]);
            foreach (Group group in groups)
            {
                writer.Write(group.Id);
                writer.Write((uint)group.Items.Length);
                writer.Write(0u);
                writer.Write(group.Priority);
                writer.Write(group.Flags);
                writer.Write((ushort)0);
            }
            foreach (Group group in groups)
            {
                foreach (Item item in group.Items)
                {
                    writer.Write((uint)item.Samples.Length);
                    writer.Write((uint)(item.Links?.Length ?? 0));
                    byte[] unknown = new byte[34];
                    unknown[4] = item.Parameter != 0 ? (byte)0 : item.Volume;
                    unknown[5] = item.Volume;
                    unknown[0x16 - 8] = item.Parameter;
                    unknown[0x18 - 8] = item.Parameter != 0 ? (byte)1 : (byte)0;
                    unknown[6] = unchecked((byte)item.PitchMinimum);
                    unknown[7] = unchecked((byte)item.PitchMaximum);
                    BitConverter.GetBytes(item.DelayMinimum).CopyTo(unknown, 0x10 - 8);
                    BitConverter.GetBytes(item.DelayMaximum).CopyTo(unknown, 0x12 - 8);
                    BitConverter.GetBytes(item.Threshold).CopyTo(unknown, 0x1E - 8);
                    BitConverter.GetBytes(item.Maximum).CopyTo(unknown, 0x22 - 8);
                    writer.Write(unknown);
                }
                foreach (Item item in group.Items)
                {
                    foreach ((uint entry, uint archive, uint weight) in item.Samples)
                    {
                        writer.Write(entry);
                        writer.Write(weight);
                        writer.Write(0u);
                        writer.Write(archive);
                    }
                    foreach ((uint target, byte minimum, byte maximum) in item.Links ?? [])
                    {
                        writer.Write(target);
                        writer.Write((ushort)0);
                        writer.Write(minimum);
                        writer.Write(maximum);
                    }
                }
            }
        }
        return SfxMap.Read(stream.ToArray());
    }

    public static BankMap Bank(params string[] archives)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            Header(writer, 0xE9612C01, 0xA00009B4);
            writer.Write((uint)archives.Length);
            foreach (string _ in archives)
            {
                writer.Write(new byte[11]);
            }

            foreach (string archive in archives)
            {
                writer.Write((uint)archive.Length);
                writer.Write(Encoding.ASCII.GetBytes(archive));
            }
        }
        return BankMap.Read(stream.ToArray());
    }

    private static void Header(BinaryWriter writer, uint first, uint third)
    {
        writer.Write(first);
        writer.Write(0x11D231D0u);
        writer.Write(third);
        writer.Write(0x03F293C9u);
        writer.Write(new byte[8]);
    }
}
