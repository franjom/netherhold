// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class VampireRiseOnRealDataTests
{
    private const byte Vampire = 8;
    private const int RiseSlot = 20;

    /// <summary>The shipped Vampire has a clip of its own for action 43, so a raised one is seen to rise (Q1085).</summary>
    [InstallFact]
    public void TheShippedVampirePlaysItsOwnRisingClipInState198()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureAnimationTiming clip = database.CreatureById(Vampire).ArtSlots[RiseSlot];
        Assert.True(clip.FrameCount > 1, $"frames={clip.FrameCount} type={clip.ResourceType}");

        const int size = 8;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles), [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState vampire = world.SpawnCreature(database, Vampire, PlayerIds.FirstKeeper, new TilePos(3, 3));
        var simulation = new GameSimulation(database, world, 42, [new CreatureUpdateSystem(new GraveyardRiseStep())]);
        simulation.Tick();
        vampire.Dk2StateId = GraveyardRules.RisingState;
        vampire.StateEnteredTick = simulation.CurrentTick.Value - 1;

        int turns = 0;
        for (simulation.Tick(); vampire.Dk2StateId == GraveyardRules.RisingState && turns < 200; simulation.Tick())
        {
            Assert.Equal(RiseSlot, vampire.ActionArtSlot);
            turns++;
        }

        Assert.InRange(turns, 2, 199);
    }
}
