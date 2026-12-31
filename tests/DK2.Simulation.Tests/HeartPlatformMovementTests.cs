// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class HeartPlatformMovementTests
{
    [Fact]
    public void NativeHeartCornerSegmentRemainsOpen()
    {
        (GameDatabase _, WorldState _, WorldSteering? steering, CreatureState _) = Setup(new TilePos(2, 6));
        // Native integrations 3→4, translated from Heart (24.5,54.5) to (6.5,6.5).
        Assert.True(steering.CanMove(new Fixed16Vector(312349, 386071),
            new Fixed16Vector(339291, 372225)));
    }

    [Theory]
    [InlineData(-1.6, 0, -0.4, 0, false)]
    [InlineData(0, -1.6, 0, -0.4, false)]
    [InlineData(1.6, 0, 0.4, 0, false)]
    [InlineData(0, 1.6, 0, 0.4, false)]
    [InlineData(-1.6, 0, 1.6, 0, false)]
    [InlineData(-1.6, 0, -1.45, 0, false)]
    [InlineData(-1.6, -1.4, 1.6, -1.4, false)]
    [InlineData(-1.6, -1.6, -1.4, -1.4, true)]
    [InlineData(-1.6, -1.6, 1.6, -1.6, true)]
    [InlineData(-1.6, 1.6, 1.6, 1.6, true)]
    [InlineData(-1.6, -1.6, -1.6, 1.6, true)]
    [InlineData(1.6, -1.6, 1.6, 1.6, true)]
    [InlineData(-1.6, -1.4, -1.4, -1.6, true)]
    [InlineData(-1.4, 0, -1.6, 0, true)]
    [InlineData(-0.4, 0, -0.6, 0, true)]
    [InlineData(-0.4, 0, -0.2, 0, false)]
    public void LiveKeepOutDiskRejectsCrossingsAndLeavesThePlatformCornersOpen(
        double x0, double y0, double x1, double y1, bool allowed)
    {
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState _) = Setup(new TilePos(2, 6));
        Assert.Equal(allowed, steering.CanMove(Point(x0, y0), Point(x1, y1)));
        HeartRuin.Set(world, PlayerIds.FirstKeeper, true);
        steering.Refresh();
        Assert.True(steering.CanMove(Point(x0, y0), Point(x1, y1)));
    }

    [Theory]
    [InlineData(0, 0, -1.625, 0)]
    [InlineData(-0.4, 0, -1.625, 0)]
    [InlineData(0, 0.4, 0, 1.625)]
    [InlineData(1.2, 0, 1.625, 0)]
    [InlineData(0, -1.2, 0, -1.625)]
    [InlineData(-1.4, -1.4, -1.4, -1.4)]
    [InlineData(1.4, 1.4, 1.4, 1.4)]
    public void DiskDestinationsMoveToTheRimNearestThem_TheCentreToTheApproachSide(double x, double y, double rimX, double rimY)
    {
        (GameDatabase _, WorldState? world, WorldSteering? steering, CreatureState _) = Setup(new TilePos(2, 6));
        Fixed16Vector target = steering.ConstrainTarget(Point(-4, 0), Point(x, y));
        // Fixed16.Normalise is approximate: within 1/64 tile of the exact rim point.
        Assert.InRange(target.X - Point(rimX, rimY).X, -1024, 1024);
        Assert.InRange(target.Y - Point(rimX, rimY).Y, -1024, 1024);
        HeartRuin.Set(world, PlayerIds.FirstKeeper, true);
        Assert.Equal(Point(x, y), steering.ConstrainTarget(Point(-4, 0), Point(x, y)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GoblinFinishesTheWalkAfterItsInitialEscapeModeClears(bool ruined)
    {
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState? goblin) = Setup(new TilePos(2, 6));
        HeartRuin.Set(world, PlayerIds.FirstKeeper, ruined);
        Assert.True(steering.TryRoute(goblin, new TilePos(10, 6), MoveOptions.Loose));
        (goblin.Dk2StateId, goblin.UtilityNewState) = (6, 1); // walking (6), resuming idle
        var sim = new GameSimulation(db, world, 5, [new CreatureMovementSystem()]);
        bool crossedCore = false;
        goblin.Body.EscapeStuckMode = true;
        for (int tick = 0; tick < 800 && goblin.Tile != new TilePos(10, 6); tick++)
        {
            sim.Tick(InputFrame.Empty);
            long dx = goblin.PosX - CreatureState.CentreOf(6);
            long dy = goblin.PosY - CreatureState.CentreOf(6);
            crossedCore |= dx * dx + dy * dy < KeepOut * KeepOut;
            if (!ruined)
            {
                Assert.False(crossedCore);
            }
        }
        Assert.Equal(new TilePos(10, 6), goblin.Tile);
        Assert.Equal(ruined, crossedCore);
    }

    [Fact]
    public void ForcedEscapeNearTheHeartRoundsItsKeepOutDiskAndArrives()
    {
        // DK2's escape mode walks across the platform; ours slides along the disk's rim (ADR-0830).
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState? goblin) = Setup(new TilePos(4, 6));
        Assert.True(steering.TryRoute(goblin, new TilePos(10, 6), MoveOptions.Loose));
        (goblin.Dk2StateId, goblin.UtilityNewState) = (6, 1); // walking (6), resuming idle
        var sim = new GameSimulation(db, world, 5, [new CreatureMovementSystem()]);
        for (int tick = 0; tick < 200 && goblin.Tile != new TilePos(10, 6); tick++)
        {
            goblin.Body.EscapeStuckMode = true;
            goblin.Body.PathStuckBuffer = 0x7FFF;
            sim.Tick();
            long dx = goblin.PosX - CreatureState.CentreOf(6);
            long dy = goblin.PosY - CreatureState.CentreOf(6);
            Assert.True(dx * dx + dy * dy >= KeepOut * KeepOut);
        }

        Assert.Equal(new TilePos(10, 6), goblin.Tile);
    }

    /// <summary>Object 100's half-width, 1.5 tiles, in 1/4096 units (ADR-0830).</summary>
    private const long KeepOut = Fp32.One * 3L / 2;

    private static Fixed16Vector Point(double x, double y)
    {
        return new Fixed16Vector((int)((6.5 + x) * Fixed16.One), (int)((6.5 + y) * Fixed16.One));
    }

    [Fact]
    public void ALoadedGoblinInsideThePlatformCanRouteOutwardOntoTheRim()
    {
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState? goblin) = Setup(new TilePos(6, 6));
        Assert.True(steering.TryRoute(goblin, new TilePos(10, 6), MoveOptions.Loose));
        (goblin.Dk2StateId, goblin.UtilityNewState) = (6, 1); // walking (6), resuming idle
        var sim = new GameSimulation(db, world, 5, [new CreatureMovementSystem()]);
        for (int tick = 0; tick < 400 && goblin.Tile != new TilePos(10, 6); tick++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(new TilePos(10, 6), goblin.Tile);
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(6, 5)]
    [InlineData(7, 7)]
    public void ACreatureAlreadyOnAPlatformTileWalksOffIt(int x, int y)
    {
        // The Hand no longer puts one there (ADR-0830); a body inside the disk may still leave it.
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState _) = Setup(new TilePos(2, 6));
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, PlayerIds.FirstKeeper, new TilePos(x, y));
        Assert.False(HandRules.CanDrop(world, db, PlayerIds.FirstKeeper, HandItem.Of(imp), new TilePos(x, y)));

        Assert.True(steering.TryRoute(imp, new TilePos(10, 6), MoveOptions.Loose));
        var sim = new GameSimulation(db, world, 5, [new CreatureMovementSystem()]);
        for (int tick = 0; tick < 400 && imp.Tile != new TilePos(10, 6); tick++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(new TilePos(10, 6), imp.Tile);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShoveTowardTheHeartStopsAtTheKeepOutDisk(bool ruined)
    {
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState? goblin) = Setup(new TilePos(4, 6));
        HeartRuin.Set(world, PlayerIds.FirstKeeper, ruined);
        steering.Refresh();
        goblin.PosX = CreatureState.CentreOf(4) + 1024;
        var sim = new GameSimulation(db, world, 5, [new CreatureMovementSystem()]);
        bool entered = false;
        for (int tick = 0; tick < 20; tick++)
        {
            goblin.PhysicalVelocityX = 0x4000; // a sustained shove east, through the centre
            sim.Tick();
            long dx = goblin.PosX - CreatureState.CentreOf(6), dy = goblin.PosY - CreatureState.CentreOf(6);
            entered |= dx * dx + dy * dy < KeepOut * KeepOut;
        }

        Assert.Equal(ruined, entered);
    }

    [Fact]
    public void RuiningAHeartRemovesCoreProtectionWithoutChangingTheRoutingBytes()
    {
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState? goblin) = Setup(new TilePos(2, 6));
        byte[] nativeBytes = WorldSteering.CaptureNavigationBytes(db, world);
        Assert.True(steering.TryRoute(goblin, new TilePos(6, 6), MoveOptions.ExactSpot));
        (goblin.Dk2StateId, goblin.UtilityNewState) = (6, 1); // walking (6), resuming idle
        Assert.Equal(Point(-1.625, 0), goblin.Body.PathTargetPos);
        int before = steering.Rebuilds;
        HeartRuin.Set(world, PlayerIds.FirstKeeper, true);
        steering.Refresh();
        Assert.Equal(before, steering.Rebuilds);
        Assert.Equal(nativeBytes, WorldSteering.CaptureNavigationBytes(db, world));
        Assert.Equal(DK2.Pathfinding.NavBytes.Floor, steering.NavByte(6, 6));
        Assert.True(steering.TryRoute(goblin, new TilePos(6, 6), MoveOptions.ExactSpot));
        (goblin.Dk2StateId, goblin.UtilityNewState) = (6, 1); // walking (6), resuming idle
        Assert.Equal(Point(0, 0), goblin.Body.PathTargetPos);
        var sim = new GameSimulation(db, world, 5, [new CreatureMovementSystem()]);
        for (int tick = 0; tick < 400 && !goblin.Body.PathFinished; tick++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(new TilePos(6, 6), goblin.Tile);
    }

    /// <summary>Q1856: a Heart that fell gets a new object 100 (<c>0x004DAC8C</c>), which the movement scan finds from the
    /// ruin's tiles (<c>0x004D1555</c>); its Arches, Steps and Heart are gone. A ruin the map built, or one another keeper
    /// has claimed, pushes nobody. The push is all: the keep-out of ADR-0830 is a live Heart's.</summary>
    [Theory]
    [InlineData(true, PlayerIds.FirstKeeper, 1)]
    [InlineData(false, PlayerIds.FirstKeeper, 0)]
    [InlineData(true, PlayerIds.Neutral, 0)]
    [InlineData(true, PlayerIds.FirstKeeper + 1, 0)]
    public void AFallenHeartPushesWalkersButKeepsNobodyOut(bool fell, byte owner, int pushes)
    {
        (GameDatabase? db, WorldState? world, WorldSteering? steering, CreatureState? goblin) = Setup(new TilePos(2, 6));
        HeartRuin.Set(world, PlayerIds.FirstKeeper, true);
        world.Player(PlayerIds.FirstKeeper).HeartDiedTick = new GameTick(fell ? 9 : 0);
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 4; x <= 8; x++)
            {
                world.Tile(x, y).OwnerPlayerId = owner;
            }
        }

        steering.Refresh();
        Assert.True(steering.CanMove(Point(-1.6, 0), Point(1.6, 0)));
        Assert.False(steering.InsideHeartKeepOut(CreatureState.CentreOf(6), CreatureState.CentreOf(6)));
        var obstacles = new List<DK2.Simulation.Steering.SteeringObstacle>();
        steering.CollectObstacles(Point(0, 0), 1 << 16, obstacles);
        Assert.Equal(pushes, obstacles.Count);
        Assert.All(obstacles, o => Assert.Equal((Point(0, 0), 3 << 15), (o.Pos, o.Size)));

        // The eight tiles round the centre can be walked to; on a level the centre keeps the builder's lava byte
        // (0x004DBB65, HeartCentreRouteOnRealDataTests), which this map lacks.
        Assert.True(steering.TryRoute(goblin, new TilePos(5, 6), MoveOptions.Loose));
        (goblin.Dk2StateId, goblin.UtilityNewState) = (6, 1); // walking (6), resuming idle
        var sim = new GameSimulation(db, world, 5, [new CreatureMovementSystem()]);
        for (int tick = 0; tick < 400 && goblin.Tile != new TilePos(5, 6); tick++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(new TilePos(5, 6), goblin.Tile);
    }

    private static (GameDatabase, WorldState, WorldSteering, CreatureState) Setup(TilePos from)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(),
            [(byte)0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        for (int y = 2; y <= 10; y++)
        {
            for (int x = 2; x <= 10; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = PlayerIds.FirstKeeper;
                if (x >= 4 && x <= 8 && y >= 4 && y <= 8)
                {
                    RoomRules.Place(db, ref tile, db.Room(RoomTypeId.DungeonHeart), PlayerIds.FirstKeeper);
                }
            }
        }

        var steering = new WorldSteering(db, world);
        steering.Refresh();
        CreatureState goblin = world.SpawnCreature(db, 7, PlayerIds.FirstKeeper, from);
        return (db, world, steering, goblin);
    }
}
