// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A hero worker digging its own way, states 186, 223 and 224 (tunnelling.md, ADR-0222).</summary>
public class TunnelTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Knight = Dk2TerrainFixture.KnightCreatureId;
    private const byte Worker = Dk2TerrainFixture.ImpCreatureId;

    [Fact]
    public void AHeroWorkerWalledOffFromTheHeart_DigsAStraightTunnelToIt()
    {
        (GameDatabase db, WorldState world) = Walled();
        CreatureState dwarf = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        bool arrived = RunUntil(sim, () => dwarf.Dk2StateId == HeroJobRules.AtTheHeartState, 6000);

        Assert.True(arrived, "the worker never reached the heart");
        Assert.Contains(sink.Events, e => e.Kind == "tunnel_started" && e.Detail.Contains($"creature={dwarf.Id} "));
        for (int x = 4; x <= 9; x++)
        {
            Assert.False(db.TerrainById(world.Tile(x, 6).TerrainId).IsSolid, $"({x},6) is still solid");
        }
    }

    /// <summary>An impenetrable column across the line, reaching the border above: the planner follows
    /// the wall round it (<c>0x00485EF0</c> phase 1) on the hand <c>0x004868D0</c> finds open, below,
    /// and never digs the column.</summary>
    [Fact]
    public void AnImpenetrableColumnIsTunnelledRound_OnTheOpenHand_NeverThrough()
    {
        (GameDatabase db, WorldState world) = Walled();
        for (int y = 1; y <= 7; y++)
        {
            world.Tile(7, y).TerrainId = Dk2TerrainFixture.ImpenetrableRock;
        }

        CreatureState dwarf = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, _) = Simulation(db, world);

        bool arrived = RunUntil(sim, () => dwarf.Dk2StateId == HeroJobRules.AtTheHeartState, 12000);

        Assert.True(arrived, "the worker never reached the heart");
        for (int y = 1; y <= 7; y++)
        {
            Assert.Equal(Dk2TerrainFixture.ImpenetrableRock, world.Tile(7, y).TerrainId);
        }

        Assert.False(db.TerrainById(world.Tile(7, 8).TerrainId).IsSolid, "the way round below was not dug");
    }

    /// <summary>The stand point is often the tunneller's own tile. DK2's route request keeps its
    /// destination within one triangle (<c>0x004CF490</c>), so a worker standing off that tile's
    /// centre walks to it and digs. Level 1's leader Dwarf stood this way on the tile above the
    /// softened rock and re-planned the same walk every period without moving (ADR-0459).</summary>
    [Fact]
    public void AWorkerOffItsStandTilesCentre_WalksToTheCentreAndDigs()
    {
        (GameDatabase db, WorldState world) = Walled();
        CreatureState dwarf = Hero(db, world, Worker, new TilePos(3, 6));
        // Still on (3,6), but more than StandRange (0x555) from its centre on both axes.
        dwarf.PosX = CreatureState.CentreOf(3) - 0x700;
        dwarf.PosY = CreatureState.CentreOf(6) + 0x700;
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        bool dug = RunUntil(sim, () => !db.TerrainById(world.Tile(4, 6).TerrainId).IsSolid, 600);

        Assert.True(dug, $"the worker never dug (4,6); it stands at ({dwarf.PosX},{dwarf.PosY}) in state {dwarf.Dk2StateId}");
        Assert.Contains(sink.Events, e => e.Kind == "tunnel_started" && e.Detail.Contains($"creature={dwarf.Id} "));
        Assert.True(RunUntil(sim, () => dwarf.Dk2StateId == HeroJobRules.AtTheHeartState, 6000), "the worker never reached the heart");
    }

    [Fact]
    public void AWalledOffHeroThatIsNoWorker_FailsItsJobInsteadOfDigging()
    {
        (GameDatabase db, WorldState world) = Walled();
        CreatureState knight = Hero(db, world, Knight, new TilePos(3, 6));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        byte wallTerrain = world.Tile(4, 6).TerrainId;
        sim.Run(2);
        Assert.Equal(HeroJobRules.WaitFailedState, knight.Dk2StateId);
        Assert.Equal(JobType.None, knight.CurrentJob);
        sim.Tick();
        Assert.Equal(ImpStates.Wandering, knight.Dk2StateId);
        sim.Run(5);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "tunnel_started");
        Assert.Equal(wallTerrain, world.Tile(4, 6).TerrainId);
    }

    /// <summary>A leader's failed route lends the errand to its worker follower, which tunnels
    /// resuming 224; the leader advances behind it in 223 and is released to idle at the end.</summary>
    [Fact]
    public void ALeaderLendsItsErrandToItsWorker_AndWalksBehindUntilItIsHandedBack()
    {
        (GameDatabase db, WorldState world) = Walled();
        world.Tile(2, 6).TerrainId = Dk2TerrainFixture.DirtPath;
        CreatureState leader = Hero(db, world, Knight, new TilePos(2, 6));
        leader.PartyId = 1;
        leader.Flags = 0x02;
        CreatureState dwarf = world.SpawnCreature(db, Worker, PlayerIds.Good, new TilePos(3, 6));
        dwarf.PartyId = 1;
        dwarf.Flags = 0x04;
        HeroPartyRules.LinkFollowers(world, 1);
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        var leaderStates = new HashSet<int>();
        var dwarfStates = new HashSet<int>();
        for (int t = 0; t < 8000 && !dwarfStates.Contains(TunnelRules.HandBackState); t++)
        {
            sim.Tick();
            leaderStates.Add(StateOf(leader));
            dwarfStates.Add(StateOf(dwarf));
        }

        Assert.Contains(sink.Events, e => e.Kind == "tunnel_started" && e.Detail.Contains($"creature={dwarf.Id} ") && e.Detail.Contains("resume=224"));
        Assert.Contains(TunnelRules.AdvancingState, leaderStates);
        Assert.Contains(TunnelRules.TunnellingState, dwarfStates);
        Assert.Contains(TunnelRules.HandBackState, dwarfStates);
        // Released to idle, the leader runs its job again, now through the tunnel.
        Assert.True(RunUntil(sim, () => leader.Dk2StateId == HeroJobRules.AtTheHeartState, 3000), "the leader never reached the heart");
    }

    /// <summary>A heart sealed in a ring of impenetrable rock: the wall-follow comes back to its hit
    /// point four times, the reach flag is cleared, and 186 sets 86, wandering (0x00485CD8, ADR-0400).</summary>
    [Fact]
    public void AWorkerThatCannotTunnelRoundASealedRingWandersIn86()
    {
        (GameDatabase db, WorldState world) = Walled();
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 9; x <= 13; x++)
            {
                if (x is 9 or 13 || y is 4 or 8)
                {
                    world.Tile(x, y).TerrainId = Dk2TerrainFixture.ImpenetrableRock;
                }
            }
        }

        CreatureState dwarf = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, ListEventSink _) = Simulation(db, world);

        bool wandered = RunUntil(sim, () => StateOf(dwarf) == TunnelRules.WanderState, 12000);

        Assert.True(wandered, $"never wandered; state {dwarf.Dk2StateId}");
    }

    /// <summary>The swing is action 1 on art slot 5 (ADR-0661): it strikes at the runner's next poll and
    /// lasts its clip, so the art sets the cadence. Given the shipped Dwarf's slot 5 (30 frames at 30 per
    /// second, start 9, end 10), the fixture's worker strikes a second time six turns after the first,
    /// then, the clip having wrapped, every turn, as the Imp's dig does.</summary>
    [Fact]
    public void WithTheDwarfsArt_TheSecondStrikeWaitsOutTheFirstClip_ThenOneATurn()
    {
        (GameDatabase db, WorldState world) = Walled(WithDwarfDigArt());
        world.Tile(4, 6).Health = 1_000_000;
        CreatureState digger = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, _) = Simulation(db, world);

        List<long> strikes = StrikesOn(sim, world, new TilePos(4, 6), 5, 60);

        Assert.True(strikes.Count == 5, $"strikes at {string.Join(",", strikes)}");
        Assert.Equal([6L, 1L, 1L, 1L], strikes.Zip(strikes.Skip(1), (a, b) => b - a));
    }

    /// <summary>A strike that empties its tile asks the clip to stop, and the walk to the next stand point
    /// puts another clip on (0x0048BE50), so the next tile starts a fresh first cycle.</summary>
    [Fact]
    public void EachNewTileStartsAFreshClip()
    {
        (GameDatabase db, WorldState world) = Walled(WithDwarfDigArt());
        world.Tile(4, 6).Health = 1;
        world.Tile(5, 6).Health = 1_000_000;
        CreatureState digger = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, _) = Simulation(db, world);

        List<long> strikes = StrikesOn(sim, world, new TilePos(5, 6), 3, 200);

        Assert.True(strikes.Count == 3, $"strikes at {string.Join(",", strikes)}");
        Assert.Equal([6L, 1L], strikes.Zip(strikes.Skip(1), (a, b) => b - a));
    }

    /// <summary>The action runner polls a begun swing whatever state its digger is in (<c>0x00489A68</c>), so one
    /// called away between the swing's start and its strike still strikes, once.</summary>
    [Fact]
    public void ADiggerCalledAwayStillLandsTheSwingItBegan()
    {
        (GameDatabase db, WorldState world) = Walled(WithDwarfDigArt());
        world.Tile(4, 6).Health = 1_000_000;
        CreatureState digger = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, _) = Simulation(db, world);
        Assert.True(RunUntil(sim, () => digger.Tunnel.Digging, 60));
        Assert.Equal(digger.Tunnel.StandX, digger.StateWord);
        int health = world.Tile(4, 6).Health;

        StatePlacement.Place(digger, ImpStates.Wandering);
        List<long> strikes = StrikesOn(sim, world, new TilePos(4, 6), 2, 3);

        Assert.Single(strikes);
        Assert.False(digger.Tunnel.Digging);
        Assert.NotEqual(5, digger.ActionArtSlot);
        Assert.True(world.Tile(4, 6).Health < health);
    }

    /// <summary>Called away to a state that stands still, it drops the clip when the swing's own end comes.</summary>
    [Fact]
    public void ASwingThatRunsOutInAnotherStateDropsItsClip()
    {
        (GameDatabase db, WorldState world) = Walled(WithDwarfDigArt());
        world.Tile(4, 6).Health = 1_000_000;
        CreatureState digger = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, _) = Simulation(db, world);
        Assert.True(RunUntil(sim, () => digger.Tunnel.Digging, 60));

        StatePlacement.Place(digger, LairRules.SleepingState);
        sim.Tick();
        Assert.Equal((true, (byte)5), (digger.Tunnel.Digging, digger.ActionArtSlot));

        Assert.True(RunUntil(sim, () => !digger.Tunnel.Digging, 20));
        Assert.Equal((LairRules.SleepingState, (byte)0), (digger.Dk2StateId, digger.ActionArtSlot));
    }

    /// <summary>A digger killed outright is destroyed in DK2, its action with it; another action takes the swing's place.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASwingDoesNotOutliveItsDiggerOrTheNextAction(bool dies)
    {
        (GameDatabase db, WorldState world) = Walled(WithDwarfDigArt());
        world.Tile(4, 6).Health = 1_000_000;
        CreatureState digger = Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, _) = Simulation(db, world);
        Assert.True(RunUntil(sim, () => digger.Tunnel.Digging, 60));

        if (dies)
        {
            CreatureDeathRules.BecomeCorpse(world, db, digger);
        }
        else
        {
            StatePlacement.Place(digger, ImpStates.Wandering);
            ActionAnimationClock.Begin(digger, db.CreatureById(digger.CreatureTypeId), 5, sim.Rng);
        }

        Assert.Empty(StrikesOn(sim, world, new TilePos(4, 6), 1, 3));
    }

    /// <summary>Whose swing ended is known for the rest of that turn only, so a loaded game, which knows nothing of
    /// it, goes on the same.</summary>
    [Fact]
    public void TheEndedSwingIsForgottenWithItsTurn()
    {
        (GameDatabase db, WorldState world) = Walled(WithDwarfDigArt());
        world.Tile(4, 6).Health = 1_000_000;
        Hero(db, world, Worker, new TilePos(3, 6));
        int ended = 0;
        var sim = new GameSimulation(db, world, 7, [new Probe(context => Assert.Null(Ended(context))),
            new HeroSystem(), new CreatureMovementSystem(), new TileWorkSystem(),
            new Probe(context => ended += Ended(context) is null ? 0 : 1)]);

        sim.Run(60);

        Assert.True(ended > 1);
    }

    /// <summary>The stand point is the state word +0xA7: first the digger's own position, then the centre it picks.</summary>
    [Fact]
    public void TheStandPointIsKeptInTheStateWord()
    {
        (GameDatabase db, WorldState world) = Walled();
        CreatureState digger = Hero(db, world, Worker, new TilePos(3, 6));
        digger.PosX = CreatureState.CentreOf(3) - 0x600;
        (GameSimulation sim, _) = Simulation(db, world);
        var stands = new HashSet<int>();

        for (int i = 0; i < 60; i++)
        {
            sim.Tick();
            if (digger.Dk2StateId == TunnelRules.TunnellingState)
            {
                Assert.Equal(digger.Tunnel.StandX, digger.StateWord);
                stands.Add(digger.StateWord);
            }
        }

        Assert.Superset(new HashSet<int> { CreatureState.CentreOf(3) - 0x600, CreatureState.CentreOf(3) }, stands);
    }

    /// <summary>DK2 changes a broken wall's terrain once (<c>0x004531EF</c>), so its keeper loses that wall's mana gain
    /// once; the dig's own retest books nothing (Q1432).</summary>
    [Fact]
    public void ABrokenKeepersWallCostsItsManaGainOnce()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(basis.Terrain.Values.Select(t => t.TerrainId == Dk2TerrainFixture.ReinforcedWall ? t with { ManaGain = 5 } : t),
            basis.Rooms.Values, basis.Creatures.Values, basis.Variables, objects: basis.Objects.Values);
        (_, WorldState world) = Walled(db);
        world.Tile(4, 6).TerrainId = Dk2TerrainFixture.ReinforcedWall;
        world.Tile(4, 6).OwnerPlayerId = Keeper;
        world.Tile(4, 6).Health = 1;
        world.Player(Keeper).TerrainManaGainPerSecond = 50;
        Hero(db, world, Worker, new TilePos(3, 6));
        (GameSimulation sim, _) = Simulation(db, world);

        Assert.True(RunUntil(sim, () => world.Tile(4, 6).TerrainId != Dk2TerrainFixture.ReinforcedWall, 200));

        Assert.Equal(45, world.Player(Keeper).TerrainManaGainPerSecond);
    }

    private static GameDatabase WithDwarfDigArt()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[5] = new CreatureAnimationTiming
        {
            ResourceType = 6, Flags = CreatureAnimationFlags.StartSegment | CreatureAnimationFlags.EndSegment,
            FrameCount = 30, FramesPerSecond = 30, StartSegmentFrames = 9, EndSegmentFrames = 10,
        };
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Worker ? c with { ArtSlots = slots } : c),
            basis.Variables, objects: basis.Objects.Values);
    }

    private static List<long> StrikesOn(GameSimulation sim, WorldState world, TilePos at, int count, int limit)
    {
        var strikes = new List<long>();
        int health = world.Tile(at.X, at.Y).Health;
        for (int t = 0; t < limit && strikes.Count < count; t++)
        {
            sim.Tick();
            if (world.Tile(at.X, at.Y).Health < health)
            {
                strikes.Add(sim.World.CurrentTick.Value);
            }

            health = world.Tile(at.X, at.Y).Health;
        }
        return strikes;
    }

    private static int StateOf(CreatureState c)
    {
        return c.Dk2StateId is StateShadowTravel.ToPoint or StateShadowTravel.ToRoom ? c.UtilityNewState : c.Dk2StateId;
    }

    private static object? Ended(SimulationContext context)
    {
        return typeof(SimulationContext).GetField("TunnelSwingEnded",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(context);
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _act;

        public Probe(Action<SimulationContext> act)
        {
            _act = act;
        }

        public string Name
        {
            get
            {
                return "Probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _act(context);
        }
    }

    private static class StateShadowTravel
    {
        public const int ToPoint = 6;
        public const int ToRoom = 7;
    }

    private static bool RunUntil(GameSimulation sim, Func<bool> done, int limit)
    {
        for (int t = 0; t < limit; t++)
        {
            sim.Tick();
            if (done())
            {
                return true;
            }
        }
        return false;
    }

    private static CreatureState Hero(GameDatabase db, WorldState world, byte type, TilePos at)
    {
        CreatureState hero = world.SpawnCreature(db, type, PlayerIds.Good, at);
        hero.GoodJob = JobType.KillPlayer;
        hero.GoodJobPlayerId = Keeper;
        return hero;
    }

    /// <summary>All rock inside the border but a pocket at (3,6) and a 3x3 heart at (10..12, 5..7).</summary>
    private static (GameDatabase, WorldState) Walled()
    {
        return Walled(Dk2TerrainFixture.Database());
    }

    private static (GameDatabase, WorldState) Walled(GameDatabase db)
    {
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        world.Tile(3, 6).TerrainId = Dk2TerrainFixture.DirtPath;
        for (int y = 5; y <= 7; y++)
        {
            for (int x = 10; x <= 12; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DungeonHeartTerrain;
                world.Tile(x, y).OwnerPlayerId = Keeper;
            }
        }

        return (db, world);
    }

    private static (GameSimulation, ListEventSink) Simulation(GameDatabase db, WorldState world)
    {
        var sim = new GameSimulation(db, world, 7, [new HeroSystem(), new CreatureMovementSystem(), new TileWorkSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }
}
