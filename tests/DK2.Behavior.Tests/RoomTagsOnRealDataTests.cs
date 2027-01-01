// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.PlayerRuns;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>The ids a level's rooms get as its map loads (Q713, Q1342, Q1974).</summary>
public sealed class RoomTagsOnRealDataTests
{
    /// <summary>The Hearts' <c>room+0x04</c> in DK2's Level 11A captures, the same in all five seeds
    /// (combat-alarm.md §7): player 3 1105, Belial (4) 1101, Drako (5)
    /// 1097, Morgana (6) 1100, Raksha (7) 1107.</summary>
    [InstallFact]
    public void CONFIRMED_Level11AsHeartsHaveTheIdsOfTheCaptures()
    {
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level11a");
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level11a")!;
        var world = WorldState.FromMap(database, map, [1, 2, 3, 4, 5, 6, 7]);

        (int Owner, int Tag)[] hearts = [.. RoomIndex.Build(world, database)
            .Where(r => r.Definition.TypeId == RoomTypeId.DungeonHeart)
            .Select(r => ((int)r.OwnerPlayerId, (int)r.Tag.Value)).Order()];

        Assert.Equal([(3, 1105), (4, 1101), (5, 1097), (6, 1100), (7, 1107)], hearts);
    }

    /// <summary>Through a played level's builds, sales, captures and claims every room tile has its room's
    /// id, no other tile has one, no two rooms share one, and no id is lost.</summary>
    [InstallFact]
    public void OverAPlayedLevelEveryRoomHasAnIdOfItsOwn()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, "level11A");
        GameSimulation simulation = level.CreateSimulation(5, fogOfWarEnabled: true);
        WorldState world = simulation.World;
        world.LocalPlayerId = new PlayerId(3);
        var computers = ComputerKeepers.ForLevel(level.Players, world, new PlayerId(3), 5);
        int rooms = RoomIndex.Build(world, simulation.Database).Count;
        bool grew = false;
        for (int t = 0; t < 1500; t++)
        {
            simulation.Tick(computers.TakeInput(InputFrame.Empty));
            computers.Completed(simulation);
            if (t % 25 != 0)
            {
                continue;
            }

            IReadOnlyList<RoomInstance> now = RoomIndex.Build(world, simulation.Database);
            ushort[] tags = [.. now.Select(r => r.Tag.Value)];
            Assert.DoesNotContain((ushort)0, tags);
            Assert.Equal(RoomTagPool.Capacity, tags.Concat(world.RoomTags.Free.ToArray()).Distinct().Count());
            Assert.Equal(RoomTagPool.Capacity, tags.Length + world.RoomTags.Free.Length);
            Assert.Equal(now.Sum(r => r.TileCount), Enumerable.Range(0, world.TileCount).Count(i => !world.TileAtIndex(i).RoomTag.IsNone));
            grew |= now.Count != rooms;
        }

        Assert.True(grew);
    }
}
