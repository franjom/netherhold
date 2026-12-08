// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.AI.Players;

/// <summary>One measured rectangular room, with capacity, attraction and storage from the simulation rules.</summary>
public readonly record struct RoomRectangleFacts
{
    private readonly int _width;
    private readonly int _height;
    private readonly int _floorSlots;
    private readonly int _capacity;
    private readonly int _attraction;
    private readonly int _gold;

    public RoomRectangleFacts(int width, int height, int floorSlots, int capacity, int attraction, int gold)
    {
        _width = width;
        _height = height;
        _floorSlots = floorSlots;
        _capacity = capacity;
        _attraction = attraction;
        _gold = gold;
    }

    public int Width
    {
        get
        {
            return _width;
        }
    }

    public int Height
    {
        get
        {
            return _height;
        }
    }

    public int FloorSlots
    {
        get
        {
            return _floorSlots;
        }
    }

    public int Capacity
    {
        get
        {
            return _capacity;
        }
    }

    public int Attraction
    {
        get
        {
            return _attraction;
        }
    }

    public int Gold
    {
        get
        {
            return _gold;
        }
    }
}
