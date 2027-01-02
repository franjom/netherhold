// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>State 127 (0x00483B90): whom the torturer takes, where she stands and what the choice draws (Q2064, Q2065,
/// Q2066), in a 3 x 3 Torture Chamber at (7..9, 2..4) whose one floor slot is (8, 3).</summary>
public sealed class TorturerChoiceTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte GoblinId = 7;
    private static readonly TilePos Floor = new TilePos(8, 3);
    private static readonly TilePos[] Sides = [new TilePos(8, 2), new TilePos(9, 3), new TilePos(8, 4), new TilePos(7, 3)];

    private static GameDatabase Db
    {
        get
        {
            GameDatabase basis = Dk2TerrainFixture.Database();
            return new GameDatabase(basis.Terrain.Values.Select(t => t.TerrainId == Dk2TerrainFixture.ReinforcedWall
                    ? t with { Flags = t.Flags | TerrainFlags.AllowRoomWalls | TerrainFlags.Solid } : t),
                basis.Rooms.Values, basis.Creatures.Values, basis.Variables, objects: basis.Objects.Values);
        }
    }

    private static WorldState World(GameDatabase db, params TilePos[] wheels)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        for (int y = 2; y <= 4; y++)
        {
            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.TortureChamber), Keeper);
            }
        }

        foreach (TilePos at in wheels)
        {
            world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, world.TileIndex(at)).AutoPlaced = true;
        }

        return world;
    }

    private static CreatureState Victim(GameDatabase db, WorldState world, TilePos wheel)
    {
        CreatureState victim = world.SpawnCreature(db, GoblinId, Rival, wheel);
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), victim, Keeper, wheel));
        return victim;
    }

    private static CreatureState Mistress(GameDatabase db, WorldState world, TilePos at)
    {
        CreatureState mistress = world.SpawnCreature(db, Dk2TerrainFixture.MistressCreatureId, Keeper, at);
        StatePlacement.Place(mistress, TortureRules.TorturerChoosingState);
        return mistress;
    }

    /// <summary>One handler call of 127, with what the stream would have drawn next.</summary>
    private sealed class Choice : ISimulationSystem
    {
        private readonly CreatureState _mistress;

        public Choice(CreatureState mistress)
        {
            _mistress = mistress;
        }

        public string Name
        {
            get
            {
                return "Choice";
            }
        }

        public bool Stays { get; private set; }

        public int Angle { get; private set; }

        public int Draws { get; private set; }

        public void Execute(SimulationContext context)
        {
            var probe = SimRandom.Restore(context.Rng.SaveState());
            Stays = TorturerStep.Turn(context, Name, _mistress);
            var after = SimRandom.Restore(context.Rng.SaveState());
            ulong next = after.NextUInt64();
            var count = SimRandom.Restore(probe.SaveState());
            Angle = probe.NextInt(0x800);
            while (count.NextUInt64() != next)
            {
                Draws++;
            }
        }
    }

    private static (Choice Choice, ListEventSink Sink) Choose(GameDatabase db, WorldState world, CreatureState mistress, ulong seed = 42)
    {
        var choice = new Choice(mistress);
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, seed, [choice]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick();
        return (choice, sink);
    }

    private static Fixed16Vector Point(int x, int y)
    {
        return new Fixed16Vector(x << 4, y << 4);
    }

    [Theory]
    [InlineData(Keeper, false)]
    [InlineData(Rival, true)]
    public void AVictimWhippedByAnotherKeepersTorturerIsStillHers(byte whipper, bool offered)
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor);
        CreatureState victim = Victim(db, world, Floor);
        CreatureState other = world.SpawnCreature(db, Dk2TerrainFixture.MistressCreatureId, whipper, new TilePos(7, 2));
        StatePlacement.Place(other, TortureRules.TorturerWhippingState);
        other.TortureTargetTile = world.TileIndex(Floor);

        CreatureState mistress = Mistress(db, world, new TilePos(9, 4));

        Assert.Equal(offered ? victim : null, TorturerStep.UnattendedVictim(world, db, mistress));
    }

    /// <summary>0x004F2180: of two as near, the furniture put up last; on her own tile, that one whatever its order.</summary>
    [Theory]
    [InlineData(8, 3, 9)]
    [InlineData(7, 3, 7)]
    public void WithNoVictimSheTakesTheDeviceOnHerTile_ElseTheNearest_TheNewestOfEquals(int atX, int atY, int expectedX)
    {
        GameDatabase db = Db;
        WorldState world = World(db, new TilePos(7, 3), new TilePos(9, 3));
        CreatureState mistress = Mistress(db, world, new TilePos(atX, atY));

        ObjectState expected = world.Objects.Single(o => o.TileIndex == world.TileIndex(new TilePos(expectedX, 3)));

        (Choice choice, ListEventSink sink) = Choose(db, world, mistress);

        Assert.True(choice.Stays);
        Assert.Contains(sink.Events, e => e.Kind == "torturer_to_device" && e.Detail.Contains($"device={expected.Id} "));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RoundAVictimOnTheFloorSheStandsSixTenthsOfATileOffAtADrawnAngle(ulong seed)
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor);
        Victim(db, world, Floor);
        CreatureState mistress = Mistress(db, world, new TilePos(7, 2));

        (Choice choice, _) = Choose(db, world, mistress, seed);

        Assert.True(choice.Stays);
        Assert.Equal(1, choice.Draws);
        Assert.Equal((6, TortureRules.TorturerFacingState), (mistress.Dk2StateId, mistress.UtilityNewState));
        Assert.Equal(MoveOptions.TortureApproach, mistress.RouteOptions);
        double turn = choice.Angle * Math.PI / 1024;
        Fixed16Vector centre = Point(CreatureState.CentreOf(8), CreatureState.CentreOf(3));
        Assert.InRange((mistress.Body.PathTargetPos.X - centre.X) / 65536.0 - (Math.Cos(turn) * 2457 / 4096), -0.001, 0.001);
        Assert.InRange((mistress.Body.PathTargetPos.Y - centre.Y) / 65536.0 - (Math.Sin(turn) * 2457 / 4096), -0.001, 0.001);
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(1, -1, 0)]
    [InlineData(2, 0, -1)]
    [InlineData(3, 1, 0)]
    public void ByAWallSheStandsAQuarterTileInFromIt_AndDrawsNothing(int side, int dx, int dy)
    {
        GameDatabase db = Db;
        TilePos wheel = Sides[side];
        WorldState world = World(db, wheel);
        for (int i = -2; i <= 2; i++)
        {
            world.Tile(8 - (dx * 2) + (dy * i), 3 - (dy * 2) + (dx * i)).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        }

        RoomInstance chamber = RoomIndex.RoomAt(world, db, world.TileIndex(Floor))!;
        Assert.Equal(side, AutoFurnitureRules.WallSide(world, db, chamber, world.TileIndex(wheel)));
        Victim(db, world, wheel);
        CreatureState mistress = Mistress(db, world, Floor);

        (Choice choice, _) = Choose(db, world, mistress);

        Assert.Equal(0, choice.Draws);
        Assert.Equal(Point(CreatureState.CentreOf(wheel.X) + (dx * 0x400), CreatureState.CentreOf(wheel.Y) + (dy * 0x400)),
            mistress.Body.PathTargetPos);
    }

    /// <summary>A wheel on the wall hangs off its tile's centre, so the next one can be nearer; hers is still taken (0x004F224A).</summary>
    [Fact]
    public void TheDeviceOnHerOwnTileIsTakenThoughAnotherIsNearer()
    {
        GameDatabase basis = Db;
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values.Select(r => r.TypeId == RoomTypeId.TortureChamber
                ? r with { Flags = r.Flags | RoomFlags.SpecialWalls, ObjectIds = [0, 0, 0, TortureRules.WheelObjectId] } : r),
            basis.Creatures.Values, basis.Variables, objects: basis.Objects.Values);
        WorldState world = World(db, Sides[3], Floor);
        for (int y = 1; y <= 5; y++)
        {
            world.Tile(6, y).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        }

        ObjectState hers = world.Objects[0], other = world.Objects[1];
        CreatureState mistress = Mistress(db, world, Sides[3]);
        mistress.PosX = (8 << 12) - 1;
        RoomInstance chamber = RoomIndex.RoomAt(world, db, world.TileIndex(Floor))!;
        Assert.True(mistress.PosX - AutoFurnitureRules.FurniturePosition(world, db, chamber, hers).X
            > AutoFurnitureRules.FurniturePosition(world, db, chamber, other).X - mistress.PosX);

        (_, ListEventSink sink) = Choose(db, world, mistress);

        Assert.Contains(sink.Events, e => e.Kind == "torturer_to_device" && e.Detail.Contains($"device={hers.Id} "));
    }

    [Fact]
    public void OnARimTileWithNoWallTheSideIsEast()
    {
        GameDatabase db = Db;
        WorldState world = World(db, Sides[3]);
        Victim(db, world, Sides[3]);
        CreatureState mistress = Mistress(db, world, Floor);

        Choose(db, world, mistress);

        Assert.Equal(Point(CreatureState.CentreOf(7) + 0x400, CreatureState.CentreOf(3)), mistress.Body.PathTargetPos);
    }

    [Fact]
    public void OnTheVictimsOwnTileSheStillWalksToHerPlace()
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor);
        Victim(db, world, Floor);
        CreatureState mistress = Mistress(db, world, Sides[3]);
        int tile = world.TileIndex(Sides[3]);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, tile).AutoPlaced = true;
        Victim(db, world, Sides[3]);

        Choose(db, world, mistress);

        Assert.Equal((tile, 1), (mistress.TortureTargetTile, (int)mistress.Body.PathTotalCount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OfTwoVictimsSheTakesTheOneStrappedLast(bool floorLast)
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor, Sides[1]);
        CreatureState a = world.SpawnCreature(db, GoblinId, Rival, Floor), b = world.SpawnCreature(db, GoblinId, Rival, Sides[1]);
        var hooks = new StateHookContext(world, db);
        (CreatureState first, CreatureState last) = floorLast ? (b, a) : (a, b);
        Assert.True(TortureTestSetup.Strap(hooks, first, Keeper, first.Tile));
        Assert.True(TortureTestSetup.Strap(hooks, last, Keeper, last.Tile));
        CreatureState mistress = Mistress(db, world, new TilePos(7, 2));

        (_, ListEventSink sink) = Choose(db, world, mistress);

        Assert.Equal(world.TileIndex(last.Tile), mistress.TortureTargetTile);
        Assert.Contains(sink.Events, e => e.Kind == "torturer_to_victim" && e.Detail.Contains($"victim={last.Id} "));
    }

    [Fact]
    public void AVictimBeingWhippedIsPassedOver_AndOneSheCannotReachToo()
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor, Sides[1], Sides[2]);
        CreatureState oldest = Victim(db, world, Floor), middle = Victim(db, world, Sides[1]), newest = Victim(db, world, Sides[2]);
        CreatureState other = Mistress(db, world, Sides[0]);
        StatePlacement.Place(other, TortureRules.TorturerWhippingState);
        other.TortureTargetTile = world.TileIndex(newest.Tile);
        (middle.PosX, middle.PosY) = (CreatureState.CentreOf(0), CreatureState.CentreOf(0));   // in the rock round the map
        CreatureState mistress = Mistress(db, world, new TilePos(7, 2));

        Choose(db, world, mistress);

        Assert.Equal(world.TileIndex(oldest.Tile), mistress.TortureTargetTile);
    }

    [Fact]
    public void AVictimOfAnotherChamberIsNotHers()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        for (int y = 6; y <= 8; y++)
        {
            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.TortureChamber), Keeper);
            }
        }

        var far = new TilePos(8, 7);
        world.SpawnObject(db, TortureRules.WheelObjectId, Keeper, world.TileIndex(far)).AutoPlaced = true;
        Victim(db, world, far);
        CreatureState mistress = Mistress(db, world, Floor);

        Assert.Null(TorturerStep.UnattendedVictim(world, db, mistress));
        Assert.False(Choose(db, world, mistress).Choice.Stays);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void WithNobodyToWhipSheAsksTheChamberForTwoPlaces(int wheels, bool walks)
    {
        GameDatabase db = Db;
        WorldState world = World(db, [.. new[] { Floor, Sides[1] }.Take(wheels)]);
        CreatureState mistress = Mistress(db, world, new TilePos(7, 2));

        (Choice choice, _) = Choose(db, world, mistress);

        Assert.Equal(walks, choice.Stays);
        Assert.Equal(walks, mistress.TortureVoluntary);
        if (walks)
        {
            Assert.Equal((6, TortureRules.StrappingState), (mistress.Dk2StateId, mistress.UtilityNewState));
            Assert.Equal((MoveOptions)0x68, mistress.RouteOptions);
        }
    }

    [Fact]
    public void ATorturerWhoseChamberIsCapturedOnHerWayIsStrappedAsTheNewOwners()
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor);
        CreatureState mistress = world.SpawnCreature(db, Dk2TerrainFixture.MistressCreatureId, Keeper, Floor);
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), mistress, TortureRules.StrappingState));
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 7; x <= 9; x++)
            {
                world.Tile(x, y).OwnerPlayerId = Rival;
            }
        }

        Assert.True(TortureRules.TryStrapAtCurrentDevice(new StateHookContext(world, db), mistress));

        Assert.Equal((Rival, Keeper), ((byte)mistress.PrisonOwnerPlayerId, mistress.OwnerPlayerId));
    }

    [Fact]
    public void AnOwnCreatureStrappedIsBoundToItsKeeper_AndIdleClearsIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        Assert.True(TortureRules.TryStrapOwn(new StateHookContext(world, db), goblin, world.TileIndex(Floor)));
        Assert.False(PrisonRules.HasKeeperBinding(goblin));
        goblin.StateEnteredTick = -1;
        var sim = new GameSimulation(db, world, 42, [new TortureSystem(), new CombatPitSystem()]);

        sim.Tick();
        Assert.Equal((Keeper, TortureRules.TorturedState), ((byte)goblin.PrisonOwnerPlayerId, goblin.Dk2StateId));

        CreatureStateMachine.TrySetState(new StateHookContext(world, db), goblin, CreatureStateMachine.Idle);
        sim.Tick();
        Assert.False(PrisonRules.HasKeeperBinding(goblin));
    }

    [Fact]
    public void AnotherKeepersChamberIsNotWhereAnOwnCreatureOrACaptiveIsDropped()
    {
        GameDatabase db = Db;
        WorldState world = World(db, Floor);
        int tile = world.TileIndex(Floor);
        var hooks = new StateHookContext(world, db);

        Assert.False(TortureRules.TryStrapOwn(hooks, world.SpawnCreature(db, GoblinId, Rival, Floor), tile));
        Assert.False(TortureRules.TryStrap(hooks, world.SpawnCreature(db, GoblinId, Keeper, Floor), Rival, tile));
    }
}
