// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>The state object's word <c>+0xA7</c>: its bytes, and the room-job point that begins two bytes in.</summary>
public sealed class StateWordTests
{
    [Fact]
    public void AByteOrAnIdReplacesOnlyItsOwnBytes()
    {
        CreatureState c = Creature();
        c.StoreStateWord(0x11223344);
        c.StoreStateWordLow(sizeof(byte), 0x1FF);
        Assert.Equal(0x112233FF, c.StateWord);
        c.StoreStateWordLow(sizeof(ushort), 0);
        Assert.Equal(0x11220000, c.StateWord);
    }

    [Fact]
    public void TheWordsUpperHalfIsTheStartOfTheRoomJobPoint()
    {
        CreatureState c = Creature();
        c.StoreStateWord(7);
        c.StoreRoomJobTarget(0x00015800, 0x00023800);
        Assert.Equal((0x58000007, 0x00015800, 0x00023800), (c.StateWord, c.StateTargetX, c.StateTargetY));

        c.StoreStateWord(0x12340005);
        Assert.Equal((0x00011234, 0x00023800), (c.StateTargetX, c.StateTargetY));
    }

    [Fact]
    public void TheStatesOwnNamesReadAndWriteTheOneWord()
    {
        CreatureState c = Creature();
        c.ExploreStepsLeft = 10;
        Assert.Equal(10, c.StateWord);
        c.HeroPortalExitY = 0x00071800;
        Assert.Equal(0x00071800, c.StateWord);
        c.SulkCountdownTicks = 9;
        Assert.Equal(0x00071809, c.StateWord);
        c.SulkTargetHeading = 0x123;
        Assert.Equal((0x01231809, (byte)9), (c.StateWord, c.SulkCountdownTicks));
    }

    /// <summary>Both entries of the death fall, 216 (<c>0x00459623</c>, <c>0x00459793</c>).</summary>
    [Fact]
    public void ADeathFallClearsIt()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = Dk2TerrainFixture.World();
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, 2, new TilePos(2, 2));
        c.StoreStateWord(0x12345);

        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), c));

        Assert.Equal(0, c.StateWord);
    }

    private static CreatureState Creature()
    {
        WorldState world = Dk2TerrainFixture.World();
        return world.SpawnCreature(Dk2TerrainFixture.Database(), Dk2TerrainFixture.ImpCreatureId, 2, new TilePos(2, 2));
    }
}
