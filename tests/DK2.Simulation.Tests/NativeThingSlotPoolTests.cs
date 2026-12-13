// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using Xunit;

namespace DK2.Simulation.Tests;

public sealed class NativeThingSlotPoolTests
{
    [Fact]
    public void FreshLevelReservesThePersistentPlayersCreatureAndRoomRecords()
    {
        var slots = NativeThingSlotPool.CreateForLevel();
        Assert.Equal(1127, slots.Occupied.Count());
        Assert.Equal(1128, slots.Take().Value);
    }

    [Fact]
    public void AReleaseDoesNotRewindTheSharedAllocationCursor()
    {
        var slots = new NativeThingSlotPool();
        NativeThingTag first = slots.Take();
        NativeThingTag second = slots.Take();
        slots.Release(first);
        Assert.Equal(3, slots.Take().Value);
        slots.Release(second);
        Assert.Equal(4, slots.Take().Value);
    }

    [Fact]
    public void OrdinaryAllocationWrapsBefore4095AndReusesFreedSlots()
    {
        var slots = new NativeThingSlotPool();
        for (ushort tag = 1; tag < NativeThingTag.MaximumValue; tag++)
        {
            Assert.Equal(tag, slots.Take().Value);
        }
        Assert.True(slots.Take().IsNone);
        slots.Release(new NativeThingTag(23));
        Assert.Equal(23, slots.Take().Value);
    }

    [Fact]
    public void RestoredOccupancyAndCursorPreserveTheNextAllocation()
    {
        var original = new NativeThingSlotPool();
        original.Take();
        NativeThingTag released = original.Take();
        original.Take();
        original.Release(released);
        var restored = new NativeThingSlotPool();
        restored.Restore(original.Cursor, original.Occupied);

        Assert.Equal(original.Take(), restored.Take());
        Assert.Equal(original.Occupied, restored.Occupied);
    }
}
