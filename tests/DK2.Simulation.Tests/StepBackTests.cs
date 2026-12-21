// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Steering;

namespace DK2.Simulation.Tests;

/// <summary>The step back <c>0x00460DA0</c> and its two vectors (combat-fear.md §3 step 8,
/// combat-spells.md §10): along the creature's own heading, twenty-four ticks of shuffle when
/// backing off and sixteen when a spell cannot be cast, with the three-tile axis fall-backs.</summary>
public class StepBackTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;

    [Fact]
    public void TheLengthsAreTwentyFourAndSixteenTicksOfShuffle()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        CreatureDef vampire = db.CreatureById(Dk2TerrainFixture.VampireCreatureId);
        // ShuffleSpeed 1638 over four ticks a second is 409 a tick (def+0x5BC).
        Assert.Equal(-((409 * 24) & ~15), FearRules.FleeStepBackLength(vampire));
        Assert.Equal(-(409 << 4), FearRules.CastStepBackLength(vampire));
    }

    [Theory]
    [InlineData(0, 0, 9808)]       // facing north (y falling): the step is south
    [InlineData(512, -9808, 0)]    // facing east: the step is west
    [InlineData(1024, 0, -9808)]   // facing south: the step is north
    public void TheVectorPointsBehindTheHeading(int heading, int x, int y)
    {
        var me = new CreatureState { Heading = heading };
        Assert.Equal((x, y), FearRules.StepBackVector(me, -9808));
    }

    /// <summary>A wall three tiles behind but not two and a half: ours used to step three tiles
    /// straight away from its target and fail; DK2's twenty-four ticks of shuffle stop short of it. The
    /// step is an impulse the physical pass (<c>0x004B2030</c>) spends in one turn at a sixteenth: the
    /// creature slides 9808 / 16 = 613 back and keeps its heading.</summary>
    [Fact]
    public void AStepShortOfTheWallBehindIsTaken_AndSlidesASixteenthOfIt()
    {
        (GameDatabase db, WorldState world) = Open(wallRow: 8);
        CreatureState vampire = Facing(db, world, heading: 0);
        int y = vampire.PosY;
        Assert.True(Run(db, world, vampire));
        Assert.Equal(y + 613, vampire.PosY);
        Assert.Equal(0, vampire.Heading);
    }

    /// <summary>Stepping back turn after turn keeps going the same way: the heading never turns
    /// toward the step, as a walked route would turn it (ours at hash 339 stood still).</summary>
    [Fact]
    public void RepeatedStepsKeepSlidingBack()
    {
        (GameDatabase db, WorldState world) = Open(wallRow: 10);
        CreatureState vampire = Facing(db, world, heading: 0);
        int y = vampire.PosY;
        for (int i = 0; i < 4; i++)
        {
            Assert.True(Run(db, world, vampire));
        }

        Assert.Equal(y + 4 * 613, vampire.PosY);
    }

    /// <summary>A wall inside the step: no route reaches its point and <c>(x, y+vy)</c> is in the wall,
    /// but <c>(x+vx, y)</c> is my own tile, so DK2 steps along x, west for a zero component
    /// (<c>0x00460EA9</c>-<c>0x00460F47</c>): 0x3000 / 16 a turn.</summary>
    [Fact]
    public void AWallInsideTheStepSendsItSideways()
    {
        (GameDatabase db, WorldState world) = Open(wallRow: 7);
        CreatureState vampire = Facing(db, world, heading: 0);
        int x = vampire.PosX;
        Assert.True(Run(db, world, vampire));
        Assert.Equal(x - 0x3000 / 16, vampire.PosX);
    }

    /// <summary>The step back's route test leaves the door rule on the creature (<c>0x004D0E8C</c>), whatever it last walked with.</summary>
    [Fact]
    public void AStepBackRespectsDoorsWhateverTheLastWalkDid()
    {
        (GameDatabase db, WorldState world) = Open(wallRow: 8);
        CreatureState vampire = Facing(db, world, heading: 0);
        vampire.RouteOptions = Navigation.MoveOptions.PassOwnLockedDoors;
        Assert.True(Run(db, world, vampire));
        Assert.Equal(Navigation.MoveOptions.Loose, vampire.RouteOptions & Navigation.MoveOptionsExtensions.DoorRules);
    }

    /// <summary>A step back is one sub-step (its length is under a quarter tile in body units), so a wall inside it
    /// is met on the only sub-step: the pass reflects and halves the blocked component (<c>0x004B2404</c>-<c>0x004B2450</c>)
    /// with no sub-step left, and the creature stays where it was. The impulse is spent either way.</summary>
    [Fact]
    public void AStepBackIntoAWallIsSpentWhereTheCreatureStands()
    {
        (GameDatabase db, WorldState world) = Open(wallRow: 6);
        CreatureState vampire = Facing(db, world, heading: 0);
        vampire.PosY = CreatureState.CentreOf(5) + 1800;   // 248 short of the wall row
        int y = vampire.PosY;
        var sim = new GameSimulation(db, world, 1, [new Probe(context => Push(context, vampire, 0, 9808))]);
        sim.Tick();
        Assert.Equal(y, vampire.PosY);
        Assert.Equal((0, 0), (vampire.TemporaryVelocityX, vampire.TemporaryVelocityY));
        Assert.Equal((0, 0), (vampire.PhysicalVelocityX, vampire.PhysicalVelocityY));
    }

    /// <summary>The temporary vector is summed with the persistent one (<c>0x004B20CF</c>): a creature still
    /// sliding from a slap moves by both in one pass, and only the persistent vector loses its friction.</summary>
    [Fact]
    public void AStepBackIsSummedWithTheSlideItIsAlreadyIn()
    {
        (GameDatabase db, WorldState world) = Open(wallRow: -1);
        CreatureState vampire = Facing(db, world, heading: 0);
        vampire.PhysicalVelocityX = 0x1000;
        int x = vampire.PosX, y = vampire.PosY;
        var sim = new GameSimulation(db, world, 1, [new Probe(context => Push(context, vampire, 0, 9808))]);
        sim.Tick();
        Assert.Equal((x + (0x1000 / 16), y + (9808 / 16)), (vampire.PosX, vampire.PosY));
        Assert.Equal(0, vampire.PhysicalVelocityY);
        Assert.True(vampire.PhysicalVelocityX is > 0 and < 0x1000);
    }

    /// <summary>The commit's last gate (<c>0x004B265C</c>, <c>0x0048EBF0</c>): no slide crosses a Prison's bars, either way. The
    /// owner's loose Wizard (Level 6b, 2026-12-16) stepped back from the rim into the cell and lay there out of any Imp's reach.</summary>
    [Theory]
    [InlineData(2, 9808, false)]    // on the rim, pushed south into the cell
    [InlineData(3, -9808, false)]   // in the cell, pushed north out of it
    [InlineData(1, 9808, true)]     // outside, pushed onto the rim
    public void NoSlideCrossesAPrisonsBars(int row, int push, bool moves)
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 12), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
                if (x is >= 9 and <= 11 && y is >= 2 and <= 4)
                {
                    RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Prison), Keeper);
                }
            }
        }
        CreatureState vampire = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Rival, new TilePos(10, row));
        int from = vampire.PosY = (push > 0 ? ((row + 1) * Fp32.One) - 100 : (row * Fp32.One) + 100);

        new GameSimulation(db, world, 1, [new Probe(context =>
        {
            context.Navigation.Refresh();
            Push(context, vampire, 0, push);
        })]).Tick();

        Assert.Equal(moves, vampire.PosY != from);
    }

    /// <summary>Through the turn: a Goblin backing off west from a Bile Demon toward its own closed door. The fight sets
    /// the impulse and the physical pass spends it; the pass's sub-step test (<c>0x004B2317</c>) stops a sub-step that
    /// would carry it from outside into the door's body, and the reflect (<c>0x004B2404</c>-<c>0x004B2450</c>) turns it
    /// back. The route test passes the door, as an own unlocked door routes, and the commit gate allows an own door:
    /// the old slide asked only for a solid tile and went in. The probe spends the impulse where the movement step's
    /// own pass would (its first act), so the steering that follows cannot be mistaken for the pass.</summary>
    [Fact]
    public void AFighterBackingOffTowardItsOwnClosedDoorIsNeverPushedIntoTheDoorsBody()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        var doorTile = new TilePos(10, 12);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = x == doorTile.X ? Dk2TerrainFixture.Rock : Dk2TerrainFixture.DirtPath;
            }
        }
        ref TileState at = ref world.Tile(doorTile);
        at.TerrainId = Dk2TerrainFixture.ClaimedPath;
        at.OwnerPlayerId = Keeper;
        ThingProjection.Place(world, db, [new DoorThing(new byte[20])
            { X = doorTile.X, Y = doorTile.Y, PlayerId = Keeper, DoorId = 1, Unknown_0011 = new byte[3] }]);
        Assert.Equal(0, world.Doors[0].Orientation);

        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(11, 12));
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Rival, goblin.Tile);
        goblin.PosX = ((doorTile.X + 1) * Fp32.One) + 100;   // 612 east of the door's body
        Navigation.WorldSteering.SyncBody(goblin);
        demon.PosX = goblin.PosX + 1300;
        var spent = new List<(int FromX, int ImpulseX, int ToX)>();
        var pass = new Probe(context =>
        {
            if (goblin.TemporaryVelocityX == 0 && goblin.TemporaryVelocityY == 0)
            {
                return;
            }

            (int fromX, int impulseX) = (goblin.PosX, goblin.TemporaryVelocityX);
            bool outside = !DoorRules.BlocksAt(context, goblin.PosX, goblin.PosY, goblin.PosZ, out _);
            CreaturePhysicsRules.Step(context, goblin);
            Assert.False(outside && DoorRules.BlocksAt(context, goblin.PosX, goblin.PosY, goblin.PosZ, out _), $"pushed into the body at {goblin.PosX}");
            spent.Add((fromX, impulseX, goblin.PosX));
        });
        var sim = new GameSimulation(db, world, 1, [new Systems.CombatSystem(), pass, new Systems.CreatureMovementSystem()]);
        sim.Run(80);

        // The Goblin's step back is 0x6000, two sub-steps of 1536 / 2: the first lands in the body, the reflect sends
        // half of it back east (-(v / 2)) over the one sub-step left, and the Goblin glances off 768 east of where it was.
        (int from, int impulse, int to) = spent[0];
        Assert.Equal(-0x6000, impulse);
        Assert.Equal(from + 768, to);
    }

    /// <summary>Through the turn, the owner's Level 6b case (Q938): a Rival Goblin on a Prison's rim backing off south
    /// from a Bile Demon toward the cell never crosses the cell's edge; the pass's commit gate refuses the step.</summary>
    [Fact]
    public void AFighterBackingOffOnAPrisonsRimNeverCrossesIntoTheCell()
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 14), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
                if (x is >= 9 and <= 11 && y is >= 4 and <= 6)
                {
                    RoomRules.Place(db, ref tile, db.Room(RoomTypeId.Prison), Keeper);
                }
            }
        }
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(10, 4));
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, goblin.Tile);
        demon.PosY = goblin.PosY - 1300;
        int southward = 0;
        var count = new Probe(_ => southward += goblin.TemporaryVelocityY > 0 ? 1 : 0);
        var sim = new GameSimulation(db, world, 1, [new Systems.CombatSystem(), count, new Systems.CreatureMovementSystem()]);

        for (int t = 0; t < 80; t++)
        {
            sim.Tick();
            Assert.NotEqual(new TilePos(10, 5), goblin.Tile);
        }

        Assert.True(southward > 0);
    }

    /// <summary>A routed point is not enough: with both <c>(x, y+vy)</c> and <c>(x+vx, y)</c> solid the
    /// step is refused, with no axis fall-back (<c>0x00460E99</c> to <c>0x00460F4F</c>, the result word
    /// still 0). The fall-backs would test the same two solid tiles, so this pins the result, not the arm.</summary>
    [Fact]
    public void ARoutedPointBetweenTwoSolidCornersIsRefused()
    {
        (GameDatabase db, WorldState world) = Open(wallRow: -1);
        CreatureState vampire = Facing(db, world, heading: 256);   // facing north-east: the step is south-west
        (int vx, int vy) = FearRules.StepBackVector(vampire, FearRules.FleeStepBackLength(db.CreatureById(vampire.CreatureTypeId)));
        Assert.True(vx < 0 && vy > 0);
        world.Tile(vampire.Tile.X, (vampire.PosY + vy) / Fp32.One).TerrainId = Dk2TerrainFixture.Rock;
        world.Tile((vampire.PosX + vx) / Fp32.One, vampire.Tile.Y).TerrainId = Dk2TerrainFixture.Rock;
        Assert.False(Run(db, world, vampire));
    }

    private static (GameDatabase, WorldState) Open(int wallRow)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 12), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = y == wallRow ? Dk2TerrainFixture.Rock : Dk2TerrainFixture.DirtPath;
            }
        }

        return (db, world);
    }

    private static CreatureState Facing(GameDatabase db, WorldState world, int heading)
    {
        CreatureState vampire = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Keeper, new TilePos(10, 5));
        vampire.Heading = heading;
        world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(10, 4));
        return vampire;
    }

    /// <summary>The step back's impulse and the pass that spends it, without the route tests in front of them.</summary>
    private static void Push(SimulationContext context, CreatureState me, int vx, int vy)
    {
        CreaturePhysicsRules.AddTemporaryImpulse(me, vx, vy);
        CreaturePhysicsRules.Step(context, me);
    }

    private static bool Run(GameDatabase db, WorldState world, CreatureState me, bool step = true)
    {
        bool taken = false;
        var sim = new GameSimulation(db, world, 1, [new Probe(context =>
        {
            if (step) { taken = FearRules.StepBack(context, me, db.CreatureById(me.CreatureTypeId),
                    FearRules.FleeStepBackLength(db.CreatureById(me.CreatureTypeId)), []); } }), new Systems.CreatureMovementSystem()]);
        sim.Tick();
        return taken;
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _run;

        public Probe(Action<SimulationContext> run)
        {
            _run = run;
        }

        public string Name
        {
            get
            {
                return "probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _run(context);
        }
    }
}
