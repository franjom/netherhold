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

/// <summary>State 187 tests the Heart's path at its first tile plus one on each axis (<c>0x004E45D0</c>). Its
/// middle carries the builder's lava byte, so a search that asked for the middle never found the Heart's gold.</summary>
public class HeartWageOnRealDataTests
{
    private const byte GoblinId = 7;

    [InstallFact]
    public void ACreatureTakesItsWageFromTheHeartWhenThereIsNoTreasury()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, "level4");
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, "level4")!;
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(install, "level4")!, players.Select(p => p.PlayerId));
        ThingProjection.Place(world, db, GameDatabaseLoader.LoadCampaignThings(install, "level4")!);
        var keeper = new PlayerId(PlayerIds.FirstKeeper);
        for (int i = 0; i < world.TileCount; i++)
        {
            world.TileAtIndex(i).GoldHeld = 0;
        }

        RoomInstance heart = Assert.Single(RoomIndex.Build(world, db),
            r => r.Definition.TypeId == RoomTypeId.DungeonHeart && r.OwnerPlayerId == keeper);
        int corner = heart.TileIndices.Min();
        world.TileAtIndex(corner).GoldHeld = 900;
        CreatureState goblin = world.SpawnCreature(db, GoblinId, keeper, world.TilePosition(corner + 4));
        goblin.WageOwed = 500;

        new GameSimulation(db, world, 42, [new CreatureMovementSystem(), new PaydaySystem(), new CreatureNeedsSystem()]).Run(200);

        Assert.Equal(0, goblin.WageOwed);
        Assert.Equal(400, world.TileAtIndex(corner).GoldHeld);
    }
}
