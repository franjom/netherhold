// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation;

/// <summary>The gold and the Chickens of the map, for the walks over the thing chain of one tile that begin each
/// creature's update (<c>0x00489167</c>, <c>0x00489288</c>). One list a turn, to which the things made during the turn
/// are added, so that a creature does not search every object of the level.</summary>
internal sealed class LooseThings
{
    private readonly List<ObjectState> _all = [];
    private readonly List<ObjectState> _here = [];
    private int _newestId;

    public void Begin(WorldState world)
    {
        _all.Clear();
        _newestId = int.MinValue;
        AddNew(world);
    }

    /// <summary>What lies or falls on a tile now, in the order of its chain: the newest link first.</summary>
    public List<ObjectState> On(WorldState world, int tileIndex)
    {
        AddNew(world);
        _here.Clear();
        foreach (ObjectState thing in _all)
        {
            if (thing.TileLink.TileIndex == tileIndex && thing.TileLink.IsLinked)
            {
                _here.Add(thing);
            }
        }

        if (_here.Count > 1)
        {
            _here.Sort(static (a, b) => b.TileLink.Order.CompareTo(a.TileLink.Order));
        }

        return _here;
    }

    /// <summary>The list is in id order and ids only climb, so what is new is at its end.</summary>
    private void AddNew(WorldState world)
    {
        int count = world.Objects.Count;
        int first = count;
        while (first > 0 && world.Objects[first - 1].Id > _newestId)
        {
            first--;
        }

        for (int i = first; i < count; i++)
        {
            ObjectState thing = world.Objects[i];
            if (FloorGoldLandingRules.Handles(thing) || thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
            {
                _all.Add(thing);
            }
        }

        if (count > 0)
        {
            _newestId = Math.Max(_newestId, world.Objects[count - 1].Id);
        }
    }
}
