// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>A marked hero's withdrawal to a Hero Lair point and state 266 (<c>0x004611D0</c>, <c>0x00461B50</c>, Q372).</summary>
public sealed class RecuperateTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const int Recuperating = 266;
    private const int TravelToPoint = 6;
    private const int Engaging = 199;

    /// <summary>The fixture's Knight is fearless, and so never asks (<c>0x0045EDA0</c>).</summary>
    private const byte FearfulKnightId = 90;

    private const int Size = 40;
    private static readonly TilePos Fight = new TilePos(20, 20);

    /// <summary>The whole pipeline: a hurt marked Knight leaves the fight at a run for the marked point, and is in 266
    /// once there.</summary>
    [Fact]
    public void AHurtMarkedHeroRunsToTheLairPointAndRecuperates()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, flags: 9 | 0x10);
        CreatureState foe = world.SpawnCreature(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(21, 20));
        Point(db, world, 1, new TilePos(30, 30), marked: true);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());

        for (int i = 0; i < 20 && knight.UtilityNewState != Recuperating; i++)
        {
            sim.Tick();
        }

        Assert.Equal((TravelToPoint, Recuperating), (knight.Dk2StateId, (int)knight.UtilityNewState));
        Assert.True(knight.Running);
        Assert.Equal(CombatRules.NoTarget, knight.FightTargetId);
        world.RemoveCreature(foe.Id);

        for (int i = 0; i < 400 && knight.Dk2StateId != Recuperating; i++)
        {
            sim.Tick();
        }

        Assert.Equal(Recuperating, knight.Dk2StateId);
        Assert.Equal(new TilePos(30, 30), knight.Tile);
        Assert.False(knight.Running);   // the combat leave hook, run on arrival (0x0047A992)
    }

    /// <summary>Unmarked, or with no marked point to reach, a hero fights on (<c>0x0045EDC0</c>, <c>0x00461202</c>).</summary>
    [Theory]
    [InlineData(9, true, true)]
    [InlineData(9 | 0x10, false, true)]
    [InlineData(9 | 0x10, true, false)]
    public void WithoutTheMarkThePointOrAWayItFightsOn(int flags, bool marked, bool reachable)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, (byte)flags);
        world.SpawnCreature(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(21, 20));
        var place = new TilePos(30, 30);
        Point(db, world, 1, place, marked);
        if (!reachable)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    world.Tile(place.X + dx, place.Y + dy).TerrainId = Dk2TerrainFixture.Rock;
                }
            }
        }

        var sim = new GameSimulation(db, world, 42, [new CombatSystem()]);
        for (int i = 0; i < 6; i++)
        {
            sim.Tick();
            Assert.NotEqual(Recuperating, knight.UtilityNewState);
        }

        Assert.Equal(CreatureActivity.Fighting, knight.Activity);
    }

    /// <summary>Hurt below a sixth, only the marked hero asks to withdraw: it counts as six tiles from home, an unmarked
    /// one as none (<c>0x0045EDC0</c>).</summary>
    [Theory]
    [InlineData(9, false)]
    [InlineData(9 | 0x10, true)]
    public void OnlyAMarkedHeroAsksToWithdraw(int flags, bool asks)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, (byte)flags);
        var hearts = new HeartSites();

        Assert.Equal(asks, FearRules.ShouldWithdraw(world, db, hearts, knight, db.CreatureById(FearfulKnightId)));
        knight.Health += 1;
        Assert.False(FearRules.ShouldWithdraw(world, db, hearts, knight, db.CreatureById(FearfulKnightId)));
    }

    /// <summary>The withdrawal itself refuses an unmarked hero (<c>0x004611FB</c>): some callers do not ask first.</summary>
    [Theory]
    [InlineData(9, false)]
    [InlineData(9 | 0x10, true)]
    public void TheWithdrawalRefusesAnUnmarkedHero(int flags, bool withdraws)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, (byte)flags);
        Point(db, world, 1, new TilePos(30, 30), marked: true);
        Assert.Equal(withdraws, Withdraw(db, world, knight, fromACombatWalk: false));
    }

    /// <summary>Anyone withdrawing from a walk of the combat group runs: the leave hook walks it first, and the run is set
    /// after (<c>0x0047A992</c>, <c>0x004617BC</c>).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AWithdrawalFromACombatWalkRuns(bool hero)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState creature = HurtKnight(db, world, 9 | 0x10);
        if (hero)
        {
            Point(db, world, 1, new TilePos(30, 30), marked: true);
        }
        else
        {
            creature = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(12, 20));
            for (int i = 0; i < 4; i++)
            {
                ref TileState tile = ref world.Tile(new TilePos(15 + (i % 2), 25 + (i / 2)));
                tile.TerrainId = Dk2TerrainFixture.TreasuryTerrain;
                tile.OwnerPlayerId = Keeper;
            }
        }

        Assert.True(Withdraw(db, world, creature, fromACombatWalk: true));
        Assert.True(creature.Running);
    }

    /// <summary>The newest marked point comes first, and the next when there is no way to it.</summary>
    [Theory]
    [InlineData(false, 30, 10)]
    [InlineData(true, 10, 30)]
    public void TheNewestPointThatCanBeReachedIsTaken(bool newestWalled, int x, int y)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, 9 | 0x10);
        Point(db, world, 1, new TilePos(30, 30), marked: true);
        Point(db, world, 2, new TilePos(10, 30), marked: true);
        Point(db, world, 3, new TilePos(30, 10), marked: true);
        Point(db, world, 4, new TilePos(12, 12), marked: false);
        if (newestWalled)
        {
            world.Tile(30, 10).TerrainId = Dk2TerrainFixture.Rock;
        }

        (int X, int Y)? found = null;
        InTick(db, world, 1, context =>
        {
            context.Navigation.Refresh();
            found = RecuperateRules.LairPoint(context, knight, db.CreatureById(knight.CreatureTypeId), []);
        });

        Assert.Equal((CreatureState.CentreOf(x), CreatureState.CentreOf(y)), found);
    }

    /// <summary>State 266 idles at exactly full health and otherwise walks to the point drawn, resuming 266; with no
    /// ground of its owner's ten tiles off it stays, and draws again each turn.</summary>
    [Theory]
    [InlineData(true, true, CreatureStateMachine.Idle)]
    [InlineData(false, true, TravelToPoint)]
    [InlineData(false, false, Recuperating)]
    public void TheHandlerWalksUntilHealthIsWhole(bool whole, bool ownGround, int state)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, 9);
        knight.Dk2StateId = Recuperating;
        int max = CreatureLevelRules.MaxHealth(db, db.CreatureById(knight.CreatureTypeId), knight.Level);
        knight.Health = whole ? max : max - 1;
        if (ownGround)
        {
            Claim(world, PlayerIds.Good);
        }

        var lcg = new Dk2Lcg(5);
        uint before = 0;
        var draws = new List<int>();
        var sim = new GameSimulation(db, world, new SimRandom(lcg),
        [
            new Caller(context =>
            {
                context.Navigation.Refresh();
                before = lcg.Seed;
            }),
            new HeroSystem(),
            new Caller(context => draws.Add(Dk2Lcg.StepsBetween(before, lcg.Seed, 50))),
        ]);
        sim.Tick();
        Assert.Equal(state, knight.Dk2StateId);
        Assert.Equal(whole ? 0 : 1, draws[0]);
        if (state == TravelToPoint)
        {
            Assert.Equal(Recuperating, (int)knight.UtilityNewState);
        }

        if (state == Recuperating)
        {
            while (draws.Sum() < 2)
            {
                sim.Tick();
                Assert.InRange(draws.Count, 1, 20);
            }

            Assert.Equal(Recuperating, knight.Dk2StateId);
        }
    }

    /// <summary>The test is equality, so a hero above its full health does not idle (<c>0x0048F187</c>).</summary>
    [Fact]
    public void AHeroAboveItsFullHealthStaysInTheState()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, 9);
        knight.Dk2StateId = Recuperating;
        knight.Health = CreatureLevelRules.MaxHealth(db, db.CreatureById(FearfulKnightId), knight.Level) + 1;

        new GameSimulation(db, world, new SimRandom(new Dk2Lcg(5)), [new HeroSystem()]).Tick();

        Assert.Equal(Recuperating, knight.Dk2StateId);
    }

    /// <summary>A recuperating hero still looks for a fight (<c>0x0045E9F0</c> runs before the handler, and 266 is not of
    /// the combat category): it fights when it is well enough, and otherwise leaves for the point again.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEnemyBesideItIsFoughtOrFled(bool badlyHurt)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, 9 | 0x10);
        int max = CreatureLevelRules.MaxHealth(db, db.CreatureById(FearfulKnightId), knight.Level);
        knight.Health = badlyHurt ? knight.Health : max - 1;
        knight.Dk2StateId = Recuperating;
        Point(db, world, 1, new TilePos(30, 30), marked: true);
        world.SpawnCreature(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(21, 20));
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        bool fought = false, left = false;
        for (int i = 0; i < 12; i++)
        {
            sim.Tick();
            fought |= knight.FightTargetId != CombatRules.NoTarget;
            left |= knight.Dk2StateId == TravelToPoint && knight.UtilityNewState == Recuperating && knight.Running;
        }

        Assert.Equal((!badlyHurt, badlyHurt), (fought, left));
    }

    /// <summary>The square's order from the drawn start: north, east, south and west sides of twenty tiles; the tiles
    /// before the start are not tried (<c>0x00461D20</c>).</summary>
    [Fact]
    public void ThePointIsTheFirstGoodTileFromTheDrawnStart()
    {
        for (uint seed = 1; seed <= 200; seed++)
        {
            (GameDatabase db, WorldState world) = Open();
            CreatureState knight = HurtKnight(db, world, 9);
            TilePos[] good = [new TilePos(15, 10), new TilePos(30, 15), new TilePos(25, 30), new TilePos(10, 25)];
            foreach (TilePos tile in good)
            {
                world.Tile(tile.X, tile.Y).OwnerPlayerId = PlayerIds.Good;
            }

            var lcg = new Dk2Lcg(seed);
            int start = 0;
            TilePos? point = null;
            new GameSimulation(db, world, new SimRandom(lcg), [new Caller(context =>
            {
                start = new Dk2Lcg(lcg.Seed).NextInt(80);
                point = Ask(context, knight);
            })]).Tick();

            TilePos? expected = start <= 5 ? good[0] : start <= 25 ? good[1] : start <= 55 ? good[2] : start <= 75 ? good[3] : null;
            Assert.Equal((start, expected), (start, point));
        }
    }

    /// <summary>Beside the map's corner the sides that lie off it are passed over.</summary>
    [Fact]
    public void ATileOffTheMapIsPassedOver()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, 9, new TilePos(3, 3));
        Claim(world, PlayerIds.Good);
        for (uint seed = 1; seed <= 100; seed++)
        {
            TilePos? point = null;
            InTick(db, world, seed, context => point = Ask(context, knight));
            Assert.True(point is null || world.Contains(point.Value.X, point.Value.Y));
        }
    }

    /// <summary>A rock, another's ground and an obstacle are passed over.</summary>
    [Theory]
    [InlineData("rock")]
    [InlineData("owner")]
    [InlineData("obstacle")]
    public void ABadTileIsPassedOver(string fault)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState knight = HurtKnight(db, world, 9);
        Claim(world, PlayerIds.Good);
        var lcg = new Dk2Lcg(4);
        TilePos? first = null, second = null;
        new GameSimulation(db, world, new SimRandom(lcg), [new Caller(context =>
        {
            uint seed = lcg.Seed;
            first = Ask(context, knight);
            TilePos at = first!.Value;
            switch (fault)
            {
                case "rock": world.Tile(at.X, at.Y).TerrainId = Dk2TerrainFixture.Rock; break;
                case "owner": world.Tile(at.X, at.Y).OwnerPlayerId = Keeper; break;
                default: world.SpawnObject(db, Obstacle(db), PlayerIds.Neutral, (at.Y * world.Width) + at.X); break;
            }

            lcg.Reseed(seed);
            second = Ask(context, knight);
        })]).Tick();

        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.Equal(1, Math.Abs(second.Value.X - first!.Value.X) + Math.Abs(second.Value.Y - first.Value.Y));
    }

    private static bool Withdraw(GameDatabase db, WorldState world, CreatureState creature, bool fromACombatWalk)
    {
        bool left = false;
        InTick(db, world, 1, context =>
        {
            context.Navigation.Refresh();
            CreatureStateMachine.TrySetState(context.Hooks, creature, Engaging);
            if (fromACombatWalk)
            {
                CreatureStateMachine.BeginTravel(context.Hooks, creature, TravelToPoint, Engaging);
            }

            var hearts = new HeartSites();
            hearts.Refresh(context.World, context.Database);
            left = FearRules.Withdraw(context, new WorldSight(context.Navigation, context.World, context.Database),
                hearts, new RoomCache(), creature, db.CreatureById(creature.CreatureTypeId), staged: null, []);
        });
        return left;
    }

    private static TilePos? Ask(SimulationContext context, CreatureState knight)
    {
        context.Navigation.Refresh();
        return RecuperateRules.Point(context, knight);
    }

    private static byte Obstacle(GameDatabase db)
    {
        return (byte)db.Objects.Values.First(o => (o.Flags & ObjectFlags.Obstacle) == ObjectFlags.Obstacle).ObjectId;
    }

    private static CreatureState HurtKnight(GameDatabase db, WorldState world, byte flags, TilePos? at = null)
    {
        CreatureState knight = world.SpawnCreature(db, FearfulKnightId, PlayerIds.Good, at ?? Fight);
        knight.Flags = flags;
        knight.Health = (CreatureLevelRules.MaxHealth(db, db.CreatureById(FearfulKnightId), 1) * 100 / 600) - 1;
        return knight;
    }

    private static void Point(GameDatabase db, WorldState world, byte id, TilePos at, bool marked)
    {
        ThingProjection.Place(world, db,
        [
            new ActionPointThing(new byte[56])
            {
                StartX = at.X, StartY = at.Y, EndX = at.X + 2, EndY = at.Y + 2, ActionPointId = id, Flags = (ushort)(marked ? 1 : 0x0C), Name = "",
            },
        ]);
    }

    private static void Claim(WorldState world, byte owner)
    {
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).OwnerPlayerId = owner;
            }
        }
    }

    private static (GameDatabase, WorldState) Open()
    {
        GameDatabase db = Dk2TerrainFixture.Database(extraCreatures:
        [
            Dk2TerrainFixture.Knight() with
            {
                CreatureId = FearfulKnightId, Flags = Dk2TerrainFixture.Knight().Flags & ~CreatureFlags.IsFearless,
            },
        ]);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(Size, Size), [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y < Size - 1; y++)
        {
            for (int x = 1; x < Size - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        return (db, world);
    }

    private static void InTick(GameDatabase db, WorldState world, uint seed, Action<SimulationContext> body)
    {
        new GameSimulation(db, world, new SimRandom(new Dk2Lcg(seed)), [new Caller(body)]).Tick();
    }

    private sealed class Caller : ISimulationSystem
    {
        private readonly Action<SimulationContext> _body;

        public Caller(Action<SimulationContext> body)
        {
            _body = body;
        }

        public string Name
        {
            get
            {
                return nameof(Caller);
            }
        }

        public void Execute(SimulationContext context)
        {
            _body(context);
        }
    }
}
