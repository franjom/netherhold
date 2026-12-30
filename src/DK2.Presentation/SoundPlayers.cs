// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Buffers.Binary;
using DK2.Core;
using DK2.Data.Media;

namespace DK2.Presentation;

/// <summary>The six players <c>SoundService_CreatePlayer</c> (<c>0x0060DA70</c>) builds from a group's flag word
/// (docs/research/sound-playback.md, section on player classes).</summary>
public enum SoundPlayerKind : byte
{
    /// <summary>Flag <c>0x04</c> clear: one weighted item, one sample, played once (looped while <c>0x08</c>).</summary>
    Ordinary,
    /// <summary><c>0x04</c> alone (A, <c>0x00615EE0</c>): a weighted item at each node; a node starts 250 ms plus the last node's
    /// delay after it; a zero delay ends the chain; nodes may overlap.</summary>
    Chain,
    /// <summary><c>0x04</c>+<c>0x400</c> (B, <c>0x00616090</c>): the chain's timing, each node the previous item's link.</summary>
    LinkedChain,
    /// <summary><c>0x04</c>+<c>0x02</c> (C, <c>0x006162F0</c>): a weighted item again at each clip's end, until stopped.</summary>
    Stream,
    /// <summary><c>0x04</c>+<c>0x02</c>+<c>0x400</c> (D, <c>0x006165E0</c>): the next item by the current one's links, until stopped.</summary>
    LinkedStream,
    /// <summary><c>0x04</c>+<c>0x10</c> (E, <c>0x00616630</c>): the items in stored order, then the end (a wrap while <c>0x08</c>).</summary>
    Sequence,
}

/// <summary>A voice's two parameters (instance <c>+0x45</c> and <c>+0x46</c>), whole percents but not clamped; 0 until set.</summary>
public readonly record struct SoundParameters(byte First, byte Second);

/// <summary>The players' choices: the item pick, the per-voice volume, pitch and delay draws and what the mixer makes of them
/// (<c>0x0060D060</c>, <c>0x0060CAA0</c>, <c>0x0060CB90</c>, <c>0x0060CCF0</c>, <c>0x0061AEC0</c>, <c>0x0061AD10</c>). All draws come from
/// the sound LCG. An item's fields are its runtime offsets less 8 into <see cref="SoundItem.Unknown0x08"/>.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/sound-playback.md#player-classes")]
public static class SoundPlayers
{
    /// <summary>A chain node starts this long after the last one plus its delay (<c>0x00615B10</c>, <c>0x00615D7A</c>).</summary>
    public const int ChainGapMilliseconds = 250;

    /// <summary>The group's flag word (group <c>+0x10</c>).</summary>
    public static ushort FlagsOf(SoundGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return BinaryPrimitives.ReadUInt16LittleEndian(group.Unknown0x08.AsSpan(8));
    }

    /// <summary>The factory's test: <c>0x04</c> clear is ordinary whatever else is set; then <c>0x10</c> is the sequence; then
    /// <c>0x02</c> and <c>0x400</c> choose among the chain, linked chain, stream and linked stream.</summary>
    public static SoundPlayerKind KindOf(ushort flags)
    {
        if ((flags & 0x04) == 0)
        {
            return SoundPlayerKind.Ordinary;
        }

        if ((flags & 0x10) != 0)
        {
            return SoundPlayerKind.Sequence;
        }

        bool linked = (flags & 0x400) != 0;
        return (flags & 0x02) != 0
            ? linked ? SoundPlayerKind.LinkedStream : SoundPlayerKind.Stream
            : linked ? SoundPlayerKind.LinkedChain : SoundPlayerKind.Chain;
    }

    /// <summary><c>0x0060D060</c>: one item without a draw; otherwise a 16-bit draw and the first item whose cumulative threshold
    /// (item <c>+0x1E</c>, its low word) is at least the draw, the first item when none is. Null for an empty group.</summary>
    public static SoundItem? PickItem(SoundGroup group, SoundRand random)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(random);
        if (group.Items.Count == 0)
        {
            return null;
        }

        if (group.Items.Count == 1)
        {
            return group.Items[0];
        }

        uint draw = random.Next() >> 16;
        foreach (SoundItem item in group.Items)
        {
            if (draw <= BinaryPrimitives.ReadUInt16LittleEndian(item.Unknown0x08.AsSpan(0x1E - 8)))
            {
                return item;
            }
        }

