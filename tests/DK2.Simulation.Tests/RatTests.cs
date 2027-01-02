// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class RatTests
{
    private static (GameDatabase Db, WorldState World) Prison()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        ObjectDef rat = basis.Objects.Values.First() with
        {
            Name = "Rat", ObjectId = 11, StartState = 11, Hp = 300,
            Flags = (ObjectFlags)0x210601, Speed = new Fp32(819),
        };
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values.Select(r => r.TypeId == RoomTypeId.Prison ? r with { Construction = TileConstruction.DoubleQuad } : r), basis.Creatures.Values,
            basis.Variables, objects: basis.Objects.Values.Append(rat));
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), PlayerIds.FirstKeeper);
            }
        }

        return (db, world);
    }

    [Fact]
    public void EmptyPrisonGeneratesOneRatAndStopsAtThePlayerPopulationLimit()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        var simulation = new GameSimulation(db, world, 42, [new RatSpawnSystem()]);
        for (int i = 0; i < 1000; i++)
        {
            simulation.Tick();
        }

        ObjectState rat = Assert.Single(world.Objects, o => o.ObjectTypeId == 11);
        Assert.Equal(PlayerIds.FirstKeeper, rat.OwnerPlayerId);
        Assert.Equal(0x1000, rat.PosZ);
        Assert.Equal((byte)11, rat.ProcessState);
        Assert.Empty(world.Creatures);
    }

    [Theory]
    [InlineData(PlayerStatus.Conquered)]
    [InlineData(PlayerStatus.Lost)]
    public void StampedHeartDeathAndDefeatDoNotGateAmbientRatGeneration(byte status)
    {
        (GameDatabase? db, WorldState? world) = Prison();
        ref PlayerState player = ref world.PlayerAtIndex(2);
        player.KilledByPlayerId = PlayerIds.Neutral;
        player.HeartHealth = 0;
        player.Status = status;
        var simulation = new GameSimulation(db, world, 42, [new RatSpawnSystem()]);
        for (int i = 0; i < 1000; i++)
        {
            simulation.Tick();
        }

        Assert.Single(world.Objects, rat => rat.ObjectTypeId == RatRules.RatObjectId);
    }

    [Fact]
    public void TortureTilesIncreaseThePrisonSpawnPopulation()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 5; x <= 10; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.TortureChamber), PlayerIds.FirstKeeper);
            }
        }

        GameSimulation simulation = Dk2TerrainFixture.HandFurnished(db, world, 42, [new RatSpawnSystem()]);
        for (int i = 0; i < 1000; i++)
        {
            simulation.Tick();
        }

        Assert.Equal(3, world.Objects.Count(o => o.ObjectTypeId == 11));
        Assert.All(world.Objects, rat => Assert.Equal(Dk2TerrainFixture.PrisonTerrain, world.TileAtIndex(rat.TileIndex).TerrainId));
    }

    [Fact]
    public void TortureWithoutAnyPrisonConsumesOnlyTheChanceRoll()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.TortureChamber), PlayerIds.FirstKeeper);
            }
        }

        var simulation = new GameSimulation(db, world, 42, [new RatSpawnSystem()]);
        var expected = new SimRandom(42);
        expected.NextInt(100);
        simulation.Tick();
        Assert.Equal(expected.SaveState(), simulation.Rng.SaveState());
        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == 11);
    }

    [Fact]
    public void LargePrisonStillStopsAtSixteenRats()
    {
        (GameDatabase? db, WorldState _) = Prison();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        for (int y = 1; y <= 18; y++)
        {
            for (int x = 1; x <= 18; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), PlayerIds.FirstKeeper);
            }
        }

        var simulation = new GameSimulation(db, world, 42, [new RatSpawnSystem()]);
        for (int i = 0; i < 1000; i++)
        {
            simulation.Tick();
        }

        Assert.Equal(16, world.Objects.Count(o => o.ObjectTypeId == 11));
    }

    [Fact]
    public void KeeperSpawnRunsAfterTheRatObjectPass()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        var simulation = new GameSimulation(db, world, 42, [new RatSystem(), new RatSpawnSystem()]);
        for (int i = 0; i < 1000 && world.Objects.Count == 0; i++)
        {
            simulation.Tick();
        }

        ObjectState rat = Assert.Single(world.Objects);
        Assert.Equal(300, rat.Health);
        simulation.Tick();
        Assert.Equal(299, rat.Health);
    }

    [Fact]
    public void APrisonSmallerThanNineTilesCannotGenerateRats()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        world.Tile(1, 1).TerrainId = Dk2TerrainFixture.ClaimedPath;
        var simulation = new GameSimulation(db, world, 42, [new RatSpawnSystem()]);
        (ulong S0, ulong S1, ulong S2, ulong S3) expected = simulation.Rng.SaveState();
        for (int i = 0; i < 1000; i++)
        {
            simulation.Tick();
        }

        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == 11);
        Assert.Equal(expected, simulation.Rng.SaveState());
    }

    [Fact]
    public void MovingRatSaveRestoreContinuesWithIdenticalStateAndRandomness()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        ObjectState rat = world.SpawnObject(db, RatRules.RatObjectId, PlayerIds.FirstKeeper, world.Width + 1);
        rat.Heading = 512;
        rat.Health = 117;
        var original = new GameSimulation(db, world, 42, [new ObjectMovementSystem()]);
        original.Tick();
        Assert.Equal(ObjectMovementRules.MovingProcess.Value, rat.ProcessState);
        Assert.Equal(RatRules.WanderingProcess.Value, rat.MoveResumeState);
        Assert.NotEqual(0, rat.Heading);
        Assert.True(rat.MoveTicksRemaining > 0);
        int savedX = rat.PosX, savedY = rat.PosY, savedHealth = rat.Health;
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), db, [new ObjectMovementSystem()]);
        Assert.Equal(original.StateHash(), restored.StateHash());
        ObjectState copy = Assert.Single(restored.World.Objects);
        for (int i = 0; i < 24; i++)
        {
            original.Tick();
            restored.Tick();
            Assert.Equal(original.StateHash(), restored.StateHash());
            Assert.Equal(original.Rng.SaveState(), restored.Rng.SaveState());
            Assert.Equal((rat.PosX, rat.PosY, rat.Heading, rat.Health), (copy.PosX, copy.PosY, copy.Heading, copy.Health));
            Assert.Equal((rat.ProcessState, rat.MoveResumeState, rat.MoveTicksRemaining),
                (copy.ProcessState, copy.MoveResumeState, copy.MoveTicksRemaining));
        }
        Assert.True(rat.PosX != savedX || rat.PosY != savedY);
        Assert.Equal(savedHealth - 24, rat.Health);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MixedAnimalPassUsesNewestFirstSharedRandomDraws(bool ratNewest)
    {
        (GameDatabase? db, WorldState? world) = Prison();
        ObjectState chicken;
        ObjectState rat;
        if (ratNewest)
        {
            chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, PlayerIds.FirstKeeper, world.Width + 1);
            rat = world.SpawnObject(db, 11, PlayerIds.FirstKeeper, world.Width + 1);
        }
        else
        {
            rat = world.SpawnObject(db, 11, PlayerIds.FirstKeeper, world.Width + 1);
            chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, PlayerIds.FirstKeeper, world.Width + 1);
        }
        rat.ProcessState = 11;
        chicken.ProcessState = 8;
        var draws = new Draws(ratNewest
            ? [(4, 0), (4096, 2048), (4096, 2048), (16, 1)]
            : [(16, 1), (4, 0), (4096, 2048), (4096, 2048)]);
        var simulation = new GameSimulation(db, world, new SimRandom(draws),
            SimulationSystems.Default().Where(s => s.Name is "Rat" or "ChickenMovement" or "ObjectMovement"));
        simulation.Tick();
        Assert.Equal(0, draws.Remaining);
        Assert.Equal(CreatureState.CentreOf(2), rat.MoveDestinationX);
        Assert.Equal(CreatureState.CentreOf(1), rat.MoveDestinationY);
        Assert.Equal(8, chicken.ChickenReactionTicks);
    }

    private sealed class Draws : IRandomAlgorithm
    {
        private readonly (int Bound, int Value)[] _draws;

        public Draws(params (int Bound, int Value)[] draws)
        {
            _draws = draws;
        }

        private int _index;
        public int Remaining
        {
            get
            {
                return _draws.Length - _index;
            }
        }

        public int NextInt(int exclusiveMax)
        {
            (int Bound, int Value) draw = _draws[_index++];
            Assert.Equal(draw.Bound, exclusiveMax);
            return draw.Value;
        }
        public void HashInto(ref Hash64 hash)
        {
            hash.Add(_index);
        }
    }

    [Fact]
    public void RatMovesThroughOwnedLandOutsideItsPrison()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        for (int y = 3; y <= 6; y++)
        {
            for (int x = 3; x <= 6; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = PlayerIds.FirstKeeper;
            }
        }

        ObjectState rat = world.SpawnObject(db, 11, PlayerIds.FirstKeeper, 4 * world.Width + 4);
        rat.PosX = rat.PosY = CreatureState.CentreOf(4);
        rat.ProcessState = 11;
        var simulation = new GameSimulation(db, world, 42, [new RatSystem()]);
        simulation.Tick();
        Assert.Equal((byte)9, rat.ProcessState);
        Assert.Equal((byte)11, rat.MoveResumeState);
        Assert.InRange(rat.MoveDestinationX, 3 << 12, (6 << 12) - 1);
        for (int i = 0; i < 50; i++)
        {
            simulation.Tick();
        }

        Assert.NotEqual(CreatureState.CentreOf(4), rat.PosX);
    }

    [Fact]
    public void RatCannotChooseADoubleQuadInteriorTile()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        ObjectState rat = world.SpawnObject(db, 11, PlayerIds.FirstKeeper, world.Width + 2);
        rat.PosX = CreatureState.CentreOf(2); rat.PosY = CreatureState.CentreOf(1); rat.ProcessState = 11;
        var simulation = new GameSimulation(db, world, 42, [new RatSystem()]);
        simulation.Tick();
        Assert.Equal((byte)9, rat.ProcessState);
        Assert.False((rat.MoveDestinationX >> 12) == 2 && (rat.MoveDestinationY >> 12) == 2);
    }

    [Fact]
    public void RatDisappearsWhenItsCurrentTileHasAnotherOwner()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        ObjectState rat = world.SpawnObject(db, 11, PlayerIds.FirstKeeper, world.Width + 1);
        rat.PosX = rat.PosY = CreatureState.CentreOf(1); rat.ProcessState = 11;
        world.Tile(1, 1).OwnerPlayerId = PlayerIds.Neutral;
        var simulation = new GameSimulation(db, world, 42, [new RatSystem()]);
        simulation.Tick();
        Assert.DoesNotContain(rat, world.Objects);
    }

    [Fact]
    public void RatLosesOneHealthEachTickAndExpiresAfterThreeHundredTicks()
    {
        (GameDatabase? db, WorldState? world) = Prison();
        ObjectState rat = world.SpawnObject(db, 11, PlayerIds.FirstKeeper, world.Width + 1);
        rat.PosX = rat.PosY = CreatureState.CentreOf(1); rat.ProcessState = 11;
        var simulation = new GameSimulation(db, world, 42, [new RatSystem()]);
        simulation.Tick();
        Assert.Equal(299, rat.Health);
        for (int i = 1; i < 300; i++)
        {
            simulation.Tick();
        }

        Assert.DoesNotContain(rat, world.Objects);
    }

    // One click-built Prison: the SlabChainTests fixture world (floor x1-14/y1-10, the gold at
    // (14,10)) with each tile claimed as a Prison tile by one BuildRoomCommand.At click.
    private static (GameDatabase Db, WorldState World, RoomInstance Room, TilePos[] Clicks) ClickedPrison(params TilePos[] clicks)
    {
        GameDatabase db = Prison().Db;
        WorldState world = Dk2TerrainFixture.Sellable(WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.FirstKeeper]));
        for (int y = 1; y <= 10; y++)
        {
            for (int x = 1; x <= 14; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = PlayerIds.FirstKeeper;
            }
        }

        world.Tile(14, 10).GoldHeld = 1_000_000;
        var sim = new GameSimulation(db, world, 1,
            [new RoomBuildSystem(), new RoomSellSystem(), new RoomBuildWaveSystem()]);
        foreach (TilePos at in clicks)
        {
            sim.Tick(new InputFrame([BuildRoomCommand.At(PlayerIds.FirstKeeper, RoomTypeId.Prison, at)]));
        }

        return (db, world, RoomIndex.RoomAt(world, db, world.TileIndex(clicks[0]))!, clicks);
    }

    private static TilePos[] Chain(WorldState world, RoomInstance room)
    {
        return [.. SlabChain.Order(world, room).Select(t => world.TilePosition(t))];
    }

    // Previews RatRules.Spawn's draws (chance 100, single-Prison 1, slab TileCount) on the
    // default stream and returns the first seed that passes the gate, with the drawn slab
    // index and the preview's end state; when asked, the slab must differ from the row-major
    // pick so the assertion is meaningful for a non-row-major click order.
    private static (ulong Seed, int Slab, SimRandom Preview) SlabOracle(TilePos[] clicks, WorldState world,
        RoomInstance prison, bool distinguishFromRowMajor)
    {
        for (ulong seed = 1; seed < 1_000; seed++)
        {
            var preview = new SimRandom(seed);
            int chance = preview.NextInt(100);
            if (chance <= 94)
            {
                continue;
            }

            preview.NextInt(1);
            int n = preview.NextInt(prison.TileCount);
            if (distinguishFromRowMajor && clicks[n] == world.TilePosition(prison.TileIndices[n]))
            {
                continue;
            }

            return (seed, n, preview);
        }

        throw new InvalidOperationException("No seed in range passes the chance gate with a distinguishing slab draw.");
    }

    [Fact]
    public void RatSpawnsOnTheClickedSlabOfAPrisonBuiltRightToLeft_Hypothesis()
    {
        TilePos[] order =
        [
            new TilePos(3, 1), new TilePos(2, 1), new TilePos(1, 1),
            new TilePos(3, 2), new TilePos(2, 2), new TilePos(1, 2),
            new TilePos(3, 3), new TilePos(2, 3), new TilePos(1, 3),
        ];
        (GameDatabase db, WorldState world, RoomInstance prison, _) = ClickedPrison(order);
        Assert.Equal(order, Chain(world, prison));
        (ulong seed, int n, SimRandom oracle) = SlabOracle(order, world, prison, distinguishFromRowMajor: true);
        var spawn = new GameSimulation(db, world, seed, [new RatSpawnSystem()]);
        spawn.Tick();
        ObjectState rat = Assert.Single(world.Objects, o => o.ObjectTypeId == RatRules.RatObjectId);
        Assert.Equal(order[n], world.TilePosition(rat.TileIndex));
        Assert.Equal(PlayerIds.FirstKeeper, rat.OwnerPlayerId);
        Assert.Equal(Fp32.One, rat.PosZ);
        Assert.Equal(RatRules.WanderingProcess.Value, rat.ProcessState);
        Assert.Equal(CreatureState.CentreOf(order[n].X), rat.PosX);
        Assert.Equal(CreatureState.CentreOf(order[n].Y), rat.PosY);
        Assert.Equal(oracle.SaveState(), spawn.Rng.SaveState());
    }

    [Fact]
    public void RatSpawnsOnTheRowMajorSlabOfAPrisonBuiltRowMajor_Hypothesis()
    {
        TilePos[] order =
        [
            new TilePos(1, 1), new TilePos(2, 1), new TilePos(3, 1),
            new TilePos(1, 2), new TilePos(2, 2), new TilePos(3, 2),
            new TilePos(1, 3), new TilePos(2, 3), new TilePos(3, 3),
        ];
        (GameDatabase db, WorldState world, RoomInstance prison, _) = ClickedPrison(order);
        Assert.Equal(order, Chain(world, prison));
        (ulong seed, int n, SimRandom oracle) = SlabOracle(order, world, prison, distinguishFromRowMajor: false);
        Assert.Equal(order[n], world.TilePosition(prison.TileIndices[n]));
        var spawn = new GameSimulation(db, world, seed, [new RatSpawnSystem()]);
        spawn.Tick();
        ObjectState rat = Assert.Single(world.Objects, o => o.ObjectTypeId == RatRules.RatObjectId);
        Assert.Equal(order[n], world.TilePosition(rat.TileIndex));
        Assert.Equal(Fp32.One, rat.PosZ);
        Assert.Equal(RatRules.WanderingProcess.Value, rat.ProcessState);
        Assert.Equal(oracle.SaveState(), spawn.Rng.SaveState());
    }

    // Two separate 9-tile Prisons click-built on the ClickedPrison floor: lower x1-3/y1-3 and
    // upper x1-3/y5-7, the claimed row y4 between them so the two rooms never join. Real
    // BuildRoomCommand clicks in the given build order give them distinct real RoomListPositions;
    // the map's room order is lower-first in both orientations.
    private static (GameDatabase Db, WorldState World, RoomInstance Lower, RoomInstance Upper,
        TilePos[] LowerChain, TilePos[] UpperChain) ClickedPrisons(bool lowerFirst)
    {
        TilePos[] lower =
        [
            new TilePos(1, 1), new TilePos(2, 1), new TilePos(3, 1),
            new TilePos(1, 2), new TilePos(2, 2), new TilePos(3, 2),
            new TilePos(1, 3), new TilePos(2, 3), new TilePos(3, 3),
        ];
        TilePos[] upper =
        [
            new TilePos(1, 5), new TilePos(2, 5), new TilePos(3, 5),
            new TilePos(1, 6), new TilePos(2, 6), new TilePos(3, 6),
            new TilePos(1, 7), new TilePos(2, 7), new TilePos(3, 7),
        ];
        GameDatabase db = Prison().Db;
        WorldState world = Dk2TerrainFixture.Sellable(WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.FirstKeeper]));
        for (int y = 1; y <= 10; y++)
        {
            for (int x = 1; x <= 14; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = PlayerIds.FirstKeeper;
            }
        }

        world.Tile(14, 10).GoldHeld = 1_000_000;
        var sim = new GameSimulation(db, world, 1,
            [new RoomBuildSystem(), new RoomSellSystem(), new RoomBuildWaveSystem()]);
        TilePos[] order = lowerFirst ? [.. lower, .. upper] : [.. upper, .. lower];
        foreach (TilePos at in order)
        {
            sim.Tick(new InputFrame([BuildRoomCommand.At(PlayerIds.FirstKeeper, RoomTypeId.Prison, at)]));
        }

        RoomInstance lowerRoom = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(1, 1)))!;
        RoomInstance upperRoom = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(1, 5)))!;
        return (db, world, lowerRoom, upperRoom, Chain(world, lowerRoom), Chain(world, upperRoom));
    }

    // Previews RatRules.Spawn's draws (chance 100, Prison 2, slab 9) on the default stream and
    // returns the first seed whose room draw is `roomDraw`, with the drawn slab index and the
    // preview's end state; the end-state equality below re-asserts the whole draw order.
    private static (ulong Seed, int Slab, SimRandom Preview) RoomSlabOracle(int roomDraw, int tiles)
    {
        for (ulong seed = 1; seed < 1_000; seed++)
        {
            var preview = new SimRandom(seed);
            if (preview.NextInt(100) <= 94)
            {
                continue;
            }

            if (preview.NextInt(2) != roomDraw)
            {
                continue;
            }

            return (seed, preview.NextInt(tiles), preview);
        }

        throw new InvalidOperationException($"No seed in range passes the chance gate with a {roomDraw} room draw.");
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    public void RatSpawnsInThePrisonAtTheDrawnKeeperListPosition_Hypothesis(bool lowerFirst, int roomDraw)
    {
        (GameDatabase db, WorldState world, RoomInstance lower, RoomInstance upper, TilePos[] lowerChain, TilePos[] upperChain) =
            ClickedPrisons(lowerFirst);
        Assert.Equal(9, lower.TileCount);
        Assert.Equal(9, upper.TileCount);
        // Distinct real list positions from the builds: the later-built room is newest first,
        // which meets the map's reversed order only when the lower room was built first.
        Assert.NotEqual(world.TileAtIndex(lower.TileIndices[0]).RoomListPosition,
            world.TileAtIndex(upper.TileIndices[0]).RoomListPosition);
        RoomInstance[] list = [.. RoomLists.Of(world, db, PlayerIds.FirstKeeper).Where(r => r.Definition.TypeId == RoomTypeId.Prison)];
        Assert.Equal(2, list.Length);
        Assert.Equal((lowerFirst ? upper : lower).TileIndices[0], list[0].TileIndices[0]);
        Assert.Equal((lowerFirst ? lower : upper).TileIndices[0], list[1].TileIndices[0]);
        (ulong seed, int slab, SimRandom oracle) = RoomSlabOracle(roomDraw, list[0].TileCount);
        var spawn = new GameSimulation(db, world, seed, [new RatSpawnSystem()]);
        spawn.Tick();
        ObjectState rat = Assert.Single(world.Objects, o => o.ObjectTypeId == RatRules.RatObjectId);
        RoomInstance chosen = RoomIndex.RoomAt(world, db, rat.TileIndex)!;
        Assert.Equal(list[roomDraw].TileIndices[0], chosen.TileIndices[0]);
        TilePos[] chain = chosen.TileIndices[0] == lower.TileIndices[0] ? lowerChain : upperChain;
        Assert.Equal(chain[slab], world.TilePosition(rat.TileIndex));
        Assert.Equal(PlayerIds.FirstKeeper, rat.OwnerPlayerId);
        Assert.Equal(Fp32.One, rat.PosZ);
        Assert.Equal(RatRules.WanderingProcess.Value, rat.ProcessState);
        Assert.Equal(oracle.SaveState(), spawn.Rng.SaveState());
    }
}
