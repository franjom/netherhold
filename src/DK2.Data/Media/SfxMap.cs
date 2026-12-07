// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Data.Media;

public readonly record struct SoundPriority(uint Value);

public readonly record struct SoundId(uint Value);
/// <summary>One-based sample/archive ids, cumulative selection weight and authored duration.</summary>
public sealed record SoundSample(uint Index, SoundArchiveId Archive, uint CumulativeWeight, uint DurationMilliseconds);
/// <summary>One-based target and inclusive intensity range; the word at+4 remains uninterpreted.</summary>
public sealed record SoundLink(uint Target, ushort Unknown0x04, byte Minimum, byte Maximum);
/// <summary>Raw bytes+8..41 retain volume/pitch/delay fields and unknown item fields without inventing meanings.</summary>
public sealed record SoundItem(IReadOnlyList<SoundSample> Sounds, IReadOnlyList<SoundLink> Links, byte[] Unknown0x08);
/// <summary>Raw bytes+8..19 retain request priority, flags and parameter ids; the reader preserves their exact bytes.</summary>
public sealed record SoundGroup(SoundId Id, IReadOnlyList<SoundItem> Items, byte[] Unknown0x08);
/// <summary>Raw bytes+4..23 retain the event metadata: the group-list pointer the loader fixes up (0 on disk), the
/// volume-class mask (<see cref="Mask"/>), an EAX environment word and three floats whose reader is unread.</summary>
public sealed record SoundEvent(IReadOnlyList<SoundGroup> Groups, byte[] Unknown0x04)
{
    /// <summary>The event's volume-class mask, the byte at record <c>+8</c> that <c>0x00608C20</c> reads: bit 0 master,
    /// 1 music, 2 voice, 3 effects. Bits 1 to 4 refuse the sound while their switch is off (<c>0x0060ECE0</c>; bit 4 reads
    /// past the switches and no shipped map sets it); that the selected volumes multiply a voice's level
    /// (<c>0x006196E0</c>) is a HYPOTHESIS, as the byte's path to that multiply is unread. 0 is no switch. The
    /// shipped maps carry 0x09, 0x05 (speech), 0x03 (music) and 0x00 (OpenKeeper #1490, #1491).</summary>
    public byte Mask
    {
        get
        {
            return Unknown0x04.Length > 4 ? Unknown0x04[4] : (byte)0;
        }
    }
}

/// <summary>Sound events, groups, items, samples and links; front-end-assets.md section 5.3 (STRONGLY INFERRED).</summary>
public sealed class SfxMap
{
    private SfxMap(IReadOnlyList<SoundEvent> events)
    {
        Events = events;
        Groups = events.SelectMany(e => e.Groups).ToArray();
    }
    public IReadOnlyList<SoundEvent> Events { get; }
    public IReadOnlyList<SoundGroup> Groups { get; }

    /// <summary>No events: a category the install does not ship, whose every request resolves to nothing.</summary>
    public static SfxMap Empty { get; } = new SfxMap(Array.Empty<SoundEvent>());

    public static SfxMap Read(ReadOnlySpan<byte> data)
    {
        using BinaryReader reader = SoundMapReader.Open(data, 0xE9612C00, 0xB00009B4);
        int count = SoundMapReader.Count(reader, 24);
        int[] eventCounts = new int[count];
        byte[][] eventUnknown = new byte[count][];
        for (int i = 0; i < count; i++)
        {
            eventCounts[i] = SoundMapReader.Count(reader, 20);
            eventUnknown[i] = SoundMapReader.Bytes(reader, 20);
        }
        var groupHeaders = new List<(SoundId Id, int Count, byte[] Unknown)>();
        foreach (int groupCount in eventCounts)
        {
            for (int i = 0; i < groupCount; i++)
            {
                SoundMapReader.Require(reader, 20);
                var id = new SoundId(reader.ReadUInt32());
                int items = SoundMapReader.Count(reader, 42);
                groupHeaders.Add((id, items, SoundMapReader.Bytes(reader, 12)));
            }
        }

        var groups = new List<SoundGroup>();
        foreach ((SoundId Id, int Count, byte[] Unknown) header in groupHeaders)
        {
            var itemHeaders = new (int Sounds, int Links, byte[] Unknown)[header.Count];
            for (int i = 0; i < header.Count; i++)
            {
                int sounds = SoundMapReader.Count(reader, 16);
                int links = SoundMapReader.Count(reader, 8);
                itemHeaders[i] = (sounds, links, SoundMapReader.Bytes(reader, 34));
            }
            var items = new SoundItem[header.Count];
            for (int i = 0; i < items.Length; i++)
            {
                var sounds = new SoundSample[itemHeaders[i].Sounds];
                for (int j = 0; j < sounds.Length; j++)
                {
                    SoundMapReader.Require(reader, 16);
                    uint index = reader.ReadUInt32();
                    uint unknown4 = reader.ReadUInt32(), unknown8 = reader.ReadUInt32();
                    sounds[j] = new SoundSample(index, new SoundArchiveId(checked((int)reader.ReadUInt32())), unknown4, unknown8);
                }
                var links = new SoundLink[itemHeaders[i].Links];
                for (int j = 0; j < links.Length; j++)
                {
                    SoundMapReader.Require(reader, 8);
                    links[j] = new SoundLink(reader.ReadUInt32(), reader.ReadUInt16(), reader.ReadByte(), reader.ReadByte());
                }
                items[i] = new SoundItem(sounds, links, itemHeaders[i].Unknown);
            }
            groups.Add(new SoundGroup(header.Id, items, header.Unknown));
        }
        var events = new SoundEvent[count];
        int cursor = 0;
        for (int i = 0; i < events.Length; i++)
        {
            events[i] = new SoundEvent(groups.Skip(cursor).Take(eventCounts[i]).ToArray(), eventUnknown[i]);
            cursor += eventCounts[i];
        }
        SoundMapReader.End(reader);
        return new SfxMap(events);
    }
}
