// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI;
using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.AI.Tests;

public class KeeperStagingTests
{
    private static readonly PlayerId Keeper = new PlayerId(KeeperWorld.Keeper);
    private static readonly PlayerId Other = new PlayerId(4);

    [Fact]
    public void AViewThroughStagingEqualsOneBuiltAlone()
    {
        (GameDatabase db, WorldState world) = Battle();
        var staging = new KeeperStaging();
        AssertSameView(db, world, Keeper, staging);
    }

    [Fact]
    public void KeepersOfOneTurnShareWhatIsTheSameForAllAndSeeWhatEachWouldAlone()
    {
        (GameDatabase db, WorldState world) = Battle();
        var staging = new KeeperStaging();
        staging.BeginTurn();
        AssertSameView(db, world, Keeper, staging);
        AssertSameView(db, world, Other, staging);
        Assert.Same(new KeeperView(db, world, Keeper, staging: staging).AllRooms, new KeeperView(db, world, Other, staging: staging).AllRooms);
        staging.EndTurn();

        KeeperWorld.Set(world, db, new TilePos(13, 14), KeeperWorld.Rock);
        AssertSameView(db, world, Keeper, staging);
        staging.BeginTurn();
        AssertSameView(db, world, Other, staging);
        staging.EndTurn();
    }

    /// <summary>One mesh for the turn: a keeper's question starts where the one before it left the locate cache (Q1994).</summary>
    [Fact]
    public void TheKeepersOfATurnAskOneMeshInTheirOrderAndLeaveTheGamesAlone()
    {
        (GameDatabase db, WorldState world) = Battle();
        WorldSteering live = new WorldSteering(db, world), alone = new WorldSteering(db, world);
        live.Refresh();
        alone.Refresh();
        ulong before = HashOf(live);
        var staging = new KeeperStaging();
        staging.BeginTurn(live);
        KeeperView first = new KeeperView(db, world, Keeper, staging: staging), second = new KeeperView(db, world, Other, staging: staging);
        Assert.Null(staging.MovedLocateCache());

        Assert.Equal(Ask(alone, 9, 13), Ask(first, 9, 13));
        Assert.Equal(alone.CaptureLocateCache(), staging.MovedLocateCache());
        Assert.Equal(Ask(alone, 11, 17), Ask(second, 11, 17));

        int[]? moved = staging.MovedLocateCache();
        Assert.Equal(alone.CaptureLocateCache(), moved);
        Assert.NotEqual(live.CaptureLocateCache(), moved);
        Assert.Equal(before, HashOf(live));
        Assert.True(live.TakeLocateCache(moved!));
        Assert.Equal(HashOf(alone), HashOf(live));
        staging.EndTurn();
        Assert.Null(staging.MovedLocateCache());
    }

    /// <summary>Tiles changed since the game's last refresh: the copy makes the edits the game's mesh makes when it takes the
    /// cache, so the triangle numbers agree. The second turn writes over the first one's copy.</summary>
    [Fact]
    public void TheCacheFitsAMeshRefreshedAfterTheQuestions()
    {
        (GameDatabase db, WorldState world) = Battle();
        WorldSteering live = new WorldSteering(db, world), alone = new WorldSteering(db, world);
        live.Refresh();
        alone.Refresh();
        var staging = new KeeperStaging();
        foreach ((TilePos at, byte terrain) in new[] { (new TilePos(13, 14), KeeperWorld.Rock), (new TilePos(11, 13), KeeperWorld.Rock), (new TilePos(13, 14), KeeperWorld.DirtPath) })
        {
            KeeperWorld.Set(world, db, at, terrain);
            staging.BeginTurn(live);
            alone.Refresh();
            var view = new KeeperView(db, world, Keeper, staging: staging);
            Assert.Equal(Ask(alone, 9, 13), Ask(view, 9, 13));
            Assert.Equal(Ask(alone, 11, 17), Ask(view, 11, 17));
            if (staging.MovedLocateCache() is { } moved)
            {
                Assert.True(live.TakeLocateCache(moved));
            }

            staging.EndTurn();
            live.Refresh();
            Assert.Equal(HashOf(alone), HashOf(live));
        }
    }

