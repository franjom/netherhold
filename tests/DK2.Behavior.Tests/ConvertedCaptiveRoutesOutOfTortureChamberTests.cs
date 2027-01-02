// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Navigation;
using DK2.Simulation.Players;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>
/// Diagnosis of the Level 6a "converted hero never leaves its device" symptom. The Torture Chamber
/// (36..38, 14..17) is sealed by two authored doors, 17 at (37,18) and 18 at (35,16), both player 3's
/// and loaded locked (lock mode 3 from authored flag bit 0, 0x00521130). A convert is player 3's, so
/// the walk to a hatchery (MoveOptions.Loose, bit 0x80) meets a locked own door, which the cost
/// function refuses (MeshRouter.DoorPassable). The start tile, the device and the mover's profile
/// are not at fault: the same creature routes out of every device tile once the doors are not locked.
/// </summary>
public class ConvertedCaptiveRoutesOutOfTortureChamberTests
{
    private const byte Keeper = 3;
    private static readonly TilePos Hatchery = new TilePos(37, 19);
    private static readonly TilePos[] DeviceTiles = [new TilePos(37, 14), new TilePos(37, 15), new TilePos(37, 16), new TilePos(38, 15)];

    [InstallFact]
    public void BothChamberDoorsAreAuthoredLockedAndTheKeepers()
    {
        (_, WorldState world) = Level();

        Assert.Equal((Keeper, (byte)3), (world.DoorAt(37, 18)!.PlayerId, world.DoorAt(37, 18)!.LockMode));
        Assert.Equal((Keeper, (byte)3), (world.DoorAt(35, 16)!.PlayerId, world.DoorAt(35, 16)!.LockMode));
    }

    [InstallFact]
    public void AConvertOnAnyDeviceHasNoRouteOutWhileTheChamberDoorsAreLocked()
    {
        (GameSimulation sim, WorldState world) = Level();

        foreach (TilePos device in DeviceTiles)
        {
            CreatureState convert = Convert(sim, world, device);
            Assert.False(sim.Navigation.TryRoute(convert, Hatchery, MoveOptions.Loose), $"from {device}");
        }
    }

    [InstallFact]
    public void TheSameConvertRoutesOutOfEveryDeviceTileOnceTheDoorsAreUnlocked()
    {
        (GameSimulation sim, WorldState world) = Level();
        world.DoorAt(37, 18)!.LockMode = 0;
        world.DoorAt(35, 16)!.LockMode = 0;

        foreach (TilePos device in DeviceTiles)
        {
            CreatureState convert = Convert(sim, world, device);
            Assert.True(sim.Navigation.TryRoute(convert, Hatchery, MoveOptions.Loose), $"from {device}");
        }
    }

    [InstallFact]
    public void ARouteThatPassesOwnLockedDoorsGetsOutWhileTheyAreStillLocked()
    {
        (GameSimulation sim, WorldState world) = Level();

        CreatureState convert = Convert(sim, world, new TilePos(38, 15));

        Assert.True(sim.Navigation.TryRoute(convert, Hatchery, MoveOptions.Leaving));
    }

    [InstallFact]
    public void TheKeeperSeesBothChamberDoorsLockedAndItsToggleUnlocksThem()
    {
        // Schema 12 (R76): the doors in view with their lock, and the Hand's toggle on an own one.
        (GameSimulation sim, WorldState world) = Level();
        var player = new PlayerId(Keeper);
        PlayerObservationCapture capture = new PlayerObservationBuilder(sim.Database, player)
            .Capture(world, PlayerObservationTests.Stamp(world), []);
        PlayerObservation observation = capture.Observation;
        foreach (TilePos at in new TilePos[] { new TilePos(37, 18), new TilePos(35, 16) })
        {
            Assert.Contains(new PlayerVisibleDoor(at, world.DoorAt(at.X, at.Y)!.DoorId, player, Locked: true), observation.Doors);
        }

        Assert.NotEqual(PlayerActionKinds.None, observation.Offers.Actions & PlayerActionKinds.ToggleLock);

        var adapter = new PlayerActionAdapter(sim.Database, player);
        PlayerCommand command = Assert.Single(adapter.Resolve(capture, new PlayerAction.ToggleLock(new TilePos(37, 18))).Commands);
        Assert.Equal(new LockDoorCommand(player, new TilePos(37, 18)), command);
        // No door there: nothing to toggle.
        Assert.Equal(PlayerRefusalReason.NotOffered, adapter.Resolve(capture, new PlayerAction.ToggleLock(new TilePos(36, 18))).Refusal);

        // The toggle itself is DoorSystem's (DoorNavigationTests).
    }

    private static CreatureState Convert(GameSimulation sim, WorldState world, TilePos device)
    {
        byte knight = sim.Database.CreatureByName("Knight")!.CreatureId;
        CreatureState creature = world.SpawnCreature(sim.Database, knight, Keeper, device);
        ObjectState thing = world.Objects.First(o => o.TileIndex == (device.Y * world.Width) + device.X
            && sim.Database.ObjectById(o.ObjectTypeId)!.Name == "Torture Wheel");
        RoomInstance room = RoomIndex.RoomAt(world, sim.Database, thing.TileIndex)!;
        (creature.PosX, creature.PosY) = AutoFurnitureRules.FurniturePosition(world, sim.Database, room, thing);
        return creature;
    }

    private static (GameSimulation, WorldState) Level()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, "Level6a");
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "Level6a")!;
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, "Level6a")!;
        var world = WorldState.FromMap(db, map, players.Select(p => p.PlayerId), fogOfWarEnabled: false);
        ThingProjection.Place(world, db, GameDatabaseLoader.LoadCampaignThings(install, "Level6a")!);
        var sim = new GameSimulation(db, world, 1, [new LevelPlacedCreatureSystem()]);
        sim.Tick();
        return (sim, world);
    }
}
