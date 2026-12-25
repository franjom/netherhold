// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class WhipRenderingTests
{
    private const byte RockTerrainId = 1;
    private const byte ClaimedPathTerrainId = 8;
    private const byte StandingArtSlot = 39;
    private const int CompletionLimitTicks = 32;
    private static readonly TilePos DeviceTile = new TilePos(8, 3);
    private static readonly TilePos TorturerTile = new TilePos(8, 4);

    [InstallFact]
    public void CompletedShippedWhipProjectsTheStandingMeshAndAnimationInTheSameTurn()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef[] torturers = [.. database.Creatures.Values.Where(c => c.HappyJobs.Any(j => j.Job == JobType.Torture))];
        Assert.Equal(2, torturers.Length);
        foreach (CreatureDef definition in torturers)
        {
            (GameSimulation simulation, CreatureState actor) = Start(database, definition);
            var view = new WorldView(database);
            simulation.Tick();
            Assert.Equal(IdleActionId.Whip, actor.IdleAction);
            Assert.Equal(AssetRef.ForCreature(definition.Name, AssetKind.Animation, "whipping"),
                view.Creatures(simulation.World).Single(c => c.Id == actor.Id).Animation);
            for (int i = 0; i < CompletionLimitTicks && actor.IdleAction == IdleActionId.Whip; i++) { simulation.Tick(); }
            Assert.Equal(IdleActionId.None, actor.IdleAction);
            Assert.Equal(TortureRules.TorturerFacingState, actor.Dk2StateId);
            Assert.Equal(StandingArtSlot, actor.ActionArtSlot);

            CreatureView projected = view.Creatures(simulation.World).Single(c => c.Id == actor.Id);
            var standing = AssetRef.ForCreature(definition.Name, AssetKind.Animation, "movement_idle");
            Assert.Equal(standing, projected.Animation);
            Assert.Equal(standing, projected.Mesh);
            Assert.Null(projected.AnimationPose);
        }
    }

    private static (GameSimulation Simulation, CreatureState Actor) Start(GameDatabase database, CreatureDef definition)
    {
        const int width = 16;
        const int height = 12;
        const int roomRadiusTiles = 1;
        const byte keeper = PlayerIds.FirstKeeper;
        var tiles = new MapTile[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool border = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                tiles[(y * width) + x] = new MapTile(border ? RockTerrainId : ClaimedPathTerrainId, keeper, 0, 0);
            }
        }
        var world = WorldState.FromMap(database, new LevelMap(width, height, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, keeper]);
        for (int y = DeviceTile.Y - roomRadiusTiles; y <= DeviceTile.Y + roomRadiusTiles; y++)
        {
            for (int x = DeviceTile.X - roomRadiusTiles; x <= DeviceTile.X + roomRadiusTiles; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.TortureChamber), keeper);
            }
        }
        int deviceTileIndex = world.TileIndex(DeviceTile);
        world.SpawnObject(database, TortureRules.WheelObjectId, keeper, deviceTileIndex).AutoPlaced = true;
        CreatureState victim = world.SpawnCreature(database, definition.CreatureId, keeper, DeviceTile);
        Assert.True(TortureRules.TryStrap(new StateHookContext(world, database), victim, keeper, deviceTileIndex));
        Assert.True(TortureRules.TryStrapAtCurrentDevice(new StateHookContext(world, database), victim));
        victim.StateEnteredTick = -1;
        CreatureState actor = world.SpawnCreature(database, definition.CreatureId, keeper, TorturerTile);
        actor.CurrentJob = JobType.Torture;
        actor.JobTileIndex = world.TileIndex(actor.Tile);
        actor.TortureTargetTile = deviceTileIndex;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), actor, TortureRules.TorturerFacingState));
        actor.Heading = Bearing.Of(victim.PosX - actor.PosX, victim.PosY - actor.PosY);
        return (new GameSimulation(database, world, seed: 42, SimulationSystems.Default()), actor);
    }
}
