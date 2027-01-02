// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class ChickenMovementTests
{
    /// <summary>A Hatchery's floor, an eighth of a tile lower than a path's.</summary>
    private const int HatcheryFloor = 0xE00;

    private static (GameDatabase Db, WorldState World, ObjectState Chicken) HatchBird()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Hatchery), PlayerIds.FirstKeeper);
            }
        }

        ObjectState egg = world.SpawnObject(db, HatcheryRules.EggObjectId, PlayerIds.FirstKeeper, 2 * world.Width + 2);
        egg.PosX = egg.PosY = CreatureState.CentreOf(2);
        return (db, world, HatcheryRules.Hatch(world, db, egg));
    }

    [Fact]
    public void OwnedHatcheryRegistrationDisablesEscapeAndRetainsCapacityOutsideTheRoom()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Tick();
        Assert.False(chicken.ChickenCanEscape);
        chicken.TileIndex = 6 * world.Width + 6;
        chicken.PosX = chicken.PosY = CreatureState.CentreOf(6);
        RoomInstance room = RoomIndex.RoomAt(world, db, 2 * world.Width + 2)!;
        Assert.Equal(1, HatcheryRules.Flock(world, room));
        Assert.Equal(1, HatcheryRules.Birds(world, room));
    }

    /// <summary>A bird is hatched no lower than its floor, at its egg's height when that is higher (<c>0x004A1D6C</c>,
    /// <c>0x004B5243</c>), and its steps bring it down to the floor (<c>0x0049FB5D</c>).</summary>
    [Theory]
    [InlineData(0, HatcheryFloor)]
    [InlineData(Fp32.One + 0x300, Fp32.One + 0x300)]
    public void AHatchedBirdStandsOnItsFloorOrAtItsEggsHeight_AndWalksOnTheFloor(int eggZ, int expected)
    {
        (GameDatabase? db, WorldState? world, ObjectState? _) = HatchBird();
        ObjectState egg = world.SpawnObject(db, HatcheryRules.EggObjectId, PlayerIds.FirstKeeper, 2 * world.Width + 2);
        egg.PosZ = eggZ;
        ObjectState chicken = HatcheryRules.Hatch(world, db, egg);
        Assert.Equal(expected, chicken.PosZ);

        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        (int x, int y) = (chicken.PosX, chicken.PosY);
        for (int i = 0; i < 400 && chicken.PosZ != HatcheryFloor; i++)
        {
            sim.Tick();
        }

        Assert.Equal(HatcheryFloor, chicken.PosZ);
        Assert.True(eggZ == 0 || (x, y) != (chicken.PosX, chicken.PosY));
    }

    /// <summary>A bird its Hatchery holds keeps its health (DieOverTimeIfNotInRoom, ADR-0650).</summary>
    [Fact]
    public void ARegisteredBirdDoesNotDecay()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Run(20);
        Assert.True(chicken.HatcheryRoomAnchorTileIndex >= 0);
        Assert.Equal(db.ObjectById(HatcheryRules.ChickenObjectId)!.Hp, chicken.Health);
    }

    [Fact]
    public void SuccessfulHandLiftReleasesRegisteredHatcheryCapacity()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, 42, [new HandSystem(), new ChickenMovementSystem()]);
        sim.Tick();
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(PlayerIds.FirstKeeper, chicken.Id)));
        Assert.True(chicken.InHand);
        Assert.True(chicken.ChickenCanEscape);
        Assert.Equal(0, HatcheryRules.Birds(world, RoomIndex.RoomAt(world, db, 2 * world.Width + 2)!));
    }

    /// <summary>The hand's lift sets <c>+0x146</c> bit 0x10 (<c>0x004C0D17</c>), which skips <c>Object_Update</c>'s
    /// decay, and landing clears it (<c>0x0049EFBF</c>): a held bird, out of its room, keeps its health.</summary>
    [Fact]
    public void AHeldBirdDoesNotDecay()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, 42, [new HandSystem(), new ChickenMovementSystem()]);
        sim.Tick();
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(PlayerIds.FirstKeeper, chicken.Id)));
        Assert.Equal(-1, chicken.HatcheryRoomAnchorTileIndex);
        int health = chicken.Health;
        sim.Run(20);
        Assert.True(chicken.InHand);
        Assert.Equal(health, chicken.Health);
    }

    [Fact]
    public void ASpawnedBirdStartsAtItsRequestedTileCentre()
    {
        (GameDatabase? db, WorldState? world, ObjectState _) = HatchBird();
        ObjectState chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId,
            PlayerIds.FirstKeeper, 6 * world.Width + 5);
        Assert.Equal(CreatureState.CentreOf(5), chicken.PosX);
        Assert.Equal(CreatureState.CentreOf(6), chicken.PosY);
    }

    [Theory]
    [InlineData(HatcheryRules.ChickenObjectId)]
    [InlineData(HatcheryRules.EggObjectId)]
    public void AMapPlacedBirdStartsAtItsPlacedTileCentre(byte type)
    {
        (GameDatabase? db, WorldState? world, ObjectState _) = HatchBird();
        ThingProjection.Place(world, db,
        [
            new ObjectThing(new byte[24])
            {
                X = 5, Y = 6, ObjectId = type, PlayerId = PlayerIds.FirstKeeper,
                Unknown_0008 = new byte[4],
            },
        ]);
        ObjectState bird = world.Objects.Last();
        Assert.Equal(CreatureState.CentreOf(5), bird.PosX);
        Assert.Equal(CreatureState.CentreOf(6), bird.PosY);
    }

    [Fact]
    public void ACapacityRefusedChickenStillRoamsAndRetainsEscapeEligibility()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        for (int i = 0; i < 9; i++)
        {
            ObjectState newer = world.SpawnObject(db, HatcheryRules.ChickenObjectId,
                PlayerIds.FirstKeeper, chicken.TileIndex);
            newer.ProcessState = (byte)ChickenProcess.Hatchery;
        }
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Tick();
        Assert.Equal(9, world.Objects.Count(o => o.HatcheryRoomAnchorTileIndex >= 0));
        Assert.Equal(-1, chicken.HatcheryRoomAnchorTileIndex);
        Assert.True(chicken.ChickenCanEscape);
        Assert.Equal((byte)ChickenProcess.Moving, chicken.ProcessState);
    }

    [Fact]
    public void NorthWestRoomGrowthPreservesRegisteredCapacityAndEscapeEligibility()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Tick();
        int anchor = chicken.HatcheryRoomAnchorTileIndex;
        RoomRules.Place(db, ref world.Tile(1, 0), db.Room(RoomTypeId.Hatchery), PlayerIds.FirstKeeper);
        sim.Tick();
        Assert.Equal(anchor, chicken.HatcheryRoomAnchorTileIndex);
        Assert.False(chicken.ChickenCanEscape);
        Assert.Equal(1, HatcheryRules.Birds(world, RoomIndex.RoomAt(world, db, 1)!));
    }

    [Fact]
    public void LosingTheRegisteredRoomAnchorReleasesTheChicken()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Tick();
        world.TileAtIndex(chicken.HatcheryRoomAnchorTileIndex).TerrainId = Dk2TerrainFixture.ClaimedPath;
        sim.Tick();
        Assert.Equal(-1, chicken.HatcheryRoomAnchorTileIndex);
        Assert.True(chicken.ChickenCanEscape);
    }

    [Fact]
    public void AHatchedChickenWalksAcrossItsOwnedRoomInsteadOfRemainingAtItsEgg()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, seed: 42, SimulationSystems.Default());
        var positions = new HashSet<(int, int)>();
        for (int i = 0; i < 120; i++)
        {
            sim.Tick();
            positions.Add((chicken.PosX, chicken.PosY));
            Assert.Equal((chicken.PosY >> 12) * world.Width + (chicken.PosX >> 12), chicken.TileIndex);
            Assert.Equal(chicken.TileIndex, chicken.TileLink.TileIndex);
            Assert.Equal(RoomTypeId.Hatchery, db.RoomByTerrain(world.TileAtIndex(chicken.TileIndex).TerrainId)!.TypeId);
        }
        Assert.True(positions.Count > 20, $"Only {positions.Count} positions were visited.");
    }

    [Fact]
    public void TurningConsumesTicksWithoutAdvancingTheMovementCountdown()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        chicken.ProcessState = (byte)ChickenProcess.Moving;
        chicken.MoveFlags = ObjectMoveFlags.Turning;
        chicken.MoveTicksRemaining = 3;
        chicken.MoveDestinationX = chicken.PosX + 1024;
        chicken.MoveDestinationY = chicken.PosY;
        chicken.MoveVelocityX = 256;
        chicken.MoveResumeState = (byte)ChickenProcess.Reaction;
        int initialX = chicken.PosX;
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Tick();
        Assert.Equal(256, chicken.Heading);
        Assert.Equal(3, chicken.MoveTicksRemaining);
        Assert.Equal(initialX, chicken.PosX);
        sim.Tick();
        Assert.Equal(512, chicken.Heading);
        Assert.Equal(2, chicken.MoveTicksRemaining);
        Assert.Equal(initialX + 256, chicken.PosX);
        sim.Run(2);
        Assert.Equal(initialX + 1024, chicken.PosX);
        Assert.Equal((byte)ChickenProcess.Reaction, chicken.ProcessState);
        Assert.Equal(0, chicken.ProcessAgeTicks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeldOrCarriedChickenDoesNotRunItsProcess(bool carried)
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        if (carried)
        {
            chicken.CarriedByCreatureId = 17;
        }
        else
        {
            chicken.InHand = true;
        }

        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        int x = chicken.PosX, y = chicken.PosY;
        sim.Run(30);
        Assert.Equal(x, chicken.PosX);
        Assert.Equal(y, chicken.PosY);
        Assert.Equal(0, chicken.ProcessAgeTicks);
        Assert.Equal((byte)ChickenProcess.Hatchery, chicken.ProcessState);
        Assert.False(chicken.TileLink.IsLinked);
    }

    [Fact]
    public void TheRoomSearchRejectsCoopObstacleTilesButNotOtherBirds()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        foreach (TilePos tile in new[] { new TilePos(2, 1), new TilePos(3, 2), new TilePos(2, 3) })
        {
            world.SpawnObject(db, HatcheryRules.CoopObjectId, PlayerIds.FirstKeeper, tile.Y * world.Width + tile.X);
        }

        world.SpawnObject(db, HatcheryRules.ChickenObjectId, PlayerIds.FirstKeeper, 2 * world.Width + 1);
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Tick();
        Assert.Equal(1, chicken.MoveDestinationX >> 12);
        Assert.Equal(2, chicken.MoveDestinationY >> 12);
        Assert.InRange(chicken.MoveDestinationX & 0xFFF, 0x500, 0xEFF);
        Assert.InRange(chicken.MoveDestinationY & 0xFFF, 0x500, 0xAFF);
    }

    [Fact]
    public void ReactionWaitsForItsCountdownBeforeSelectingAnotherRoomPoint()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        chicken.ProcessState = (byte)ChickenProcess.Reaction;
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        // The level start's rebuild draws once for each coop it places (ADR-0672) before the reaction draws.
        var expected = new SimRandom(42);
        int coops = world.Objects.Count(o => o.ObjectTypeId == HatcheryRules.CoopObjectId);
        for (int i = 0; i < coops; i++)
        {
            expected.NextInt(4);
        }

        int countdown = expected.NextInt(16) + 8;
        sim.Tick();
        Assert.Equal(countdown - 1, chicken.ChickenReactionTicks);
        sim.Run(countdown - 1);
        Assert.Equal(0, chicken.ChickenReactionTicks);
        Assert.Equal((byte)ChickenProcess.Reaction, chicken.ProcessState);
        sim.Tick();
        Assert.Equal((byte)ChickenProcess.Hatchery, chicken.ProcessState);
        Assert.Equal(0, chicken.ProcessAgeTicks);
    }

    [Fact]
    public void AMovingChickenRoundTripsAndContinuesWithTheSameRandomStream()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Run(5);
        Assert.Equal((byte)ChickenProcess.Moving, chicken.ProcessState);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, [new ChickenMovementSystem()]);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        for (int i = 0; i < 300; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    [Fact]
    public void EveryChickenMovementFieldContributesToItsStateHash()
    {
        (GameDatabase _, WorldState _, ObjectState? chicken) = HatchBird();
        var changes = new Action<ObjectState>[]
        {
            c => c.Heading++, c => c.ProcessAgeTicks++, c => c.ChickenCanEscape = false,
            c => c.HatcheryRoomAnchorTileIndex++,
            c => c.ChickenScared = true, c => c.ChickenReactionTicks++, c => c.MoveResumeState++,
            c => c.MoveDestinationX++, c => c.MoveDestinationY++, c => c.MoveVelocityX++,
            c => c.MoveVelocityY++, c => c.MoveTicksRemaining++, c => c.MoveFlags = ObjectMoveFlags.Turning,
        };
        foreach (Action<ObjectState> change in changes)
        {
            var before = Hash64.Start();
            chicken.HashInto(ref before);
            change(chicken);
            var after = Hash64.Start();
            chicken.HashInto(ref after);
            Assert.NotEqual(before.Value, after.Value);
        }
    }

    [Theory]
    [InlineData(4096, 0, 15)]
    [InlineData(4097, 0, 16)]
    [InlineData(4096, 4096, 21)]
    public void MovementCountUsesTheSquaredDistanceQuotientAndRemainder(int dx, int dy, int expectedTicks)
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var starter = new ProcessProbe(context =>
            Assert.True(ChickenMovementRules.StartMove(context, chicken,
                new ObjectMovePoint(new Fp32(chicken.PosX + dx), new Fp32(chicken.PosY + dy)),
                ChickenProcess.Reaction, default, interruptible: true)));
        var sim = new GameSimulation(db, world, 42, [starter]);
        sim.Tick();
        Assert.Equal(expectedTicks, chicken.MoveTicksRemaining);
        Assert.Equal(ObjectMoveFlags.Turning | ObjectMoveFlags.Interruptible, chicken.MoveFlags);
        Assert.Equal(256, ChickenMovementRules.RuntimeSpeed(db.ObjectById(HatcheryRules.ChickenObjectId)!));
    }

    // 0x0049CEC0 passes over a creature above its floor word (+0x22 > +0x26): one still falling to a lower floor.
    [Theory]
    [InlineData(false, false, true, 0)]
    [InlineData(true, false, false, 0)]
    [InlineData(false, true, false, 0)]
    [InlineData(false, false, false, 1)]
    [InlineData(false, false, true, 0, true)]   // no flying test: a flier on its floor word is escaped
    public void AReactionEscapesAGroundedCreatureButNotAWorkerOrAScaredChicken(
        bool worker, bool scared, bool escapes, int aboveFloor, bool flies = false)
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        CreatureDef def = db.Creatures.Values.First(c => c.Flags.HasFlag(CreatureFlags.IsWorker) == worker
            && !c.Flags.HasFlag(CreatureFlags.CanFly));
        if (flies)
        {
            db = new GameDatabase(db.Terrain.Values, db.Rooms.Values,
                db.Creatures.Values.Select(c => c.CreatureId == def.CreatureId ? c with { Flags = c.Flags | CreatureFlags.CanFly } : c),
                db.Variables, objects: db.Objects.Values);
        }

        CreatureState creature = world.SpawnCreature(db, def.CreatureId, PlayerIds.FirstKeeper, new TilePos(2, 2));
        creature.PosX -= 256;
        creature.PosZ = FloorHeightRules.RelativeAt(world, db, creature.PosX, creature.PosY) + aboveFloor;
        chicken.ProcessState = (byte)ChickenProcess.Reaction;
        chicken.ProcessAgeTicks = 1;
        chicken.ChickenReactionTicks = 7;
        chicken.ChickenScared = scared;
        chicken.MoveFlags = ObjectMoveFlags.Interruptible;
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        sim.Tick();
        Assert.Equal(escapes ? (byte)ChickenProcess.Moving : (byte)ChickenProcess.Reaction, chicken.ProcessState);
        Assert.Equal(escapes ? 7 : 6, chicken.ChickenReactionTicks);
        if (escapes)
        {
            Assert.Equal(chicken.PosX + 2048, chicken.MoveDestinationX);
            Assert.Equal(512, chicken.MoveVelocityX);
            Assert.Equal((byte)ChickenProcess.Reaction, chicken.MoveResumeState);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(128)]
    public void ASubQuantumMovementSpeedIsRejectedInsteadOfDividingSilently(int fileSpeed)
    {
        (GameDatabase? originalDb, WorldState? world, ObjectState? chicken) = HatchBird();
        var db = new GameDatabase(originalDb.Terrain.Values, originalDb.Rooms.Values,
            originalDb.Creatures.Values, originalDb.Variables,
            objects: originalDb.Objects.Values.Select(o => o.ObjectId == HatcheryRules.ChickenObjectId
                ? o with { Speed = new Fp32(fileSpeed) } : o));
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        DivideByZeroException error = Assert.Throws<DivideByZeroException>(() => sim.Tick());
        Assert.Contains("fixed-point square", error.Message);
    }

    [Fact]
    public void AnOutOfMapChickenPositionReportsTheMovementInvariant()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        chicken.PosX = -1;
        var sim = new GameSimulation(db, world, 42, [new ChickenMovementSystem()]);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => sim.Tick());
        Assert.Contains("outside the map", error.Message);
    }

    [Fact]
    public void TheNewestChickenConsumesTheFirstRoomDestinationDraws()
    {
        (GameDatabase? db, WorldState? referenceWorld, ObjectState? reference) = HatchBird();
        new GameSimulation(db, referenceWorld, 42, [new ChickenMovementSystem()]).Tick();
        (GameDatabase _, WorldState? world, ObjectState? older) = HatchBird();
        ObjectState egg = world.SpawnObject(db, HatcheryRules.EggObjectId, PlayerIds.FirstKeeper, older.TileIndex);
        egg.PosX = older.PosX;
        egg.PosY = older.PosY;
        ObjectState newer = HatcheryRules.Hatch(world, db, egg);
        new GameSimulation(db, world, 42, [new ChickenMovementSystem()]).Tick();
        Assert.Equal(reference.MoveDestinationX, newer.MoveDestinationX);
        Assert.Equal(reference.MoveDestinationY, newer.MoveDestinationY);
    }

    [Theory]
    [InlineData(RoomTypeId.Hatchery, 6)]
    [InlineData(RoomTypeId.Prison, 3)]
    [InlineData(RoomTypeId.Treasury, 5)]
    public void DroppingAMovingChickenSelectsItsLandingRoomInsteadOfResumingTheOldDestination(RoomTypeId room, int expectedProcess)
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var landing = new TilePos(6, 6);
        RoomRules.Place(db, ref world.Tile(landing), db.Room(room), PlayerIds.FirstKeeper);
        chicken.ProcessState = (byte)ChickenProcess.Moving;
        chicken.ProcessAgeTicks = 30;
        chicken.MoveDestinationX = chicken.PosX + 128;
        chicken.MoveDestinationY = chicken.PosY;
        chicken.MoveTicksRemaining = 1;
        var sim = new GameSimulation(db, world, 42, [new HandSystem(), new ObjectMovementSystem()]);
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(PlayerIds.FirstKeeper, chicken.Id)));
        Assert.True(chicken.InHand);
        sim.Tick(InputFrame.Of(new DropCommand(PlayerIds.FirstKeeper, landing)));
        sim.Run(2);
        Assert.False(chicken.InHand);
        Assert.Equal(expectedProcess, chicken.ProcessState);
        Assert.Equal(0, chicken.ProcessAgeTicks);
        Assert.Equal(CreatureState.CentreOf(landing.X), chicken.PosX);
        Assert.Equal(CreatureState.CentreOf(landing.Y), chicken.PosY);
    }

    [Fact]
    public void AChickenDroppedOnFloorNeverSnapsBackToItsPrePickupDestination()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        var landing = new TilePos(6, 6);
        world.Tile(landing).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(landing).OwnerPlayerId = PlayerIds.FirstKeeper;
        chicken.ProcessState = (byte)ChickenProcess.Moving;
        chicken.MoveDestinationX = chicken.PosX + 128;
        chicken.MoveDestinationY = chicken.PosY;
        chicken.MoveTicksRemaining = 1;
        var sim = new GameSimulation(db, world, 42, [new HandSystem(), new ChickenMovementSystem()]);
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(PlayerIds.FirstKeeper, chicken.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(PlayerIds.FirstKeeper, landing)));
        sim.Run(20);
        // The landing is boxed in by rock and gems, so its process 10 finds no side (ADR-0647) and the bird
        // cycles through 10, 0 and 6 where it landed.
        Assert.NotEqual((byte)ChickenProcess.Moving, chicken.ProcessState);
        Assert.Equal(CreatureState.CentreOf(landing.X), chicken.PosX);
        Assert.Equal(CreatureState.CentreOf(landing.Y), chicken.PosY);
        Assert.Equal(landing.Y * world.Width + landing.X, chicken.TileLink.TileIndex);
    }

    [Fact]
    public void ARefusedDropKeepsTheMovingChickenSuspendedInTheHand()
    {
        (GameDatabase? db, WorldState? world, ObjectState? chicken) = HatchBird();
        chicken.ProcessState = (byte)ChickenProcess.Moving;
        chicken.ProcessAgeTicks = 17;
        chicken.MoveTicksRemaining = 1;
        var sim = new GameSimulation(db, world, 42, [new HandSystem(), new ChickenMovementSystem()]);
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(PlayerIds.FirstKeeper, chicken.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(PlayerIds.FirstKeeper, new TilePos(6, 6))));
        Assert.True(chicken.InHand);
        Assert.Equal((ObjectLandingRules.HeldState, 0), (chicken.ProcessState, chicken.ProcessAgeTicks));   // the lift's (0x004C0CB0)
        Assert.Equal(1, chicken.MoveTicksRemaining);
        Assert.False(chicken.TileLink.IsLinked);
    }

    private sealed class ProcessProbe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _action;

        public ProcessProbe(Action<SimulationContext> action)
        {
            _action = action;
        }

        public string Name
        {
            get
            {
                return "ProcessProbe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _action(context);
        }
    }
}
