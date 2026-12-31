// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Contact damage (<c>0x004AC420</c>) spares a door of the shooter's own player; the shot still strikes it.</summary>
public sealed class OwnDoorShotTests
{
    private const byte ShotType = 200, WoodenDoor = 1, Keeper = PlayerIds.FirstKeeper, Rival = 4;

    [Theory]
    [InlineData(Keeper, 0, 500, false, false)]
    [InlineData(Rival, 60, 500, false, false)]
    // One killed or sold earlier in the turn still stops the shot (0x004B585C asks no health).
    [InlineData(Rival, 60, 0, false, false)]
    // An open or unbuilt one lets it by (0x004B586B, 0x004B5875).
    [InlineData(Rival, 0, 500, true, false)]
    [InlineData(Rival, 0, 0, false, true)]
    public void OnlyAnotherPlayersDoorIsHurt(byte owner, int hurt, int health, bool open, bool unbuilt)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var definition = new ShotDef(new byte[239])
        {
            Name = "Door shot", ShotId = ShotType, MeshResource = basis.Shots[4].MeshResource, Light = basis.Shots[4].Light,
            SoundCategory = "", Speed = 100, Radius = 100, Health = 5, DamageType = ShotRules.ContactDamageType,
            Flags = ShotRules.DiesOnThing,
        };
        var database = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, basis.Variables,
            objects: basis.Objects.Values, doors: basis.Doors.Values, shots: basis.Shots.Values.Append(definition));
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        ThingProjection.Place(world, database, [new DoorThing(new byte[20])
            { X = 4, Y = 4, PlayerId = owner, DoorId = WoodenDoor, Unknown_0011 = new byte[3] }]);
        DoorState door = Assert.Single(world.Doors);
        door.Health = health;
        door.Open = open;
        door.UnderConstruction = unbuilt;
        int x = CreatureState.CentreOf(4), y = CreatureState.CentreOf(4);
        ShotRules.Spawn(world, definition, Keeper, x, y, 60, 0, 0, FightTargetKind.Door, door.Id, new PlayerId(owner), -1, x, y);

        new GameSimulation(database, world, 1, [new ShotSystem()]).Tick();

        Assert.Equal(health - hurt, door.Health);
        Assert.Equal(open || unbuilt ? 1 : 0, world.Shots.Count);
    }
}
