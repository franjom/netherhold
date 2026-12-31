// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

public class WallAttackTests
{
    private static (GameDatabase Db, WorldState World, CreatureState Hero) Setup()
    {
        GameDatabase fixture = Dk2TerrainFixture.Database();
        var art = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        art[5] = new CreatureAnimationTiming
        {
            ResourceType = 6, Flags = CreatureAnimationFlags.Present,
            FrameCount = 11, FramesPerSecond = 20,
        };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values,
            fixture.Creatures.Values.Select(definition => definition.CreatureId == Dk2TerrainFixture.KnightCreatureId
                ? definition with { ArtSlots = art } : definition), fixture.Variables, objects: fixture.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, (byte)3]);
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = 3;
            }
        }
        RoomRules.Place(db, ref world.Tile(5, 5), db.Room(RoomTypeId.Treasury), 3);
        CreatureState hero = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 7));
        hero.GoodJobPlayerId = 3;
        hero.GoodJob = JobType.DestroyWalls;
        return (db, world, hero);
    }

    [Theory]
    [InlineData(6, 5)]
    [InlineData(6, 6)]
    [InlineData(4, 4)]
    [InlineData(8, 2)]
    public void SelectorReachesEverySpiralEdgeAndRoutesSouthFirst(int x, int y)
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        var wall = new TilePos(x, y);
        world.Tile(wall).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        hero.PosX = CreatureState.CentreOf(x);
        hero.PosY = CreatureState.CentreOf(y + 1);
        new GameSimulation(db, world, 1, [new Probe(context => Assert.True(WallAttackRules.SelectWall(context, "test", hero), $"rooms={RoomLists.Of(world, db, (byte)3).Count} scratch={hero.WallAttackTarget} wall={WallAttackRules.IsAttackableWall(context, wall)}"))]).Tick();
        Assert.Equal(wall, hero.WallAttackTarget);
        Assert.Equal(new TilePos(x, y + 1), hero.Destination);
        Assert.Equal(184, hero.UtilityNewState);
        Assert.Equal(Navigation.MoveOptions.TunnelOnFailure, hero.RouteOptions);
    }

    [Fact]
    public void SelectorStopsAtFirstWallEvenWhenItsApproachFails()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        world.Tile(7, 5).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        world.Tile(8, 6).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        foreach (TilePos at in new TilePos[] { new TilePos(7, 6), new TilePos(7, 4), new TilePos(8, 5), new TilePos(6, 5) })
        {
            world.Tile(at).OwnerPlayerId = PlayerIds.Good;
        }



        new GameSimulation(db, world, 1, [new Probe(context => Assert.False(WallAttackRules.SelectWall(context, "test", hero)))]).Tick();
        Assert.Equal(new TilePos(7, 5), hero.WallAttackTarget);
    }

    [Fact]
    public void RetryDoesNotChooseAPlayerAndDoesNotConsumeRandomWithoutRooms()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        hero.GoodJobPlayerId = 0;
        new GameSimulation(db, world, 1, [new Probe(context =>
        {
            (ulong, ulong, ulong, ulong) before = context.Rng.SaveState();
            Assert.False(WallAttackRules.Retarget(context, "test", hero));
            Assert.Equal(before, context.Rng.SaveState());
        })]).Tick();
        Assert.Equal(0, hero.GoodJobPlayerId);
    }

    [Fact]
    public void ArrivalPassesJobToFollowingPartyMembersBeforeEnteringAttack()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        hero.Flags = 2;
        hero.PartyId = 7;
        CreatureState follower = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 8));
        follower.Flags = 4;
        follower.PartyId = 7;
        CreatureStateMachine.TrySetState(new StateHookContext(world, db), follower, HeroJobRules.FollowingState);
        CreatureStateMachine.TrySetState(new StateHookContext(world, db), hero, WallAttackRules.ArrivingAtWallState);
        new GameSimulation(db, world, 1, [new Probe(context => Assert.True(WallAttackRules.Arrive(context, "test", hero)))]).Tick();
        Assert.Equal(185, hero.Dk2StateId);
        Assert.Equal(JobType.DestroyWalls, follower.GoodJob);
        Assert.Equal(3, follower.GoodJobPlayerId);
        Assert.Equal(226, follower.Dk2StateId);
    }

    [Fact]
    public void InvalidWallTransitionsToRetryWithoutStartingAnAction()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        hero.WallAttackTarget = new TilePos(6, 5);
        CreatureStateMachine.TrySetState(new StateHookContext(world, db), hero, WallAttackRules.AttackingWallState);
        new GameSimulation(db, world, 1, [new Probe(context => Assert.True(WallAttackRules.AttackWall(context, "test", hero)))]).Tick();
        Assert.Equal(182, hero.Dk2StateId);
        Assert.Equal(ClaimActionKind.None, hero.ClaimAction.Kind);
    }

    /// <summary>0x00496700 never refuses for absent art: without slot 5 the attacker still starts action 9 and
    /// stays in state 185 rather than falling back to the retarget state 182.</summary>
    [Fact]
    public void AnAttackerWithoutArtStillStartsTheWallActionAndKeepsItsState()
    {
        (GameDatabase withArt, WorldState world, CreatureState hero) = Setup();
        var db = new GameDatabase(withArt.Terrain.Values, withArt.Rooms.Values,
            withArt.Creatures.Values.Select(definition => definition.CreatureId == Dk2TerrainFixture.KnightCreatureId
                ? definition with { ArtSlots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount] } : definition),
            withArt.Variables, objects: withArt.Objects.Values);
        world.RemoveCreature(hero.Id);
        CreatureState creature = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(6, 6));
        world.Tile(6, 5).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        creature.WallAttackTarget = new TilePos(6, 5);
        CreatureStateMachine.TrySetState(new StateHookContext(world, db), creature, WallAttackRules.AttackingWallState);
        var sim = new GameSimulation(db, world, 1, [new Probe(context => Assert.True(WallAttackRules.AttackWall(context, "test", creature)))]);
        for (int turn = 0; turn < 50 && creature.ClaimAction.Kind != ClaimActionKind.AttackWall; turn++) { sim.Tick(); }
        Assert.Equal(ClaimActionKind.AttackWall, creature.ClaimAction.Kind);
        Assert.Equal(WallAttackRules.AttackingWallState, creature.Dk2StateId);
        Assert.Equal(0, creature.ActionAnimationRate);
    }

    /// <summary>0x00471890 tests its destination with 0x004B35C0, which shifts the position to a tile and compares it
    /// unsigned against the map: a point just west of column 0 is off the map, not rounded into it.</summary>
    [Fact]
    public void TheTravelHelperRefusesADestinationJustOffTheMap()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        int y = CreatureState.CentreOf(hero.Tile.Y);
        const int travelToPoint = 6;
        new GameSimulation(db, world, 1, [new Probe(context =>
        {
            Assert.False(TunnelRules.RouteOrTunnel(context, "test", hero, -1, y, travelToPoint,
                WallAttackRules.ArrivingAtWallState, Navigation.MoveOptions.Plain, -1, hero.Tile.Y));
            Assert.True(TunnelRules.RouteOrTunnel(context, "test", hero, CreatureState.CentreOf(0), y, travelToPoint,
                WallAttackRules.ArrivingAtWallState, Navigation.MoveOptions.Plain, 0, hero.Tile.Y));
        })]).Tick();
    }

    [Fact]
    public void WallScratchSurvivesSnapshotAndCopyAndChangesTheHash()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        var sim = new GameSimulation(db, world, 1, []);
        ulong before = sim.StateHash();
        hero.WallAttackTarget = new TilePos(7, 9);
        Assert.NotEqual(before, sim.StateHash());
        Assert.Equal(hero.WallAttackTarget, WorldState.CopyOf(world).Creatures[0].WallAttackTarget);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, []);
        Assert.Equal(hero.WallAttackTarget, restored.World.Creatures[0].WallAttackTarget);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        hero.WallAttackTarget = new TilePos(7, 10);
        Assert.NotEqual(sim.StateHash(), restored.StateHash());
    }

    [Fact]
    public void ZeroXWallStopsTheSearchBeforeAnotherCandidate()
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        world.Tile(5, 5).TerrainId = Dk2TerrainFixture.ClaimedPath;
        RoomRules.Place(db, ref world.Tile(1, 5), db.Room(RoomTypeId.Treasury), 3);
        world.Tile(0, 6).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        world.Tile(2, 4).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        hero.WallAttackTarget = new TilePos(11, 12);
        new GameSimulation(db, world, 1, [new Probe(context => Assert.False(WallAttackRules.SelectWall(context, "test", hero)))]).Tick();
        Assert.Equal(new TilePos(11, 12), hero.WallAttackTarget);
    }

    [Theory]
    [InlineData(PlayerIds.Neutral, false)]
    [InlineData(PlayerIds.Good, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void PredicateAcceptsEveryNonNeutralOwnerEvenOnImpenetrableRock(byte owner, bool accepted)
    {
        (GameDatabase db, WorldState world, CreatureState hero) = Setup();
        var at = new TilePos(6, 5);
        world.Tile(at).TerrainId = Dk2TerrainFixture.ImpenetrableRock;
        world.Tile(at).OwnerPlayerId = owner;
        new GameSimulation(db, world, 1, [new Probe(context => Assert.Equal(accepted, WallAttackRules.IsAttackableWall(context, at)))]).Tick();
    }

    [Theory]
    [InlineData(PlayerIds.Good)]
    [InlineData(3)]
    public void HeroAndKeeperTravelEachRunOneWallHandlerPerTurn(byte owner)
    {
        (GameDatabase db, WorldState world, CreatureState original) = Setup();
        world.RemoveCreature(original.Id);
        CreatureState creature = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, owner, new TilePos(6, 6));
        creature.GoodJobPlayerId = 3;
        world.Tile(6, 5).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        CreatureStateMachine.TrySetState(new StateHookContext(world, db), creature, WallAttackRules.SelectingWallState);
        ISimulationSystem handler = owner == PlayerIds.Good ? new Systems.HeroSystem() : new Systems.CreatureJobSystem();
        var sim = new GameSimulation(db, world, 1, [handler]);
        sim.Tick();
        Assert.Equal(6, creature.Dk2StateId);
        Assert.Equal(184, creature.UtilityNewState);

        sim.Tick();
        Assert.Equal(184, creature.Dk2StateId);
        Assert.Equal(ClaimActionKind.None, creature.ClaimAction.Kind);
        sim.Tick();
        Assert.Equal(185, creature.Dk2StateId);
        for (int turn = 0; turn < 50 && creature.ClaimAction.Kind != ClaimActionKind.AttackWall; turn++) { sim.Tick(); }
        Assert.Equal(ClaimActionKind.AttackWall, creature.ClaimAction.Kind);
        Assert.Equal(0, creature.ActionCount);
        Assert.Equal(new TilePos(6, 5), creature.ClaimAction.Target);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AngryChooserStartsWallJobUnlessCallToArmsIsActive(bool callToArms)
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            CreatureId = 60, Name = "WallDestroyer",
            AngryJobs = [new CreatureJobPreference(JobType.DestroyWalls, 0, 0, 100)],
        });
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, (byte)3]);
        CreatureState creature = world.SpawnCreature(db, 60, 3, new TilePos(3, 3));
        creature.Anger.Lair = CreatureAngerRules.Ceiling + 1;
        world.Player(3).CallToArms.On = callToArms;
        var sim = new GameSimulation(db, world, 1, [new Systems.CreatureNeedsSystem(jobs: new Systems.CreatureJobSystem())]);
        sim.Run(SimulationTiming.TicksPerSecond);
        Assert.Equal(!callToArms, creature.Dk2StateId == WallAttackRules.SelectingWallState);
        Assert.Equal(callToArms ? JobType.None : JobType.DestroyWalls, creature.CurrentJob);
        Assert.Equal(callToArms, creature.LastAngryChoiceTick == 0);
    }

    [Fact]
    public void JobTwelveRequestsItsStarterEvenWithoutAnAvailableTarget()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Good, PlayerIds.Neutral, (byte)3]);
        CreatureState hero = world.SpawnCreature(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        hero.GoodJob = JobType.DestroyWalls;
        new GameSimulation(db, world, 1, [new Probe(context => Assert.True(HeroJobRules.Dispatch(context, "test", hero)))]).Tick();
        Assert.Equal(183, hero.Dk2StateId);
        Assert.Equal(JobType.DestroyWalls, hero.CurrentJob);
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _run;

        public Probe(Action<SimulationContext> run)
        {
            _run = run;
        }

        public string Name { get { return "wall_test"; } }

        public void Execute(SimulationContext context)
        {
            _run(context);
        }
    }
}











