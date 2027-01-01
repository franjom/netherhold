// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Imp replenishment after the Heart opening, native deadline behavior and bought casts.
/// The shipped MinimumImpThreshold and TimeBeforeFreeImpGeneratedSeconds values drive these
/// checks; startup and steady-state fixtures are separate (docs/research/imps-and-mana.md).</summary>
public class ImpSupplyTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;

    private sealed record Run(GameSimulation Sim, ListEventSink Events, GameDatabase Db)
    {
        public WorldState World
        {
            get
            {
                return Sim.World;
            }
        }

        public void Tick(params PlayerCommand[] commands)
        {
            Sim.Tick(commands.Length == 0 ? InputFrame.Empty : InputFrame.Of(commands));
        }

        public void Ticks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Tick();
            }
        }

        public IEnumerable<SimEvent> Of(string kind)
        {
            return Events.Events.Where(e => e.Kind == kind);
        }

        public int Imps
        {
            get
            {
                return ImpSupplyRules.ImpCount(World, Keeper);
            }
        }

        public int Mana
        {
            get
            {
                return World.Player(Keeper).Mana;
            }
        }
    }

    /// <summary>
    /// A keeper with a dungeon heart and no imps. The heart is laid over the
    /// fixture's claimed-path room, which is already theirs.
    /// </summary>
    private static Run WithAHeart(int mana = 0, bool heart = true)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            database, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);

        Dk2TerrainFixture.HeartRoom(world, database, Keeper, heart);
        world.SetAvailability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, 3);

        world.Player(Keeper).Mana = mana;
        world.Player(Keeper).NextFreeImpTick = GameTick.Zero;

        var sim = new GameSimulation(database, world, 5, Dk2TerrainFixture.SystemsWithout<DungeonHeartSystem>());
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return new Run(sim, sink, database);
    }

    [Fact]
    public void ANewKeepersFreeSupplyWaitsForTheHeartOpeningAndTheFollowingTurn()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [Keeper]);
        Dk2TerrainFixture.HeartRoom(world, database, Keeper);
        var simulation = new GameSimulation(database, world, 5,
            [new DungeonHeartSystem(), new ShotSystem(), new ImpSupplySystem()]);

        simulation.Run(36);
        Assert.Empty(world.Creatures);
        simulation.Tick(); // Native turn 37 arms the deadline, but is not after it.
        Assert.Empty(world.Creatures);
        Assert.Equal(new GameTick(37), world.Player(Keeper).NextFreeImpTick);
        simulation.Tick(); // The cast: a shot, no imp yet.
        Assert.Single(world.Shots);
        Assert.Empty(world.Creatures);
        Assert.Equal(new GameTick(58), world.Player(Keeper).NextFreeImpTick);
        simulation.Tick(); // The shot dies and its process makes the imp (ADR-0635).
        Assert.Empty(world.Shots);
        Assert.Single(world.Creatures);
    }

    [Fact]
    public void ARuinedAtLoadHeartNeverArmsItsFreeSupply()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [Keeper]);
        Dk2TerrainFixture.HeartRoom(world, database, Keeper);
        HeartRuin.Set(world, Keeper, true);
        var simulation = new GameSimulation(database, world, 5,
            [new DungeonHeartSystem(), new ShotSystem(), new ImpSupplySystem()]);

        simulation.Run(60);

        Assert.Empty(world.Creatures);
        Assert.Equal(new GameTick(uint.MaxValue), world.Player(Keeper).NextFreeImpTick);
    }

    [Fact]
    public void FreeSupplyUsesTheNativeActivePlayerOrder()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [Keeper, (byte)4]);
        Dk2TerrainFixture.HeartRoom(world, database, Keeper);
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 8; x <= 12; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = 4;
            }
        }

        world.Tile(10, 6).TerrainId = Dk2TerrainFixture.DungeonHeartTerrain;
        world.Player(Keeper).NextFreeImpTick = GameTick.Zero;
        world.Player(4).NextFreeImpTick = GameTick.Zero;
        var simulation = new GameSimulation(database, world, 5, [new ImpSupplySystem()]);
        var events = new ListEventSink();
        simulation.ObserveWith(events);

        simulation.Tick();

        SimEvent[] births = [.. events.Events.Where(e => e.Kind == "imp_generated")];
        Assert.Equal(2, births.Length);
        Assert.StartsWith("player=4 ", births[0].Detail);
        Assert.StartsWith("player=3 ", births[1].Detail);
    }

    [Fact]
    public void AFreeCastWaitsUntilStrictlyAfterItsNativeTurnDeadline()
    {
        Run run = WithAHeart();
        run.World.Player(Keeper).NextFreeImpTick = new GameTick(2);
        run.Ticks(2); // Native turns 1 and 2.
        Assert.Empty(run.World.Creatures);
        run.Tick(); // Native turn 3.
        Assert.Single(run.World.Shots);
        Assert.Equal(new GameTick(23), run.World.Player(Keeper).NextFreeImpTick);
        run.Tick();
        Assert.Single(run.World.Creatures);
    }

    // ---- the free supply --------------------------------------------------

    [Fact]
    public void FreeCast004BB57EWrapsTheStoredNativeDeadlineToThirtyTwoBits()
    {
        Run run = WithAHeart();
        typeof(WorldState).GetProperty(nameof(WorldState.CurrentTick))!
            .SetValue(run.World, new GameTick(0xFFFFFFEF));
        run.Tick(); // Native now FFFFFFF0 plus the twenty-turn interval wraps to 4.
        Assert.Equal(new GameTick(4), run.World.Player(Keeper).NextFreeImpTick);
        run.Tick();
        Assert.Single(run.World.Creatures);
    }

    [Fact]
    public void AFallenKeeperWithRetainedHeartTilesReceivesNoFreeImps()
    {
        Run run = WithAHeart();
        HeartRuin.Set(run.World, Keeper, true);
        run.World.Player(Keeper).KilledByPlayerId = 2;

        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 6);

        Assert.Equal(Keeper, run.World.Tile(Dk2TerrainFixture.HeartTile.X, Dk2TerrainFixture.HeartTile.Y).OwnerPlayerId);
        Assert.Equal(Dk2TerrainFixture.DungeonHeartTerrain, run.World.Tile(Dk2TerrainFixture.HeartTile.X, Dk2TerrainFixture.HeartTile.Y).TerrainId);
        Assert.Equal(0, run.Imps);
        Assert.Empty(run.Of("imp_generated"));
        Assert.Equal(new GameTick(0), run.World.Player(Keeper).NextFreeImpTick);
    }

    /// <summary>Native capture Q716FreeImps (2026-11-02), keepers 3 and 4 due the same turn: the
    /// cast turn draws both angles in active-list order and leaves two shots, no imp; the next
    /// turn the shots die newest first, and each makes its imp with Creature_Construct's name and
    /// blood-group draws (0x00491929, 0x004919E4) and then the heading (0x004AD957).</summary>
    [Fact]
    public void TwoKeepersFreeCastsMakeTheirImpsTheNextTurnNewestShotFirst()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [Keeper, (byte)4]);
        Dk2TerrainFixture.HeartRoom(world, database, Keeper);
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 8; x <= 12; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = 4;
            }
        }

        world.Tile(10, 6).TerrainId = Dk2TerrainFixture.DungeonHeartTerrain;
        world.Player(Keeper).NextFreeImpTick = GameTick.Zero;
        world.Player(4).NextFreeImpTick = GameTick.Zero;
        var simulation = new GameSimulation(database, world, 5, [new ShotSystem(), new ImpSupplySystem()]);

        var expected = new SimRandom(5);
        int angle4 = expected.NextInt(0x800), angle3 = expected.NextInt(0x800);
        int Identity()
        {
            expected.NextInt(CreatureIdentityRules.NameCount);
            expected.NextInt(CreatureIdentityRules.BloodGroupCount - 1);
            return expected.NextInt(0x800);
        }
        int heading3 = Identity(), heading4 = Identity();

        simulation.Tick();
        Assert.Empty(world.Creatures);
        Assert.Equal([(byte)4, Keeper], world.Shots.Select(s => s.OwnerPlayerId));

        simulation.Tick();
        Assert.Empty(world.Shots);
        CreatureState imp3 = Assert.Single(world.Creatures, c => c.OwnerPlayerId == Keeper);
        CreatureState imp4 = Assert.Single(world.Creatures, c => c.OwnerPlayerId == 4);
        Assert.Equal((RingPoint(Dk2TerrainFixture.HeartTile, angle3), heading3), ((imp3.PosX, imp3.PosY), imp3.Heading));
        Assert.Equal((RingPoint(new TilePos(10, 6), angle4), heading4), ((imp4.PosX, imp4.PosY), imp4.Heading));
    }

    /// <summary>A free imp is a Create Imp cast (0x004BB2A0 → 0x004BBD30): the tick's first draw is
    /// its angle, and the next turn its imp is born 0x2000 from the Heart tile's centre at X + sin, Y - cos, half a tile
    /// up in state 214. The height is STRONGLY INFERRED: no capture shows a free cast's shot
    /// raised to the floor.</summary>
    [Fact]
    public void AFreeImpIsCastAtTheDrawnRingPointHalfATileUp()
    {
        (WorldState world, GameSimulation sim, _) = FreeSupplyOnly(seed: 5);
        int angle = new SimRandom(5).NextInt(0x800);

        sim.Run(2);

        CreatureState imp = Assert.Single(world.Creatures);
        Assert.Equal(RingPoint(Dk2TerrainFixture.HeartTile, angle), (imp.PosX, imp.PosY));
        Assert.Equal((ImpCreationRules.FallingState, ImpCreationRules.BirthHeightAboveFloor),
            (imp.Dk2StateId, imp.PosZ));

    }

    [Fact]
    public void AFreeImpLandsWithItsBirthTrail()
    {
        Run run = WithAHeart();
        run.Ticks(2);
        CreatureState imp = Assert.Single(run.World.Creatures);
        Assert.Equal(ImpCreationRules.FallingState, imp.Dk2StateId);

        for (int i = 0; i < 20 && imp.Dk2StateId == ImpCreationRules.FallingState; i++)
        {
            run.Tick();
        }

        Assert.NotEqual(ImpCreationRules.FallingState, imp.Dk2StateId);
        ViewEffectRequest trail = Assert.Single(run.Events.Events,
            e => e.EffectRequest?.EffectId == ImpCreationRules.BirthEffect).EffectRequest!.Value;
        Assert.Equal((imp.PosX, imp.PosY), (trail.Position.X.Raw, trail.Position.Y.Raw));
    }

    /// <summary>A Heart ruined at load never set DungeonHeartPosition, so the cast aims from (1,1)
    /// (0x004B883E); a point off the map or on rock makes nothing and the deadline still moves.</summary>
    [Fact]
    public void ARuinedAtLoadHeartsFreeCastAimsFromOneOneAndMayBeRefused()
    {
        bool made = false, refused = false;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            (WorldState world, GameSimulation sim, _) = FreeSupplyOnly(seed);
            HeartRuin.Set(world, Keeper, true);
            int angle = new SimRandom(seed).NextInt(0x800);
            (int x, int y) = RingPoint(new TilePos(1, 1), angle);

            sim.Run(2);

            bool open = x >= 0 && y >= 0 && world.Contains(new TilePos(x >> 12, y >> 12))
                && world.Tile(x >> 12, y >> 12).TerrainId == Dk2TerrainFixture.ClaimedPath;
            if (open)
            {
                CreatureState imp = Assert.Single(world.Creatures);
                Assert.Equal((x, y), (imp.PosX, imp.PosY));
                made = true;
            }
            else
            {
                Assert.Empty(world.Creatures);
                refused = true;
            }
            Assert.NotEqual(GameTick.Zero, world.Player(Keeper).NextFreeImpTick);
        }
        Assert.True(made && refused);
    }

    /// <summary>The upgraded cast fires shot 60, whose process 36 (0x004AFE50) faces the imp one
    /// of four ways, random(4) &lt;&lt; 9; process 1's draw is random(0x800).</summary>
    [Fact]
    public void AnUpgradedFreeImpFacesACardinalHeading()
    {
        (WorldState world, GameSimulation sim, _) = FreeSupplyOnly(seed: 5);
        world.SetAvailability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, ResearchTreeRules.Available);
        world.SetUpgraded(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, true);

        sim.Run(ImpSupplyRules.FreeImpIntervalTicks(sim.Database) * 3 + 2);

        Assert.NotEmpty(world.Creatures);
        Assert.All(world.Creatures, imp => Assert.Equal(0, imp.Heading & 0x1FF));
    }

    /// <summary>Process 1 with more than one creature (<c>Data2</c>): the ring offset only chooses
    /// where each is allocated, and the worker arm puts every one back on the shot's own point
    /// (0x004AD9B4). No shipped Create Imp makes more than one.</summary>
    [Fact]
    public void ACreateCreatureShotForTwoPutsBothImpsOnItsOwnPoint()
    {
        (WorldState world, GameSimulation sim, _) = FreeSupplyOnly(seed: 5);
        world.Player(Keeper).NextFreeImpTick = new GameTick(uint.MaxValue);
        int x = CreatureState.CentreOf(2) + 300, y = CreatureState.CentreOf(4) + 700;
        Combat.ShotRules.Spawn(world, sim.Database.Shots[2], new PlayerId(Keeper), x, y, Dk2TerrainFixture.ImpCreatureId, 2,
            0, Combat.FightTargetKind.None, -1, new PlayerId(Keeper), -1, x, y);

        sim.Tick();

        Assert.Equal(2, world.Creatures.Count);
        Assert.All(world.Creatures, imp =>
            Assert.Equal((x, y, ImpCreationRules.FallingState), (imp.PosX, imp.PosY, imp.Dk2StateId)));
    }

    private static (int X, int Y) RingPoint(TilePos origin, int angle)
    {
        return (CreatureState.CentreOf(origin.X) + ((TrapRules.Sine(angle) * 0x2000) >> 16),
         CreatureState.CentreOf(origin.Y) - ((TrapRules.Cosine(angle) * 0x2000) >> 16));
    }

    /// <summary>The Heart room with free supply due now and nothing else running but the shots, so
    /// the tick's first draw is the free cast's angle and the next tick's are its imp's.</summary>
    private static (WorldState, GameSimulation, ListEventSink) FreeSupplyOnly(ulong seed)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [Keeper]);
        Dk2TerrainFixture.HeartRoom(world, database, Keeper);
        world.Player(Keeper).NextFreeImpTick = GameTick.Zero;
        var sim = new GameSimulation(database, world, seed, [new ShotSystem(), new ImpSupplySystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (world, sim, events);
    }

    [Fact]
    public void AKeeperWithNoImpsIsGivenFourOfThem()
    {
        Run run = WithAHeart();
        int minimum = ImpSupplyRules.MinimumImps(run.Db);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);

        run.Ticks(interval * minimum + 1);

        Assert.Equal(minimum, run.Imps);
        Assert.Equal(minimum, run.Of("imp_generated").Count());
    }

    [Fact]
    public void TheFreeImpsArriveOneEveryInterval_NotAllAtOnce()
    {
        // TimeBeforeFreeImpGeneratedSeconds is the gap between them, which is
        // what the owner measured by emptying a dungeon of imps and watching.
        Run run = WithAHeart();
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);

        run.Ticks(interval * 4 + 1);

        var at = run.Of("imp_generated").Select(e => e.Tick.Value).ToList();
        Assert.Equal(4, at.Count);
        for (int i = 1; i < at.Count; i++)
        {
            Assert.Equal(interval + 1, (int)(at[i] - at[i - 1]));
        }
    }

    [Fact]
    public void TheFourthImpIsTheLastFreeOne()
    {
        Run run = WithAHeart();
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);

        run.Ticks(interval * 12);

        Assert.Equal(ImpSupplyRules.MinimumImps(run.Db), run.Imps);
    }

    [Fact]
    public void KillOneAndItComesBack()
    {
        // The floor is a floor, not a starting allowance: this is the rule the
        // owner established by dropping every imp into the heart.
        Run run = WithAHeart();
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 5);
        Assert.Equal(4, run.Imps);

        run.World.RemoveCreature(run.World.Creatures[0].Id);
        Assert.Equal(3, run.Imps);

        run.Ticks(interval + 1);
        Assert.Equal(4, run.Imps);
    }

    [Fact]
    public void AReplacementAfterALongSpellAtFullStrengthArrivesAtOnce()
    {
        // CONFIRMED (owner, filmed 2026-09-05): thirty seconds sitting at exactly
        // four imps, then one imp dropped into the dungeon heart, and the
        // replacement walking around about 1.4 seconds later — not five. The
        // original keeps a DEADLINE and writes it only when an imp is made, so a
        // keeper who has not been owed one for half a minute has a deadline half a
        // minute in the past and the very next evaluation pays out.
        Run run = WithAHeart();
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 4);
        Assert.Equal(4, run.Imps);

        run.Ticks(interval * 20);
        int before = run.Of("imp_generated").Count();

        run.World.RemoveCreature(run.World.Creatures[0].Id);
        run.Ticks(2); // The cast, then the shot's imp.

        Assert.Equal(4, run.Imps);
        Assert.Equal(before + 1, run.Of("imp_generated").Count());
    }

    [Fact]
    public void OnlyTheFirstReplacementIsFree_TheRestAreAnIntervalApart()
    {
        // The other half of the recording: "when several Imps were missing,
        // subsequent replacements appeared at approximately 5-second intervals".
        // So the deadline being stale buys exactly one immediate imp, and from
        // there the interval governs.
        Run run = WithAHeart();
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 4);
        run.Ticks(interval * 20);

        for (int i = 0; i < 3; i++)
        {
            run.World.RemoveCreature(run.World.Creatures[0].Id);
        }

        Assert.Equal(1, run.Imps);

        long from = run.Sim.CurrentTick.Value;
        run.Ticks(interval * 3);

        var at = run.Of("imp_generated")
            .Where(e => e.Tick.Value >= from)
            .Select(e => e.Tick.Value - from)
            .ToList();

        Assert.Equal(3, at.Count);
        Assert.Equal(0, at[0]);
        Assert.Equal(interval + 1, at[1]);
        Assert.Equal((interval + 1) * 2, at[2]);
    }

    [Fact]
    public void AKeeperWithNowhereToPutAnImpStillBurnsTheInterval()
    {
        // The original advances the deadline without looking at whether the cast
        // succeeded (0x004BB57E follows the call), so a cast whose ring point is
        // solid places nothing and still pays the interval; its shot's process
        // refuses the point the next turn.
        Run run = WithAHeart();
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        SetRing(run.World, Dk2TerrainFixture.Rock);

        run.Ticks(interval * 4 + 1);
        Assert.Equal(0, run.Imps);
        Assert.NotEmpty(run.Of("imp_generated"));
        Assert.NotEmpty(run.Of("creature_creation_refused"));

        // Now give them somewhere to put one, one tick after a deadline was set.
        SetRing(run.World, Dk2TerrainFixture.ClaimedPath);

        run.Tick();
        Assert.Equal(0, run.Imps);

        run.Ticks(interval);
        Assert.Equal(1, run.Imps);
    }

    [Fact]
    public void NoDungeonHeartMeansNoImps()
    {
        // Only the Heart's opening arms the free-imp deadline (0x004D9ECD), so a keeper
        // without a Heart never casts; losing one is defeat (Q40).
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [Keeper]);
        Dk2TerrainFixture.HeartRoom(world, database, Keeper, heart: false);
        var simulation = new GameSimulation(database, world, 5,
            [new DungeonHeartSystem(), new ShotSystem(), new ImpSupplySystem()]);

        simulation.Run(ImpSupplyRules.FreeImpIntervalTicks(database) * 6);

        Assert.Empty(world.Creatures);
        Assert.Equal(new GameTick(uint.MaxValue), world.Player(Keeper).NextFreeImpTick);
    }

    /// <summary>Sets every tile of <see cref="Dk2TerrainFixture.HeartRoom"/> but the Heart's to
    /// <paramref name="terrain"/>: rock leaves no ring point a free cast can use.</summary>
    private static void SetRing(WorldState world, byte terrain)
    {
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                if (new TilePos(x, y) != Dk2TerrainFixture.HeartTile)
                {
                    world.Tile(x, y).TerrainId = terrain;
                }
            }
        }
    }

    // ---- Create Imp -------------------------------------------------------

    [Theory]
    [InlineData(681, 1337)]
    [InlineData(3567, 36)]
    public void AnExactCastPreservesItsPositionAndDoesNotInventAWalk(int fractionX, int fractionY)
    {
        Run run = WithAHeart(mana: 10_000);
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 5);
        var position = new FpPosition2(new Fp32(2 * Fp32.One + fractionX),
            new Fp32(3 * Fp32.One + fractionY));
        int mana = run.Mana;
        int cost = ImpSupplyRules.CreateImpCost(run.World, run.Db, Keeper);

        run.Tick(new CreateImpCommand(Keeper, position));

        CreatureState imp = run.World.Creatures[^1];
        Assert.Equal(position.Tile, imp.Tile);
        Assert.Equal((position.X.Raw, position.Y.Raw), (imp.PosX, imp.PosY));
        Assert.Equal((imp.PosX, imp.PosY), (imp.LastPosX, imp.LastPosY));
        Assert.False(imp.HasRoute);
        Assert.Equal(mana - cost, run.Mana);
    }

    [Fact]
    public void AnExactCastStillRequiresPermissionOnItsContainingTile()
    {
        Run run = WithAHeart(mana: 10_000);
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 5);
        int mana = run.Mana;
        run.Tick(new CreateImpCommand(Keeper,
            new FpPosition2(new Fp32(6 * Fp32.One + 681), new Fp32(3 * Fp32.One + 1337))));
        Assert.Equal(4, run.Imps);
        Assert.Equal(mana, run.Mana);
        Assert.Contains(run.Of("create_imp_refused"), e => e.Detail.Contains("reason=location"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void AnExactCastOutsideTheMapCannotWrapOntoAnOwnedTile(int x)
    {
        Run run = WithAHeart(mana: 10_000);
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 5);
        int mana = run.Mana;
        run.Tick(new CreateImpCommand(Keeper,
            new FpPosition2(new Fp32(x), new Fp32(3 * Fp32.One + 1337))));
        Assert.Equal(4, run.Imps);
        Assert.Equal(mana, run.Mana);
    }

    [Fact]
    public void CreateImpBuysAnImpAndSpendsTheMana()
    {
        Run run = WithAHeart(mana: 10_000);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 5);          // let the free four arrive first
        int before = run.Mana;

        run.Tick(new CreateImpCommand(Keeper));

        Assert.Equal(5, run.Imps);
        Assert.Equal(before - ImpSupplyRules.CreateImpBaseCost(run.Db), run.Mana);
        Assert.Contains(run.Of("imp_created"), e => e.Detail.Contains("cost=1500"));
    }

    /// <summary>A cast onto a tile (packet action 54) makes the imp there, not at the heart,
    /// when the tile passes the position permission: here the keeper's own claimed floor.</summary>
    [Fact]
    public void CreateImpCastOntoTheKeepersOwnFloorMakesTheImpThere()
    {
        Run run = WithAHeart(mana: 10_000);
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 5);
        var at = new TilePos(2, 3);

        run.Tick(new CreateImpCommand(Keeper, at));

        Assert.Equal(5, run.Imps);
        Assert.Contains(run.Of("imp_created"), e => e.Detail.Contains("at=(2,3)"));
        Assert.Contains(run.World.Creatures, c => c.Tile == at);
        CreatureState made = run.World.Creatures[^1];
        Assert.Equal((CreatureState.CentreOf(at.X), CreatureState.CentreOf(at.Y)), (made.PosX, made.PosY));
    }

    /// <summary>Location selector 1 (<c>0x00517B80</c>) wants land of the caster's own or an
    /// ally's, never neutral or unowned. DK2's seeded Level 2 replays (ADR-0312): six casts on
    /// neutral dirt made nothing; the same six on claimed floor made six imps.</summary>
    [Fact]
    public void CreateImpIsRefusedOnLandTheKeeperDoesNotOwn()
    {
        Run run = WithAHeart(mana: 10_000);
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 5);
        ref TileState dirt = ref run.World.Tile(6, 3);
        dirt.TerrainId = Dk2TerrainFixture.DirtPath;
        dirt.OwnerPlayerId = PlayerIds.Unowned;
        int before = run.Mana;

        run.Tick(new CreateImpCommand(Keeper, new TilePos(6, 3)));

        Assert.Equal(4, run.Imps);
        Assert.Equal(before, run.Mana);
        Assert.Contains(run.Of("create_imp_refused"), e => e.Detail.Contains("at=(6,3) reason=location"));
        Assert.Empty(run.Of("imp_created"));
    }

    /// <summary>Level 2 researches Create Imp (its script waits on spell 4 being available), and
    /// DK2's cast permission reads the keeper's row first. A row below AVAILABLE refuses the cast;
    /// no row at all is read as available, so a fixture without the table still buys.</summary>
    [Fact]
    public void CreateImpIsRefusedWhileTheSpellIsNotYetResearched()
    {
        Run run = WithAHeart(mana: 10_000);
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 5);
        run.World.SetAvailability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, 2);

        run.Tick(new CreateImpCommand(Keeper, new TilePos(2, 3)));
        Assert.Equal(4, run.Imps);
        Assert.Contains(run.Of("create_imp_refused"), e => e.Detail.Contains("reason=not_available"));

        run.World.SetAvailability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, ResearchTreeRules.Available);
        run.Tick(new CreateImpCommand(Keeper, new TilePos(2, 3)));
        Assert.Equal(5, run.Imps);
    }

    /// <summary>A new imp lands as a dropped one does and spends its one look around the landing
    /// tile (DK2 Level 2 seed 04: the four imps cast at (14,24) reinforce the walls beside them
    /// instead of walking nine tiles to the marked one). The look is what emits either event.</summary>
    [Fact]
    public void ACreatedImpLooksAroundWhereItLandedLikeADroppedOne()
    {
        Run run = WithAHeart(mana: 10_000);
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) * 5);

        run.Tick(new CreateImpCommand(Keeper, new TilePos(2, 3)));
        string made = run.Of("creature_created").Last().Detail;
        string id = made.Split("creature=")[1].Split(' ')[0];
        run.Ticks(4); // The fall, states 11 and 10, then the look.

        Assert.Contains(run.Events.Events, e =>
            e.Kind is "dropped_onto_work" or "dropped_onto_nothing" && e.Detail.Contains($"imp={id} "));
    }

    [Fact]
    public void EachBoughtImpCostsFifteenHundredMore()
    {
        // The rule that stops a rich keeper spamming imps: 1500, then 3000, then
        // 4500. The base is DK2's own — the mana cost on its Create Imp record —
        // and the escalation is the owner's description (Q54).
        Run run = WithAHeart(mana: 100_000);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 5);

        var costs = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            int before = run.Mana;
            run.Tick(new CreateImpCommand(Keeper));
            costs.Add(before - run.Mana);
        }

        Assert.Equal([1500, 3000, 4500], costs);
        Assert.Equal(7, run.Imps);
    }

    /// <summary>
    /// <b>The free four are free, and the price falls back.</b> CONFIRMED by the
    /// owner: "if you drop down to 4 (something killed your imps), cost also
    /// drops to base 1500".
    ///
    /// This is what makes the cost a function of the imps a keeper <i>has</i>
    /// rather than a tally of what they have ever bought — and it is the whole
    /// difference between the implemented rule and the obvious alternative,
    /// which would keep charging 4500 for a keeper who had been wiped out.
    /// </summary>
    [Fact]
    public void LosingImpsPutsThePriceBackToTheBase()
    {
        Run run = WithAHeart(mana: 100_000);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 5);

        run.Tick(new CreateImpCommand(Keeper));
        run.Tick(new CreateImpCommand(Keeper));
        Assert.Equal(6, run.Imps);
        Assert.Equal(4500, ImpSupplyRules.CreateImpCost(run.World, run.Db, Keeper));

        // Something kills the two bought ones. The keeper is back on their free
        // four, so the next imp is back to base price.
        run.World.RemoveCreature(run.World.Creatures[^1].Id);
        run.World.RemoveCreature(run.World.Creatures[^1].Id);

        Assert.Equal(4, run.Imps);
        Assert.Equal(
            ImpSupplyRules.CreateImpBaseCost(run.Db),
            ImpSupplyRules.CreateImpCost(run.World, run.Db, Keeper));

        run.Tick(new CreateImpCommand(Keeper));
        Assert.Contains("cost=1500", run.Of("imp_created").Last().Detail);
    }

    [Fact]
    public void AKeeperWhoCannotAffordAnImpGetsNothingAndIsToldWhy()
    {
        Run run = WithAHeart(mana: 100);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 5);

        // This keeper's land pays them while they wait, so the assertion is that
        // mana never went DOWN, not that it stayed at 100. It is still short of
        // the 1500 the spell wants.
        int before = run.Mana;
        Assert.True(before < ImpSupplyRules.CreateImpBaseCost(run.Db),
            $"the keeper earned {before} while waiting, which is enough to buy an imp");

        run.Tick(new CreateImpCommand(Keeper));

        Assert.Equal(4, run.Imps);
        Assert.True(run.Mana >= before, $"mana fell from {before} to {run.Mana} on a refused cast");
        SimEvent refused = Assert.Single(run.Of("create_imp_refused"));
        Assert.Contains("reason=not_enough_mana", refused.Detail);
        Assert.Contains("cost=1500", refused.Detail);
    }

    [Fact]
    public void BuyingAnImpWithNoHeartIsRefused_AndCostsNothing()
    {
        Run run = WithAHeart(mana: 10_000, heart: false);

        run.Tick(new CreateImpCommand(Keeper));

        Assert.Equal(0, run.Imps);
        Assert.Equal(10_000, run.Mana);
        Assert.Contains(run.Of("create_imp_refused"), e => e.Detail.Contains("reason=no_dungeon_heart"));
    }

    /// <summary>
    /// <b>The first thing in this simulation that spends mana.</b> Worth its own
    /// test: until now every scenario run said "mana here is income only, nothing
    /// spends it", and that sentence is now false.
    /// </summary>
    [Fact]
    public void ManaCanNowGoDown_NotJustUp()
    {
        Run run = WithAHeart(mana: 5_000);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 5);

        int peak = run.Mana;
        run.Tick(new CreateImpCommand(Keeper));

        Assert.True(run.Mana < peak, $"mana did not fall: {peak} -> {run.Mana}");
    }

    // ---- the gate ---------------------------------------------------------

    [Fact]
    public void AnImpDeadlineSurvivesASnapshot()
    {
        Run run = WithAHeart();
        run.Ticks(ImpSupplyRules.FreeImpIntervalTicks(run.Db) / 2);

        byte[] saved = WorldSnapshot.ToBytes(run.Sim);
        GameSimulation restored = WorldSnapshot.FromBytes(
            saved, Dk2TerrainFixture.Database(), Dk2TerrainFixture.SystemsWithout<DungeonHeartSystem>());

        Assert.Equal(run.Sim.StateHash(), restored.StateHash());

        for (int i = 0; i < 400; i++)
        {
            run.Tick();
            restored.Tick();
            Assert.Equal(run.Sim.StateHash(), restored.StateHash());
        }
    }

    // ---- only a keeper is staffed (Q91) -----------------------------------

    /// <summary>
    /// The same dungeon, but the heart and the land belong to whichever id is
    /// asked for — so a non-keeper can be given everything a keeper has and
    /// still get nothing.
    /// </summary>
    private static Run WithAHeartFor(byte owner, int mana = 0)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            database, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Good,
                                                PlayerIds.Neutral, Keeper]);

        // Hand the whole starting room over, then put a heart in it.
        Dk2TerrainFixture.HeartRoom(world, database, owner);

        world.Player(owner).Mana = mana;
        world.Player(owner).NextFreeImpTick = GameTick.Zero;

        var sim = new GameSimulation(database, world, 5, Dk2TerrainFixture.SystemsWithout<DungeonHeartSystem>());
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return new Run(sim, sink, database);
    }

    [Theory]
    [InlineData(PlayerIds.Unowned)]
    [InlineData(PlayerIds.Good)]
    [InlineData(PlayerIds.Neutral)]
    public void ANonKeeperIsNeverGivenFreeImpsEvenWithAHeartOfItsOwn(byte notAKeeper)
    {
        // The defect Q91 named: ImpSupplySystem looped every player, and 0, 1 and
        // 2 are all real ids that own real terrain — 167 of the campaign's portals
        // belong to Neutral. It was harmless only because no shipped level gives
        // any of them a dungeon heart, so the rule held because of a fact about
        // the levels rather than because anything checked it. This test gives them
        // the heart; before the gate, the hero side staffed itself with imps.
        Run run = WithAHeartFor(notAKeeper);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);

        run.Ticks(interval * (ImpSupplyRules.MinimumImps(run.Db) + 2));

        Assert.Empty(run.World.Creatures);
        Assert.Empty(run.Of("imp_generated"));
    }

    [Fact]
    public void AKeeperWithTheSameHeartIsStaffed_WhichIsWhatMakesTheGateAGate()
    {
        // The control. A guard that refuses everybody proves nothing, so the
        // identical world with a keeper's id on it must still produce imps.
        Run run = WithAHeartFor(Keeper);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);

        run.Ticks(interval * ImpSupplyRules.MinimumImps(run.Db) + 1);

        Assert.Equal(ImpSupplyRules.MinimumImps(run.Db), run.Imps);
    }

    [Theory]
    [InlineData(PlayerIds.Good)]
    [InlineData(PlayerIds.Neutral)]
    public void ANonKeeperCannotCastCreateImpHoweverMuchManaItHolds(byte notAKeeper)
    {
        // Refused *distinctly* from "no such player": these ids exist and own
        // terrain. They simply may not have imps.
        Run run = WithAHeartFor(notAKeeper, mana: 100_000);

        run.Tick(new CreateImpCommand(notAKeeper));

        Assert.Empty(run.World.Creatures);
        Assert.Contains(run.Of("create_imp_refused"),
            e => e.Detail.Contains("reason=not_a_keeper"));

        // And the mana is untouched, because the refusal happens before the
        // cost is even looked up.
        Assert.Equal(100_000, run.World.Player(notAKeeper).Mana);
    }

    // ---- one-shot spend (Q1132) --------------------------------------------

    /// <summary>Q1132: the native cast debits the mana and adds the same saved cost to the
    /// player's one-shot spend (0x004BBEFA-0x004BBF0F), the mana-loss rate the HUD reads;
    /// ours debited and dropped it. The cost is the one computed BEFORE the imp exists, so
    /// with the free four the first bought imp books 1500, not the 3000 the next one would
    /// cost. The sample is taken between payments: the warm-up's last payment (tick 99,
    /// turn 100) zeroed the counter, and the next is not due until turn 104, so the
    /// purchase tick's increment survives to be read; the payment that follows is what
    /// resets the counter, not the purchase.</summary>
    [Fact]
    public void ABoughtImpAddsItsPreCreationCostToTheOneShotSpentCounter_AndTheNextPaymentResetsIt()
    {
        Run run = WithAHeart(mana: 10_000);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(run.Db);
        run.Ticks(interval * 5); // the free four arrive; a payment stamps every fourth tick, last at turn 100

        uint stamp = run.World.Player(Keeper).LastManaPayment;
        Assert.Equal(0, run.World.Player(Keeper).OneShotManaSpent);
        int cost = ImpSupplyRules.CreateImpCost(run.World, run.Db, Keeper);
        int mana = run.Mana;

        run.Tick(new CreateImpCommand(Keeper)); // between payments: turn 101, the next is due 104

        Assert.Equal(5, run.Imps);
        Assert.Single(run.Of("imp_created"));
        Assert.Equal(mana - cost, run.Mana);
        Assert.Equal(stamp, run.World.Player(Keeper).LastManaPayment); // the purchase tick is not a payment
        Assert.Equal(cost, run.World.Player(Keeper).OneShotManaSpent); // the same pre-creation cost

        for (int i = 0; i < 5 && run.World.Player(Keeper).LastManaPayment == stamp; i++)
        {
            run.Tick();
        }

        Assert.NotEqual(stamp, run.World.Player(Keeper).LastManaPayment); // the actual next payment landed
        Assert.Equal(0, run.World.Player(Keeper).OneShotManaSpent); // ... and it, not the purchase, resets the counter
    }

    /// <summary>The free supply bypasses the bought cast entirely (0x004BB2A0 casts it free), so a
    /// free cast books no one-shot spend. The sample is taken at the first free-cast boundary,
    /// turn 1: the first payment is not due until turn 4, and the stamp is still 0 after the tick
    /// — 0 is "never paid", since a payment stamps turn 4 or later — so no reset could have
    /// masked the observation.</summary>
    [Fact]
    public void FreeSupplyAddsNoOneShotSpent()
    {
        Run run = WithAHeart();
        uint stamp = run.World.Player(Keeper).LastManaPayment;
        Assert.Equal(0u, stamp); // no payment yet

        run.Tick(); // the first free cast, turn 1; the first payment is due turn 4

        Assert.Single(run.Of("imp_generated"));
        Assert.Equal(new GameTick(21), run.World.Player(Keeper).NextFreeImpTick); // the free path ran
        Assert.Equal(stamp, run.World.Player(Keeper).LastManaPayment); // no payment masked the sample
        Assert.Equal(0, run.World.Player(Keeper).OneShotManaSpent);
    }

    /// <summary>A refused purchase books nothing: neither the debit nor the one-shot spend. Both
    /// refusals run on the proven boundary the paid test establishes — the last warm-up payment
    /// stamped turn 100, so the purchase tick is between payments and a payment follows it —
    /// which is what makes the zero a proof rather than a reset's residue.</summary>
    [Fact]
    public void ARefusedCreateImpAddsNoOneShotSpent()
    {
        // Not enough mana: the keeper's land pays while he waits, but stays below the cost.
        Run poor = WithAHeart(mana: 100);
        int interval = ImpSupplyRules.FreeImpIntervalTicks(poor.Db);
        poor.Ticks(interval * 5);
        int poorMana = poor.Mana;
        Assert.True(poorMana < ImpSupplyRules.CreateImpBaseCost(poor.Db),
            $"the keeper earned {poorMana} while waiting, which is enough to buy an imp");

        poor.Tick(new CreateImpCommand(Keeper));

        Assert.Equal(4, poor.Imps);
        Assert.True(poor.Mana >= poorMana, $"mana fell from {poorMana} to {poor.Mana} on a refused cast");
        Assert.Contains(poor.Of("create_imp_refused"), e => e.Detail.Contains("reason=not_enough_mana"));
        Assert.Equal(0, poor.World.Player(Keeper).OneShotManaSpent);

        // No valid point: the tile is land the keeper does not own.
        Run land = WithAHeart(mana: 10_000);
        land.Ticks(ImpSupplyRules.FreeImpIntervalTicks(land.Db) * 5);
        ref TileState dirt = ref land.World.Tile(6, 3);
        dirt.TerrainId = Dk2TerrainFixture.DirtPath;
        dirt.OwnerPlayerId = PlayerIds.Unowned;
        int landMana = land.Mana;

        land.Tick(new CreateImpCommand(Keeper, new TilePos(6, 3)));

        Assert.Equal(4, land.Imps);
        Assert.Equal(landMana, land.Mana);
        Assert.Contains(land.Of("create_imp_refused"), e => e.Detail.Contains("at=(6,3) reason=location"));
        Assert.Equal(0, land.World.Player(Keeper).OneShotManaSpent);
    }
}
