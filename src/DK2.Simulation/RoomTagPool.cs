// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation;

/// <summary>The room manager's free ids (<c>world+0x9BE</c>, head <c>+0x10</c>): a room takes the
/// head (<c>Room_Allocate</c>, <c>0x004EC490</c>) and a freed room's id goes back on it
/// (<c>Room_Free</c>, <c>0x004ECD00</c>), so the last id freed is the next one given. The 672 rooms
/// hold the thing ids 456 to 1127, pushed in that order, so a level's first room is 1127.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-object.md")]
public sealed class RoomTagPool
{
    /// <summary>The manager's slots (<c>0x2A0</c>); each keeper's own limit of 96 never reaches it.</summary>
    public const int Capacity = 672;

    /// <summary>The first room's thing id: after seven players and 448 creatures.</summary>
    public const int FirstTag = NativeThingSlotPool.LevelPersistentCount - Capacity + 1;

    private readonly ushort[] _free = new ushort[Capacity];
    private int _count;

    public RoomTagPool()
    {
        Refill(null);
    }

    /// <summary>The free ids, the next to be given last.</summary>
    public ReadOnlySpan<ushort> Free { get { return _free.AsSpan(0, _count); } }

    public NativeThingTag Take()
    {
        return _count == 0 ? NativeThingTag.None : new NativeThingTag(_free[--_count]);
    }

    public void Release(NativeThingTag tag)
    {
        if (tag.IsNone)
        {
            return;
        }

        if (!IsRoom(tag.Value) || Free.Contains(tag.Value))
        {
            throw new InvalidOperationException("Not the id of a live room.");
        }

        _free[_count++] = tag.Value;
    }

    /// <summary>Every id not in <paramref name="used"/>, pushed in ascending order, as a load leaves them:
    /// the reset pushes them all (<c>0x004EC360</c>), and each saved room then takes its own id out of the
    /// middle of the list (<c>0x00452CDE</c>, <c>0x004EC4A9</c>).</summary>
    internal void Refill(HashSet<ushort>? used)
    {
        _count = 0;
        for (int tag = FirstTag; tag < FirstTag + Capacity; tag++)
        {
            if (used is null || !used.Contains((ushort)tag))
            {
                _free[_count++] = (ushort)tag;
            }
        }
    }

    internal void Restore(ReadOnlySpan<ushort> free)
    {
        var seen = new HashSet<ushort>();
        foreach (ushort tag in free)
        {
            if (!IsRoom(tag) || !seen.Add(tag))
            {
                throw new InvalidDataException("Invalid free room ids.");
            }
        }

        free.CopyTo(_free);
        _count = free.Length;
    }

    internal void CopyFrom(RoomTagPool source)
    {
        source._free.CopyTo(_free, 0);
        _count = source._count;
    }

    internal void HashInto(ref Hash64 hash)
    {
        hash.Add(_count);
        foreach (ushort tag in Free)
        {
            hash.Add(tag);
        }
    }

    internal static bool IsRoom(ushort tag)
    {
        return tag is >= FirstTag and < FirstTag + Capacity;
    }
}
