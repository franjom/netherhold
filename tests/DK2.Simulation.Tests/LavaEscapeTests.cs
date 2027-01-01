// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>States 243 (<c>0x004819E0</c>) and 244 (<c>0x00481C90</c>) and the creature update's request
/// (<c>0x00489887</c>-<c>0x004898AB</c>): a creature that cannot walk on lava leaves it (Q1963).</summary>
public sealed class LavaEscapeTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Other = 60;
    private const int TravelToPoint = 6;   // StateShadow.TravelToPoint
    private static readonly TilePos Middle = new TilePos(8, 6);

    /// <summary>The whole pipeline: a creature, an Imp too, in the middle of a pool walks out and is done with it.</summary>
    [Theory]
    [InlineData(Dk2TerrainFixture.GoblinCreatureId)]
    [InlineData(Dk2TerrainFixture.ImpCreatureId)]
    public void ACreatureInALavaPoolWalksOut(byte type)
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 7, 5, 9, 7);
        CreatureState c = world.SpawnCreature(db, type, Keeper, Middle);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());

        sim.Tick();

        Assert.Equal(TravelToPoint, c.Dk2StateId);
        Assert.Equal(LavaEscapeRules.OffLavaState, c.UtilityNewState);
        Assert.True(c.LeavingLava);

        bool off = false;
        int ticks = 0;
        for (; ticks < 400 && c.LeavingLava; ticks++)
        {
            sim.Tick();
            off |= world.Tile(c.Tile).TerrainId != Dk2TerrainFixture.Lava;
        }

        Assert.True(off);
        Assert.False(c.LeavingLava);
        Assert.NotEqual(Dk2TerrainFixture.Lava, world.Tile(c.Tile).TerrainId);
        Assert.Same(c, world.CreatureById(c.Id));   // alive: an Imp leaves the map as it dies
    }

    /// <summary>An Imp's state 6 steps it and then tests the arrival (<c>0x00470C80</c>), so the turn that ends the
    /// walk leaves it in 244 already.</summary>
    [Fact]
    public void AnImpIsIn244OnTheTurnItsWalkEnds()
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 7, 5, 9, 7);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, Middle);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        int ticks = 0;
        do
        {
            sim.Tick();
            Assert.False(imp.Dk2StateId == TravelToPoint && FollowPathRules.Progress(imp.Body) == Fixed16.One);
        }
        while (imp.Dk2StateId == TravelToPoint && ++ticks < 100);

        Assert.Equal(LavaEscapeRules.OffLavaState, imp.Dk2StateId);
    }

    /// <summary>The order of the spiral: of two tiles off the lava the one it meets first. Offsets from the creature.</summary>
    [Theory]
    [InlineData(1, 0, 1, 1)]
    [InlineData(1, 1, 0, 1)]
    [InlineData(0, 1, -1, 1)]
    [InlineData(-1, 1, -1, 0)]
    [InlineData(-1, 0, -1, -1)]
    [InlineData(-1, -1, 0, -1)]
    [InlineData(0, -1, 1, -1)]
    [InlineData(1, -1, 2, -1)]
    [InlineData(2, -1, 2, 0)]
    [InlineData(2, 1, 2, 2)]
    [InlineData(2, 2, 1, 2)]
    public void TheSpiralTakesTheFirstTileItMeets(int firstX, int firstY, int laterX, int laterY)
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 1, 1, world.Width - 2, world.Height - 2);
        Dry(world, firstX, firstY);
        Dry(world, laterX, laterY);
        Assert.Equal(new TilePos(Middle.X + firstX, Middle.Y + firstY), Found(db, world));
    }

    [Fact]
    public void TheCreaturesOwnTileComesFirstAndSolidGroundNever()
    {
        (GameDatabase db, WorldState world) = Open();
        Assert.Equal(Middle, Found(db, world));

        Pool(world, 1, 1, world.Width - 2, world.Height - 2);
        Assert.Null(Found(db, world));   // the map's edge is rock
    }

    /// <summary>The spiral reaches from one corner of the map to the other: a leg may grow to twice the longer side.</summary>
    [Fact]
    public void TheSpiralReachesTheFarCorner()
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 1, 1, world.Width - 2, world.Height - 2);
        world.Tile(1, 1).TerrainId = Dk2TerrainFixture.DirtPath;
        Assert.Equal(new TilePos(1, 1), Found(db, world, new TilePos(world.Width - 2, world.Height - 2)));
    }

    /// <summary>The request reads the terrain the update began on (<c>0x00488989</c>), not what is there by then.</summary>
    [Fact]
    public void TheRequestReadsTheTerrainTheUpdateBeganOn()
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 6, 4, 10, 8);
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new Probe(_ => Dry(world, 0, 0)), new CreatureStatusSystem())]).Tick();
        Assert.Equal(LavaEscapeRules.LeavingState, c.Dk2StateId);
    }

    /// <summary>A possessed creature is put in 243 and runs no handler (<c>0x0048A026</c>).</summary>
    [Fact]
    public void APossessedCreatureStaysIn243()
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 6, 4, 10, 8);
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        c.Possessed = true;
        new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new CreatureStatusSystem(), new LavaEscapeStep())]).Tick();
        Assert.Equal(LavaEscapeRules.LeavingState, c.Dk2StateId);
        Assert.False(c.LeavingLava);
    }

    /// <summary>The handler's turn is the whole dispatch: an Imp on its way off the lava looks for no work.</summary>
    [Fact]
    public void TheWalkEndsTheDispatch()
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 6, 4, 10, 8);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, Middle);
        var sim = new GameSimulation(db, world, 42,
            [new CreatureUpdateSystem(new CreatureStatusSystem(), new LavaEscapeStep(), new ImpTaskSystem())]);

        sim.Tick();
        sim.Tick();

        Assert.Equal(TravelToPoint, imp.Dk2StateId);
        Assert.Equal(LavaEscapeRules.OffLavaState, imp.UtilityNewState);
        Assert.True(imp.HasRoute);
    }

    /// <summary>A tile on the map's column 0 or row 0 is found and refused (<c>0x00481C15</c>-<c>0x00481C1F</c>).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATileOnColumnOrRowZeroIsRefused(bool column)
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 1, 1, world.Width - 2, world.Height - 2);
        TilePos edge = column ? new TilePos(0, Middle.Y) : new TilePos(Middle.X, 0);
        world.Tile(edge.X, edge.Y).TerrainId = Dk2TerrainFixture.DirtPath;
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        Assert.Equal(edge, Found(db, world));
        new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new CreatureStatusSystem(), new LavaEscapeStep())]).Tick();
        Assert.Equal(CreatureStateMachine.Idle, c.Dk2StateId);
        Assert.False(c.LeavingLava);
    }

    /// <summary>The water bit is tested first (<c>0x00489714</c>): a terrain with both bits asks nobody.</summary>
    [Fact]
    public void ATerrainThatIsWaterTooAsksNobody()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(
            basis.Terrain.Values.Select(t => t.TerrainId == Dk2TerrainFixture.Lava ? t with { Flags = t.Flags | TerrainFlags.Water } : t),
            basis.Rooms.Values, basis.Creatures.Values, basis.Variables, objects: basis.Objects.Values,
            keeperSpells: basis.KeeperSpells.Values);
        (_, WorldState world) = Open();
        Pool(world, 6, 4, 10, 8);
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        Ask(db, world, c);
        Assert.NotEqual(LavaEscapeRules.LeavingState, c.Dk2StateId);
    }

    /// <summary>With nowhere to go 243 fails and the creature idles, unmarked, and is asked again next turn.</summary>
    [Fact]
    public void WithNowhereToGoItIsAskedEveryTurn()
    {
        (GameDatabase db, WorldState world) = Open();
        Pool(world, 1, 1, world.Width - 2, world.Height - 2);
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        var states = new List<int>();
        var sim = new GameSimulation(db, world, 42,
            [new CreatureUpdateSystem(new CreatureStatusSystem(), new Probe(x => states.Add(x.Dk2StateId)), new LavaEscapeStep())]);

        sim.Tick();
        sim.Tick();

        Assert.Equal([LavaEscapeRules.LeavingState, LavaEscapeRules.LeavingState], states);
        Assert.Equal(CreatureStateMachine.Idle, c.Dk2StateId);
        Assert.False(c.LeavingLava);
    }

    /// <summary>Who is asked: not one that walks on lava, is in the hand or dying, nor one whose state refuses the move;
    /// a flyer, a stunned creature and a possessed one are.</summary>
    [Theory]
    [InlineData("plain", true)]
    [InlineData("walker", false)]
    [InlineData("flyer", true)]
    [InlineData("held", false)]
    [InlineData("dying", false)]
    [InlineData("prisoner", false)]
    [InlineData("stunned", true)]
    [InlineData("possessed", true)]
    [InlineData("leaving", false)]
    public void WhoIsAsked(string who, bool asked)
    {
        CreatureFlags extra = who switch
        {
            "walker" => CreatureFlags.CanWalkOnLava,
            "flyer" => CreatureFlags.CanFly,
            _ => 0,
        };
        CreatureDef goblin = Dk2TerrainFixture.Database().CreatureById(Dk2TerrainFixture.GoblinCreatureId);
        (GameDatabase db, WorldState world) = Open(goblin with { CreatureId = Other, Flags = goblin.Flags | extra });
        Pool(world, 6, 4, 10, 8);
        CreatureState c = world.SpawnCreature(db, Other, Keeper, Middle);
        switch (who)
        {
            case "held": c.InHand = true; break;
            case "dying": c.Dk2StateId = CreatureDeathRules.DyingState; break;
            case "prisoner": c.Dk2StateId = 116; break;
            case "stunned": c.Dk2StateId = 255; break;
            case "possessed": c.Possessed = true; break;
            case "leaving": c.LeavingLava = true; break;
        }

        Ask(db, world, c);

        Assert.Equal(asked, c.Dk2StateId == LavaEscapeRules.LeavingState);
    }

    [Fact]
    public void OffTheLavaNobodyIsAsked()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        Ask(db, world, c);
        Assert.NotEqual(LavaEscapeRules.LeavingState, c.Dk2StateId);
    }

    /// <summary>244 on lava asks 243 again and keeps the mark; off it, clears the mark and idles.</summary>
    [Theory]
    [InlineData(true, LavaEscapeRules.LeavingState)]
    [InlineData(false, CreatureStateMachine.Idle)]
    public void TheEndOfTheWalkLooksUnderTheCreature(bool lava, int then)
    {
        (GameDatabase db, WorldState world) = Open();
        if (lava)
        {
            Pool(world, 6, 4, 10, 8);
        }

        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        c.Dk2StateId = LavaEscapeRules.OffLavaState;
        c.LeavingLava = true;

        new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new LavaEscapeStep())]).Tick();

        Assert.Equal(then, c.Dk2StateId);
        Assert.Equal(lava, c.LeavingLava);
    }

    [Fact]
    public void TheMarkIsHashedAndSaved()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState c = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Middle);
        var sim = new GameSimulation(db, world, 42, []);
        ulong before = sim.StateHash();
        c.LeavingLava = true;
        Assert.NotEqual(before, sim.StateHash());
        GameSimulation copy = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, []);
        Assert.True(copy.World.CreatureById(c.Id)!.LeavingLava);
    }

    private static void Ask(GameDatabase db, WorldState world, CreatureState creature)
    {
        int after = -99;
        new GameSimulation(db, world, 42,
            [new CreatureUpdateSystem(new CreatureStatusSystem(), new Probe(x => after = x.Dk2StateId))]).Tick();
        Assert.Equal(creature.Dk2StateId, after);
    }

    private static TilePos? Found(GameDatabase db, WorldState world, TilePos? from = null)
    {
        TilePos? found = null;
        new GameSimulation(db, world, 42, [new Act(ctx => found = LavaEscapeRules.Nearest(ctx, from ?? Middle))]).Tick();
        return found;
    }

    private static void Pool(WorldState world, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.Lava;
            }
        }
    }

    private static void Dry(WorldState world, int dx, int dy)
    {
        world.Tile(Middle.X + dx, Middle.Y + dy).TerrainId = Dk2TerrainFixture.DirtPath;
    }

    private static (GameDatabase, WorldState) Open(params CreatureDef[] creatures)
    {
        GameDatabase db = Dk2TerrainFixture.Database(creatures);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.DirtPath;
                tile.OwnerPlayerId = PlayerIds.Unowned;
            }
        }

        return (db, world);
    }

    private sealed class Probe : ICreatureUpdateStep
    {
        private readonly Action<CreatureState> _act;

        public Probe(Action<CreatureState> act)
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
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            _act(creature);
        }
    }

    private sealed class Act : ISimulationSystem
    {
        private readonly Action<SimulationContext> _act;

        public Act(Action<SimulationContext> act)
        {
            _act = act;
        }

        public string Name
        {
            get
            {
                return "Act";
            }
        }

        public void Execute(SimulationContext context)
        {
            _act(context);
        }
    }
}
