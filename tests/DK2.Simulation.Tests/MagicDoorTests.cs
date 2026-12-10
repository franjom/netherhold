// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The door update's shot arm (<c>0x004A6186</c>-<c>0x004A6469</c>): a door naming a trap fires that
/// trap's shot at the first attackable enemy within two tiles it can see, pays the mana and reloads. A wall down
/// column 10 with the door in it at (10,10).</summary>
public class MagicDoorTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private const byte MagicDoorId = 4;
    private static readonly TilePos DoorTile = new TilePos(10, 10);

    private static (GameDatabase Db, WorldState World, DoorState Door) Walled(ushort noManaEffect = 0)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var magic = new DoorDef()
        {
            Name = "Magic Door", DoorId = MagicDoorId, Health = 1000, GoldCost = 1000, ManufactureRequired = 1000,
            TrapTypeId = Dk2TerrainFixture.MagicDoorTrapId,
        };
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, basis.Variables,
            basis.KeeperSpells.Values, basis.Objects.Values, basis.Doors.Values.Append(magic),
            basis.Traps.Values.Select(t => t.TrapId == Dk2TerrainFixture.MagicDoorTrapId ? t with { NoManaEffectId = noManaEffect } : t),
            basis.CreatureSpells.Values, basis.Shots.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(new TilePos(x, y)).TerrainId = x == DoorTile.X ? Dk2TerrainFixture.Rock : Dk2TerrainFixture.DirtPath;
            }
        }
        ref TileState at = ref world.Tile(DoorTile);
        at.TerrainId = Dk2TerrainFixture.ClaimedPath;
        at.OwnerPlayerId = Keeper;
        ThingProjection.Place(world, db, [new DoorThing(new byte[20])
            { X = DoorTile.X, Y = DoorTile.Y, PlayerId = Keeper, DoorId = MagicDoorId, Unknown_0011 = new byte[3] }]);
        world.Player(Keeper).Mana = 10000;
        return (db, world, world.Doors[0]);
    }

    private static CreatureState Enemy(GameDatabase db, WorldState world, int x, int y, byte owner = Rival, bool attackable = true)
    {
        CreatureState creature = world.SpawnCreature(db, Dk2TerrainFixture.Goblin().CreatureId, owner, new TilePos(x, y));
        creature.Attackable = attackable;
        return creature;
    }

    private static (GameSimulation Sim, ListEventSink Sink) Sim(GameDatabase db, WorldState world)
    {
        Dk2TerrainFixture.SetKnownIdentities(world);
        // The default order: the open decision, the shots, then the doors' list with the shot arm.
        var sim = new GameSimulation(db, world, 1, [new DoorSystem(), new ShotSystem(), new DoorHealthSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }

    [Fact]
    public void AClosedMagicDoorShootsAnEnemyWithinTwoTilesPaysAndReloads()
    {
        (GameDatabase db, WorldState world, DoorState door) = Walled();
        CreatureState enemy = Enemy(db, world, 12, 10);
        (GameSimulation sim, _) = Sim(db, world);
        TrapDef trap = db.Traps[Dk2TerrainFixture.MagicDoorTrapId];

        sim.Tick();
        ShotState shot = Assert.Single(world.Shots);
        Assert.Equal(trap.ShotTypeId, shot.ShotTypeId);
        Assert.Equal(Keeper, shot.OwnerPlayerId);
        Assert.Equal(enemy.Id, shot.TargetId);
        Assert.Equal(trap.ShotData1, shot.Data1);
        Assert.Equal(10000 - trap.ManaCostToFire, world.Player(Keeper).Mana);
        Assert.Equal(trap.ManaCostToFire, world.Player(Keeper).OneShotManaSpent);
        long reload = 1 + SimulationTiming.LoaderFixedSecondsToTicks(trap.RechargeSecondsRaw);
        Assert.Equal(reload, door.ShotReadyTurn);
        // Made in the doors' list, after the shots': it has not moved yet. Raised 0x800 over ordinary floor.
        Assert.Equal(CreatureState.CentreOf(DoorTile.X), shot.PosX);
        Assert.Equal(0x800, shot.PosZ);
    }

    /// <summary>The gate is the turn at or past the stamp: the next shot comes on the reload's own turn.</summary>
    [Fact]
    public void TheNextShotComesOnTheReloadsTurn()
    {
        (GameDatabase db, WorldState world, DoorState door) = Walled();
        Enemy(db, world, 12, 10);
        (GameSimulation sim, ListEventSink sink) = Sim(db, world);
        sim.Tick();
        long reload = door.ShotReadyTurn;
        int Fired()
        {
            return sink.Events.Count(e => e.Kind == "door_fired");
        }

        // Ticks 1 .. reload - 2 are DK2 turns 2 .. reload - 1.
        for (long tick = 1; tick < reload - 1; tick++)
        {
            sim.Tick();
        }
        Assert.Equal(1, Fired());
        sim.Tick();   // DK2 turn == reload
        Assert.Equal(2, Fired());
    }

    [Fact]
    public void ASolidTileBetweenHidesTheEnemy()
    {
        (GameDatabase db, WorldState world, _) = Walled();
        Enemy(db, world, 12, 10);
        world.Tile(new TilePos(11, 10)).TerrainId = Dk2TerrainFixture.Rock;
        (GameSimulation sim, _) = Sim(db, world);

        sim.Tick();
        Assert.Empty(world.Shots);
    }

    /// <summary><c>0x00453A50</c> returns the first foreign creature in the tile's chain; if it is not attackable
    /// the tile fails, whatever stands behind it.</summary>
    [Theory]
    [InlineData(false, true, true)]    // the newer, first in the chain, is attackable
    [InlineData(true, false, false)]   // the newer is not, so the attackable one behind it is never reached
    public void OnlyTheTilesFirstForeignCreatureCounts(bool olderAttackable, bool newerAttackable, bool fires)
    {
        (GameDatabase db, WorldState world, _) = Walled();
        Enemy(db, world, 12, 10, attackable: olderAttackable);
        Enemy(db, world, 12, 10, attackable: newerAttackable);   // linked later, so first in the chain
        (GameSimulation sim, _) = Sim(db, world);

        sim.Tick();
        Assert.Equal(fires ? 1 : 0, world.Shots.Count);
    }

    [Fact]
    public void AnOpenDoorHoldsItsFire()
    {
        (GameDatabase db, WorldState world, DoorState door) = Walled();
        Enemy(db, world, 12, 10);
        door.LockPickTicks = 10;   // held open
        (GameSimulation sim, _) = Sim(db, world);

        sim.Tick();
        Assert.Empty(world.Shots);
        Assert.Equal(0, door.ShotReadyTurn);
    }

    [Fact]
    public void ShortOfManaTheDoorAsksForItsNoManaEffectAndDoesNotReload()
    {
        (GameDatabase db, WorldState world, DoorState door) = Walled(noManaEffect: 315);
        Enemy(db, world, 12, 10);
        world.Player(Keeper).Mana = 10;
        (GameSimulation sim, ListEventSink sink) = Sim(db, world);

        sim.Tick();
        Assert.Empty(world.Shots);
        Assert.Equal(0, door.ShotReadyTurn);
        Assert.Equal(10, world.Player(Keeper).Mana);
        ViewEffectRequest effect = Assert.Single(sink.Events, e => e.EffectRequest is not null).EffectRequest!.Value;
        Assert.Equal(315, effect.EffectId.Value);
        Assert.Equal(DoorTile, effect.Tile);
    }

    [Theory]
    [InlineData(13, 10, Rival, true)]                // three tiles off
    [InlineData(12, 10, Keeper, true)]               // the door's own
    [InlineData(12, 10, PlayerIds.Neutral, true)]    // the neutral player's
    [InlineData(12, 10, Rival, false)]               // not attackable
    public void NoShotWithoutAnAttackableEnemyInReach(int x, int y, byte owner, bool attackable)
    {
        (GameDatabase db, WorldState world, _) = Walled();
        Enemy(db, world, x, y, owner, attackable);
        (GameSimulation sim, _) = Sim(db, world);

        sim.Tick();
        Assert.Empty(world.Shots);
    }

    /// <summary>Rows outer, columns inner: (12,9), a row above and two columns over, is found before (11,10), in the
    /// door's row one column over; columns outer would find (11,10) first.</summary>
    [Fact]
    public void TheScanTakesRowsBeforeColumns()
    {
        (GameDatabase db, WorldState world, _) = Walled();
        Enemy(db, world, 11, 10);
        CreatureState above = Enemy(db, world, 12, 9);
        (GameSimulation sim, _) = Sim(db, world);

        sim.Tick();
        Assert.Equal(above.Id, Assert.Single(world.Shots).TargetId);
    }
}
