// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Q2122: the health ring and icon over doors and traps (0x004A6E10, 0x004AA050, 0x005953D0).</summary>
public sealed class StructureFlowersTests
{
    private const byte WoodenDoor = 1, SentryTrap = 3, JackInTheBox = 16;
    private static readonly PlayerId Me = PlayerIds.FirstKeeper;
    private static readonly PlayerId Enemy = new PlayerId(4);

    [InstallFact]
    public void AnEnemyDoorAndTrapAlwaysShowTheirRingAndIcon()
    {
        (GameDatabase db, WorldState world, DoorState door, TrapState trap) = Setup(Enemy);
        door.Health = db.Doors[WoodenDoor].Health / 2;
        IReadOnlyList<StatusFlower> shown = new StatusFlowers(db, Me).Capture(world, new GameTick(100), CreatureQueryTarget.None);

        StatusFlower onDoor = Assert.Single(shown, f => f.Structure == new StructureId(StructureKind.Door, door.Id));
        StatusFlower onTrap = Assert.Single(shown, f => f.Structure == new StructureId(StructureKind.Trap, trap.Id));
        Assert.Equal("SD-Wooden", onDoor.Centre);
        Assert.Equal("ST-Sentry", onTrap.Centre);
        Assert.Equal(StatusFlowerRules.Ring(false, door.Health, db.Doors[WoodenDoor].Health), onDoor.Ring);
        Assert.Equal(0, onTrap.Ring); // H-00, all six petals
        Assert.Equal(new Fp32(4710 + 0x800), onDoor.Height);
        Assert.Equal(new Fp32(3481 + 0x200), onTrap.Height);
        (byte red, byte green, byte blue) = ClassicKeeperPalette.Colour(Enemy);
        Assert.Equal(new StatusFlowerColour(red, green, blue), onDoor.Colour);
        Assert.False(onDoor.ExperienceArcs);

        door.Open = true;
        Assert.Contains(new StatusFlowers(db, Me).Capture(world, new GameTick(100), CreatureQueryTarget.None),
            f => f.Structure?.Kind == StructureKind.Door && f.Height == new Fp32(4710 + 0x800 + 0x898));
    }

    [InstallFact]
    public void OnesOwnShowThreeTurnsAfterTheHandOrAHealthChange()
    {
        (GameDatabase db, WorldState world, DoorState door, TrapState trap) = Setup(Me);
        var doorId = new StructureId(StructureKind.Door, door.Id);
        var trapId = new StructureId(StructureKind.Trap, trap.Id);
        var flowers = new StatusFlowers(db, Me);
        Assert.Empty(Ids(flowers, world, 100, null));
        Assert.Equal([trapId], Ids(flowers, world, 101, trapId));
        Assert.Equal([trapId], Ids(flowers, world, 103, null));
        Assert.Empty(Ids(flowers, world, 104, null));
        door.Health--;
        Assert.Equal([doorId], Ids(flowers, world, 105, null));
        Assert.Equal([doorId], Ids(flowers, world, 107, null));
        Assert.Empty(Ids(flowers, world, 108, null));
    }

    /// <summary>Outside possession a hidden trap has none for anyone, its owner included (0x004AA0CD); another keeper's plan has none; the
    /// Jack In The Box is left out (0x005954AF).</summary>
    [InstallFact]
    public void HiddenTrapsEnemyPlansAndTheJackInTheBoxHaveNone()
    {
        (GameDatabase db, WorldState world, DoorState door, TrapState trap) = Setup(Enemy);
        door.UnderConstruction = true;
        trap.Hidden = true;
        Assert.Empty(Ids(new StatusFlowers(db, Me), world, 100, null));
        Assert.DoesNotContain(new StructureId(StructureKind.Trap, trap.Id),
            Ids(new StatusFlowers(db, Enemy), world, 100, new StructureId(StructureKind.Trap, trap.Id)));

        (db, world, door, trap) = Setup(Enemy, JackInTheBox);
        Assert.Equal([new StructureId(StructureKind.Door, door.Id)], Ids(new StatusFlowers(db, Me), world, 100, null));
        world.Tile(door.X, door.Y).SecretDoor = true;
        Assert.Empty(Ids(new StatusFlowers(db, Me), world, 100, null));
    }

    [InstallFact]
    public void WhilePossessingOnlyTheOneAimedAtShows()
    {
        (GameDatabase db, WorldState world, DoorState door, TrapState trap) = Setup(Enemy);
        world.Player(Me).PossessedCreatureId = 1;
        var doorId = new StructureId(StructureKind.Door, door.Id);
        Assert.Empty(Ids(new StatusFlowers(db, Me), world, 100, null));
        Assert.Equal([doorId], Ids(new StatusFlowers(db, Me), world, 100, doorId));
    }

    /// <summary>The possession arm answers before the hidden test (0x004AA0A7, 0x004AA0CD); an enemy's hidden trap is
    /// still not drawn (0x004A9F2B).</summary>
    [InstallTheory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void APossessorAimingAtAHiddenTrapSeesOnlyTheirOwn(byte owner, bool shows)
    {
        (GameDatabase db, WorldState world, _, TrapState trap) = Setup(new PlayerId(owner));
        world.Player(Me).PossessedCreatureId = 1;
        trap.Hidden = true;
        Assert.Equal(shows, Ids(new StatusFlowers(db, Me), world, 100, new StructureId(StructureKind.Trap, trap.Id)).Length == 1);
    }

    private static StructureId[] Ids(StatusFlowers flowers, WorldState world, long turn, StructureId? hovered)
    {
        return [.. flowers.Capture(world, new GameTick(turn), CreatureQueryTarget.None, 0, hovered)
            .Where(f => f.Structure is not null).Select(f => f.Structure!.Value)];
    }

    /// <summary>A map of claimed path with walls beside the door, one finished door and one finished trap of an owner.</summary>
    private static (GameDatabase Database, WorldState World, DoorState Door, TrapState Trap) Setup(PlayerId owner, byte trapId = SentryTrap)
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        byte path = db.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId;
        byte wall = db.Terrain.Values.Single(t => t.Name == "Reinforced Wall").TerrainId;
        MapTile[] tiles = [.. Enumerable.Repeat(new MapTile(path, owner.Value, 0, 0), 81)];
        tiles[9 * 3 + 4] = tiles[9 * 5 + 4] = new MapTile(wall, owner.Value, 0, 0);
        var world = WorldState.FromMap(db, new LevelMap(9, 9, tiles), [PlayerIds.Neutral, Me.Value, Enemy.Value]);
        RoomRules.Place(db, ref world.Tile(1, 1), db.Room(RoomTypeId.Treasury), owner);
        world.Tile(1, 1).GoldHeld = 1_000_000;
        Assert.Equal(BlueprintPlacementRules.Verdict.Allowed, BlueprintPlacementRules.PlaceDoor(world, db, new TilePos(4, 4), owner, WoodenDoor));
        Assert.Equal(BlueprintPlacementRules.Verdict.Allowed, BlueprintPlacementRules.PlaceTrap(world, db, new TilePos(7, 7), owner, trapId));
        DoorState door = Assert.Single(world.Doors);
        TrapState trap = Assert.Single(world.Traps);
        door.UnderConstruction = trap.UnderConstruction = false;
        door.Health = db.Doors[door.DoorId].Health;
        trap.Health = db.Traps[trap.TrapId].Health;
        trap.Hidden = false;
        return (db, world, door, trap);
    }
}
