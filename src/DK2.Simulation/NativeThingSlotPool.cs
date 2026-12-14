// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation;

public readonly record struct NativeThingTag
{
    public const ushort MaximumValue = 4095;

    public NativeThingTag(ushort value)
    {
        if (value > MaximumValue)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }
        Value = value;
    }

    public ushort Value { get; }
    public bool IsNone { get { return Value == 0; } }
    public static NativeThingTag None { get { return default; } }
}

/// <summary>Shared thing identity, separate from managed entity IDs (00507850/00507970).
/// Normal allocation wraps before tag4095; explicit restored occupancy may include it.</summary>
public sealed class NativeThingSlotPool
{
    private const int PersistentPlayers = 7;
    private const int PersistentRooms = 672;
    public const int LevelPersistentCount = PersistentPlayers + CreatureSlotPool.Capacity + PersistentRooms;
    private static readonly NativeThingTag First = new NativeThingTag(1);
    private readonly bool[] _occupied;
    private NativeThingTag _cursor;
    private int _count;

    public NativeThingSlotPool()
    {
        _occupied = new bool[NativeThingTag.MaximumValue + 1];
        _cursor = First;
    }

    public NativeThingTag Cursor { get { return _cursor; } }

    public IEnumerable<NativeThingTag> Occupied
    {
        get
        {
            for (int tag = 1; tag < _occupied.Length; tag++)
            {
                if (_occupied[tag])
                {
                    yield return new NativeThingTag((ushort)tag);
                }
            }
        }
    }

    public static NativeThingSlotPool CreateForLevel()
    {
        var slots = new NativeThingSlotPool();
        for (int index = 0; index < LevelPersistentCount; index++)
        {
            slots.Take();
        }
        return slots;
    }

    public NativeThingTag Take()
    {
        NativeThingTag candidate = _cursor;
        for (int probe = 0; probe < NativeThingTag.MaximumValue; probe++)
        {
            if (!_occupied[candidate.Value])
            {
                _occupied[candidate.Value] = true;
                _count++;
                _cursor = Next(candidate);
                return candidate;
            }
            candidate = Next(candidate);
        }
        return NativeThingTag.None;
    }

    public void Release(NativeThingTag tag)
    {
        if (tag.IsNone)
        {
            return;
        }
        if (!_occupied[tag.Value])
        {
            throw new InvalidOperationException("The native thing slot is already free.");
        }
        _occupied[tag.Value] = false;
        _count--;
    }

    public void Restore(NativeThingTag cursor, IEnumerable<NativeThingTag> occupied)
    {
        NativeThingTag[] tags = [.. occupied];
        if (cursor.IsNone || cursor.Value >= NativeThingTag.MaximumValue || tags.Any(tag => tag.IsNone)
            || tags.Distinct().Count() != tags.Length)
        {
            throw new InvalidDataException("Invalid native thing-slot snapshot.");
        }
        Array.Clear(_occupied);
        foreach (NativeThingTag tag in tags)
        {
            _occupied[tag.Value] = true;
        }
        _cursor = cursor;
        _count = tags.Length;
    }

    internal void HashInto(ref Hash64 hash)
    {
        hash.Add(_cursor.Value);
        hash.Add(_count);
        for (int tag = 1; tag < _occupied.Length; tag++)
        {
            if (_occupied[tag])
            {
                hash.Add((ushort)tag);
            }
        }
    }

    internal void CopyFrom(NativeThingSlotPool source)
    {
        source._occupied.CopyTo(_occupied, 0);
        _cursor = source._cursor;
        _count = source._count;
    }

    internal bool IsValidLevelPartition(IEnumerable<NativeThingTag> dynamicTags)
    {
        var seen = new HashSet<NativeThingTag>();
        foreach (NativeThingTag tag in dynamicTags)
        {
            if (tag.IsNone)
            {
                continue;
            }
            if (tag.Value <= LevelPersistentCount || !_occupied[tag.Value] || !seen.Add(tag))
            {
                return false;
            }
        }
        for (int tag = 1; tag <= LevelPersistentCount; tag++)
        {
            if (!_occupied[tag])
            {
                return false;
            }
        }
        return _count == LevelPersistentCount + seen.Count;
    }

    private static NativeThingTag Next(NativeThingTag tag)
    {
        int next = tag.Value + 1;
        return next == NativeThingTag.MaximumValue ? First : new NativeThingTag((ushort)next);
    }
}