        return group.Items[0];
    }

    /// <summary><c>0x0060CAA0</c>: the unsigned endpoints <c>+0x0C</c>/<c>+0x0D</c>, swapped when reversed. Gate bit <c>0x01</c> of
    /// <c>+0x18</c>, or else of <c>+0x1C</c>, takes the voice's parameter instead of a draw: <c>min + (max − min) × p / 100</c>.
    /// Otherwise <c>min + draw % (max − min)</c>, no draw when they are equal.</summary>
    public static int PickVolume(SoundItem item, SoundRand random, SoundParameters parameters = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(random);
        int a = item.Unknown0x08[0x0C - 8], b = item.Unknown0x08[0x0D - 8];
        int min = Math.Min(a, b), span = Math.Max(a, b) - min;
        if (Gated(item, 0x01, parameters) is int gated)
        {
            return min + (span * gated / 100);
        }

        return span == 0 ? min : min + (int)(random.Next() % (uint)span);
    }

    /// <summary><c>0x0060CB90</c>: the signed endpoints <c>+0x0E</c>/<c>+0x0F</c>, swapped when reversed; gate bit <c>0x02</c> of
    /// <c>+0x18</c> or <c>+0x1C</c> takes the parameter as the volume does; otherwise <c>min + draw % (max − min)</c>.</summary>
    public static int PickPitch(SoundItem item, SoundRand random, SoundParameters parameters = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(random);
        int a = (sbyte)item.Unknown0x08[0x0E - 8], b = (sbyte)item.Unknown0x08[0x0F - 8];
        int min = Math.Min(a, b), span = Math.Max(a, b) - min;
        if (Gated(item, 0x02, parameters) is int gated)
        {
            return min + (span * gated / 100);
        }

        return span == 0 ? min : min + (int)(random.Next() % (uint)span);
    }

    private static int? Gated(SoundItem item, int gate, SoundParameters parameters)
    {
        return (item.Unknown0x08[0x18 - 8] & gate) != 0 ? parameters.First
            : (item.Unknown0x08[0x1C - 8] & gate) != 0 ? parameters.Second : null;
    }

    /// <summary><c>0x0060C750</c>: <paramref name="value"/> goes to each parameter the item names <paramref name="id"/> for
    /// (item <c>+0x16</c> and <c>+0x1A</c>, copied at <c>0x0060CA46</c>). False when it names none.
    /// DK2 also picks again, unchanged, for an id equal to the group's own (<c>0x0060CA23</c>); no group asked this way has one.</summary>
    public static bool Set(ref SoundParameters parameters, SoundItem item, byte id, byte value)
    {
        ArgumentNullException.ThrowIfNull(item);
        bool first = item.Unknown0x08[0x16 - 8] == id, second = item.Unknown0x08[0x1A - 8] == id;
        parameters = new SoundParameters(first ? value : parameters.First, second ? value : parameters.Second);
        return first || second;
    }

    /// <summary><c>0x0060CCF0</c>: the unsigned words <c>+0x10</c>/<c>+0x12</c> in milliseconds; both zero is 0; otherwise
    /// <c>min + draw % (max − min)</c>, no draw for an empty span (no swap in the read body; no shipped item is reversed).</summary>
    public static uint PickDelay(SoundItem item, SoundRand random)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(random);
        uint min = BinaryPrimitives.ReadUInt16LittleEndian(item.Unknown0x08.AsSpan(0x10 - 8));
        uint max = BinaryPrimitives.ReadUInt16LittleEndian(item.Unknown0x08.AsSpan(0x12 - 8));
        if (min == 0 && max == 0)
        {
            return 0;
        }

        uint span = unchecked(max - min);
        return span == 0 ? min : unchecked(min + random.Next() % span);
    }

    /// <summary>The QMixer volume (<c>0x0061AEC0</c>, table <c>0x006C7038</c>: <c>n × 258</c>, 127 full scale): a linear gain of
    /// <c>v / 127</c>. A value outside 0..127 is refused and the channel keeps its last volume: null.</summary>
    public static float? Gain(int volume)
    {
        return volume is >= 0 and < 128 ? volume / 127f : null;
    }

    /// <summary>The playback-rate ratio of a pitch offset (<c>0x0061AD10</c>, tables <c>0x006C7138</c> and <c>0x006C7738</c>):
    /// 1 for 0, else <c>2^((n + sign n) / 96)</c>, 96 steps an octave with the tables' step at ±1.</summary>
    public static float Rate(int pitch)
    {
        return pitch == 0 ? 1f : (float)Math.Pow(2d, (pitch + Math.Sign(pitch)) / 96d);
    }
}
