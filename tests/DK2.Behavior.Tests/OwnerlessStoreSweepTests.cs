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

/// <summary>The store sweep asks no owner (<c>0x004F39A0</c>, <c>0x004F47E0</c>, <c>0x004F3C60</c>), so the gold shipped lying on a
/// hero's or a neutral Treasury is banked there on turn 16.</summary>
public sealed class OwnerlessStoreSweepTests
{
    [InstallTheory]
    [InlineData("Level16", PlayerIds.Good)]
    [InlineData("Level8", PlayerIds.Neutral)]
    public void LooseGoldOnAStoreNoKeeperOwnsIsBankedOnTurnSixteen(string level, byte owner)
    {
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, level);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, level)!;
        var world = WorldState.FromMap(db, map, [0, 1, 2, 3, 4, 5, 6, 7]);
        ThingProjection.Place(world, db, GameDatabaseLoader.LoadCampaignThings(Dk2InstallGate.Path, level)!);
        int loose = Loose(db, world, owner), stored = GoldStore.Total(world, owner);
        Assert.True(loose > 0);
        var simulation = new GameSimulation(db, world, 1, [new StoreSweepSystem()]);

        simulation.Run(StoreSweepSystem.SweepTurns - 1);
        Assert.Equal((loose, stored), (Loose(db, world, owner), GoldStore.Total(world, owner)));
        simulation.Tick();

        Assert.True(GoldStore.Total(world, owner) > stored);
        Assert.Equal(loose + stored, Loose(db, world, owner) + GoldStore.Total(world, owner));
    }

    private static int Loose(GameDatabase db, WorldState world, byte owner)
    {
        return world.Objects.Where(o => o.ObjectTypeId == FloorGold.FloorGoldObjectId
            && world.TileAtIndex(o.TileIndex).OwnerPlayerId == owner
            && db.RoomByTerrain(world.TileAtIndex(o.TileIndex).TerrainId)?.TypeId == RoomTypeId.Treasury).Sum(o => o.GoldHeld);
    }
}
