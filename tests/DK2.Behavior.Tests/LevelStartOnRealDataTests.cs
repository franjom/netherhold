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

/// <summary>What a shipped level's records give the player at the start: the rock they name it on, and the
/// crates they leave for its Imps.</summary>
public class LevelStartOnRealDataTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;

    /// <summary>The loader explores for the record's player (<c>0x0051EDCC</c>, <c>0x0044FE86</c>), rock
    /// included, which ends neutral (<c>0x0044FDBF</c>).</summary>
    [InstallTheory]
    [InlineData("Level15a", 1091)]
    [InlineData("Level15b", 765)]
    [InlineData("Level9", 70)]
    [InlineData("Level10", 7)]
    [InlineData("Level1", 0)]
    public void RockThePlayersRecordsNameStartsExplored(string level, int rock)
    {
        (_, WorldState world) = Start(level);

        Assert.Equal(rock, Enumerable.Range(0, world.Width * world.Height).Count(i =>
            world.TileAtIndex(i).IsExploredBy(Keeper) && world.TileAtIndex(i).OwnerPlayerId == PlayerIds.Neutral));
    }

    /// <summary>Level 6a leaves three neutral Barricade crates on the player's Workshop and three Barricade
    /// blueprints outside it. DK2's Imps take neutral crates (<c>0x0046BA5C</c>), so all three are built.</summary>
    [InstallFact]
    public void Level6asImpsBuildItsThreeBarricadesFromTheCratesItPlaces()
    {
        (GameDatabase db, WorldState world) = Start("Level6a");
        ThingProjection.Place(world, db, GameDatabaseLoader.LoadCampaignThings(Dk2InstallGate.Path, "Level6a")!);
        ObjectState[] crates = [.. world.Objects.Where(o => world.TileAtIndex(o.TileIndex).OwnerPlayerId == Keeper
            && (db.ObjectById(o.ObjectTypeId)!.Flags & ObjectFlags.TypeCrate) == ObjectFlags.TypeCrate)];
        DoorState[] barricades = [.. world.Doors.Where(d => d.PlayerId == Keeper && d.UnderConstruction && d.X == 44)];
        Assert.Equal(3, crates.Length);
        Assert.All(crates, c => Assert.Equal(PlayerIds.Neutral, c.OwnerPlayerId));
        Assert.Equal(3, barricades.Length);

        new GameSimulation(db, world, 7, SimulationSystems.Default()).Run(100);

        Assert.All(crates, c => Assert.Null(world.ObjectById(c.Id)));
        Assert.All(barricades, d => Assert.False(d.UnderConstruction));
    }

    private static (GameDatabase Db, WorldState World) Start(string level)
    {
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, level);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, level)!;
        return (db, WorldState.FromMap(db, map, [0, 1, 2, 3, 4, 5, 6], fogOfWarEnabled: true));
    }
}