    /// <summary>A person bridges water in the turn that brings the cache: whichever stands first in the frame, the cache goes to
    /// the mesh the keepers asked, before the bridge changes it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheCacheIsTakenBeforeAPersonsBuildOfTheSameTurn(bool cacheFirst)
    {
        (GameDatabase db, WorldState world) = Battle();
        var water = new TilePos(13, 12);
        KeeperWorld.Set(world, db, water, KeeperWorld.Water);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        world.SetAvailability(Keeper, AvailabilityKind.Room, (int)RoomTypeId.WoodenBridge, 3);
        var sim = new GameSimulation(db, world, 1, [new RoomBuildSystem()]);
        sim.Navigation.Refresh();
        WorldSteering expected = sim.Navigation.CopyInto(null);
        expected.Router!.TryRoute(new NavPoint(13 * 256, 15 * 256), new NavPoint(9 * 256, 13 * 256), default, []);
        int[] moved = expected.CaptureLocateCache();
        Assert.NotEqual(sim.Navigation.CaptureLocateCache(), moved);
        PlayerCommand cache = new MoveLocateCacheCommand(Keeper, moved), build = new BuildRoomCommand(Keeper, RoomTypeId.WoodenBridge, [water]);

        sim.Tick(new InputFrame(cacheFirst ? [cache, build] : [build, cache]));

        Assert.Equal(KeeperWorld.WoodenBridgeFloor, world.Tile(water).TerrainId);
        int edits = expected.Rebuilds;
        expected.Refresh();
        Assert.Equal(edits + 1, expected.Rebuilds);
        sim.Navigation.Refresh();
        Assert.Equal(HashOf(expected), HashOf(sim.Navigation));
    }

    [Fact]
    public void ACacheThatDoesNotFitTheMeshChangesNothing()
    {
        (GameDatabase db, WorldState world) = Battle();
        var sim = new GameSimulation(db, world, 1, []);
        sim.Navigation.Refresh();
        ulong before = HashOf(sim.Navigation);
        int[] cache = sim.Navigation.CaptureLocateCache();

        sim.Tick(new InputFrame([new MoveLocateCacheCommand(Keeper, [.. cache[..15], int.MaxValue])]));

        Assert.Equal(before, HashOf(sim.Navigation));
    }

    private static List<Fixed16Vector> Ask(KeeperView view, int x, int y)
    {
        var points = new List<Fixed16Vector>();
        view.CanRoute(CreatureState.CentreOf(13), CreatureState.CentreOf(15), CreatureState.CentreOf(x), CreatureState.CentreOf(y), default, points);
        return points;
    }

    private static List<Fixed16Vector> Ask(WorldSteering steering, int x, int y)
    {
        var points = new List<NavPoint>();
        steering.Router!.TryRoute(new NavPoint(CreatureState.CentreOf(13) >> 4, CreatureState.CentreOf(15) >> 4),
            new NavPoint(CreatureState.CentreOf(x) >> 4, CreatureState.CentreOf(y) >> 4), default, points);
        return [.. points.Select(p => new Fixed16Vector(p.X << 8, p.Y << 8))];
    }

    private static ulong HashOf(WorldSteering steering)
    {
        var hash = Hash64.Start();
        steering.HashInto(ref hash);
        return hash.Value;
    }

    private static void AssertSameView(GameDatabase db, WorldState world, PlayerId keeper, KeeperStaging staging)
    {
        var alone = new KeeperView(db, world, keeper);
        var shared = new KeeperView(db, world, keeper, staging: staging);
        Assert.Contains(alone.Creatures, alone.HeartRoutesTo);
        Assert.Equal(alone.Creatures.Select(alone.HeartRoutesTo), shared.Creatures.Select(shared.HeartRoutesTo));
        Assert.Equal(KeeperViewSnapshot.ToBytes(alone), KeeperViewSnapshot.ToBytes(shared));
    }

    private static (GameDatabase, WorldState) Battle()
    {
        GameDatabase db = KeeperWorld.Database();
        WorldState world = KeeperWorld.World(db, morePlayers: [Other.Value]);
        for (int y = 12; y <= 18; y++)
        {
            for (int x = 8; x <= 12; x++)
            {
                KeeperWorld.Set(world, db, new TilePos(x, y), KeeperWorld.ClaimedPath, Other.Value);
            }
        }

        KeeperWorld.Set(world, db, new TilePos(9, 15), KeeperWorld.HeartFloor, Other.Value);
        CreatureState a = world.SpawnCreature(db, KeeperWorld.FighterCreature, Keeper, new TilePos(13, 15));
        CreatureState b = world.SpawnCreature(db, KeeperWorld.FighterCreature, Other, new TilePos(11, 15));
        var hooks = new StateHookContext(world, db);
        Assert.True(CreatureStateMachine.TrySetState(hooks, a, 199));
        Assert.True(CreatureStateMachine.TrySetState(hooks, b, 199));
        return (db, world);
    }
}
