// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>An object let go by the hand falls and lands by its own update (<c>0x004BC710</c>, <c>0x0049EF90</c>,
/// Q1380, Q1873), and a creature takes loose gold and chickens first in its own (<c>0x0048902E</c>-<c>0x0048954B</c>,
/// Q1962, Q1967).</summary>
public sealed class ObjectLandingTests
{
    private const byte Keeper = 3, Rival = 4, Special = 117;
    private static readonly TilePos Spot = new TilePos(5, 5), Aside = new TilePos(9, 9);

    private sealed record Run(GameDatabase Db, WorldState World, GameSimulation Sim, ListEventSink Sink)
    {
        public ObjectState Thing(byte type, TilePos at, int gold = 0, byte owner = PlayerIds.Neutral)
        {
            ObjectState thing = World.SpawnObject(Db, type, owner, World.TileIndex(at));
            thing.GoldHeld = gold;
            return thing;
        }

        /// <summary>Lifted from aside and let go over <see cref="Spot"/>.</summary>
        public void Drop(ObjectState thing, int target = 0)
        {
            Sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, thing.Id)));
            Assert.True(thing.InHand);
            Sim.Tick(InputFrame.Of(new DropCommand(Keeper, Spot, target)));
            Assert.False(thing.InHand);
        }
    }

    private static Run Start(params ICreatureUpdateStep[] steps)
    {
        return Start(Dk2TerrainFixture.ClaimedPath, steps);
    }

    private static Run Start(byte terrain, params ICreatureUpdateStep[] steps)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(14, 14), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < 13; y++)
        {
            for (int x = 1; x < 13; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                bool room = x is >= 4 and <= 6 && y is >= 4 and <= 6;
                tile.TerrainId = room ? terrain : Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, 1, [new HandSystem(), new CreatureUpdateSystem(steps), new ObjectMovementSystem()]);
        sim.ObserveWith(sink);
        return new Run(db, world, sim, sink);
    }

    [Theory]
    [InlineData(FloorGold.FloorGoldObjectId, 16)]
    [InlineData(HatcheryRules.ChickenObjectId, (int)ChickenProcess.Loose)]
    [InlineData(Special, 0)]
    public void ADroppedObjectFallsFor2TurnsAndLandsInThe3rd(byte type, int landed)
    {
        Run run = Start();
        ObjectState thing = run.Thing(type, Aside, type == FloorGold.FloorGoldObjectId ? 300 : 0, Keeper);

        if (type == Special)
        {
            (thing.PosX, thing.PosY, thing.PosZ) = (CreatureState.CentreOf(Aside.X), CreatureState.CentreOf(Aside.Y), 0x2000);
            thing.ProcessState = ObjectLandingRules.FallingState;   // the fixture's box cannot be lifted
            run.Sim.Tick();
        }
        else
        {
            run.Drop(thing);
        }

        // Gravity 240 x 0x100 on the body's vector: 0xF00 down in the drop's own turn, twice that in the next.
        Assert.Equal((0x1100, ObjectLandingRules.FallingState), (thing.PosZ, thing.ProcessState));
        Assert.Equal(type == FloorGold.FloorGoldObjectId ? PlayerIds.Neutral : Keeper, thing.OwnerPlayerId);
        run.Sim.Run(1);
        Assert.Equal((0x1000, ObjectLandingRules.FallingState), (thing.PosZ, thing.ProcessState));
        Assert.DoesNotContain(run.Sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.DropLanded);
        run.Sim.Run(1);
        Assert.Equal((0x1000, (byte)landed), (thing.PosZ, thing.ProcessState));
        Assert.Equal(type == Special ? 0 : 1,   // the fixture's box has no sound category
            run.Sink.Events.Count(e => e.ThingSound?.Event == ThingSoundEvent.DropLanded));
    }

    /// <summary>The drop only marks the creature (<c>+0x142</c>, <c>0x004BC92B</c>); the landing gives to it wherever it
    /// then is, and across a save.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCreatureIsPaidAtTheLandingWhereverItWentAndAfterALoad(bool load)
    {
        Run run = Start();
        CreatureState goblin = run.World.SpawnCreature(run.Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Spot);
        ObjectState pile = run.Thing(FloorGold.FloorGoldObjectId, Aside, 200, Keeper);
        run.Drop(pile, goblin.Id);
        Assert.Equal((goblin.Id, Keeper, 0), (pile.DropRecipientId, pile.OwnerPlayerId, goblin.GoldHeld));
        goblin.PosX = CreatureState.CentreOf(Aside.X);
        goblin.PosY = CreatureState.CentreOf(Aside.Y);

        GameSimulation sim = load
            ? WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(run.Sim), run.Db, [new HandSystem(), new ObjectMovementSystem()])
            : run.Sim;
        Assert.Equal(run.Sim.StateHash(), sim.StateHash());
        sim.Run(2);

        Assert.Null(sim.World.ObjectById(pile.Id));
        Assert.Equal(100, sim.World.CreatureById(goblin.Id)!.GoldHeld);
    }

    /// <summary>A pile lifted from a store stays its keeper's (<c>0x004F3D8C</c>), so the creature under the hand does not
    /// walk over it in the air and is paid at the landing. One lifted from the floor is the neutral player's, and that
    /// creature's own walk pockets the whole of it first: no wage is cleared (<c>0x0048929C</c>).</summary>
    [Theory]
    [InlineData(true, 100, 0)]
    [InlineData(false, 200, 50)]
    public void AStoresGoldPaysTheCreatureItIsDroppedOn_AndGoldFromTheFloorIsOnlyPocketed(bool store, int held, int owed)
    {
        Run run = Start(new WalkOverGoldSystem());
        CreatureState goblin = run.World.SpawnCreature(run.Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Spot);
        goblin.WageOwed = 50;
        PlayerCommand lift;
        if (store)
        {
            TerrainDef floor = run.Db.TerrainById(Dk2TerrainFixture.TreasuryTerrain);
            ref TileState tile = ref run.World.Tile(Aside);
            (tile.TerrainId, tile.OwnerPlayerId, tile.Health) = (floor.TerrainId, Keeper, floor.StartingHealth);
            Assert.Equal(200, GoldStore.Deposit(run.World, run.Db, Keeper, 200));
            lift = new PickUpStoreGoldCommand(Keeper, Aside);
        }
        else
        {
            lift = new PickUpObjectCommand(Keeper, run.Thing(FloorGold.FloorGoldObjectId, Aside, 200).Id);
        }

        run.Sim.Tick(InputFrame.Of(lift));
        ObjectState pile = Assert.Single(run.World.Objects);
        Assert.Equal((true, ObjectLandingRules.HeldState), (pile.InHand, pile.ProcessState));
        run.Sim.Tick(InputFrame.Of(new DropCommand(Keeper, Spot, goblin.Id)));
        run.Sim.Run(3);

        Assert.Empty(run.World.Objects);
        Assert.Equal((held, owed), (goblin.GoldHeld, goblin.WageOwed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WhatWasForACreatureThatIsGoneLandsOnTheFloor(bool corpse)
    {
        Run run = Start();
        CreatureState goblin = run.World.SpawnCreature(run.Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Spot);
        ObjectState pile = run.Thing(FloorGold.FloorGoldObjectId, Aside, 200, Keeper);
        run.Drop(pile, goblin.Id);
        if (corpse)
        {
            CreatureDeathRules.BecomeCorpse(run.World, run.Db, goblin);
        }
        else
        {
            run.World.RemoveCreature(goblin.Id);
        }

        run.Sim.Run(2);

        Assert.Equal((200, (byte)16, PlayerIds.Neutral, 0), (pile.GoldHeld, pile.ProcessState, pile.OwnerPlayerId, pile.DropRecipientId));
        Assert.NotNull(run.World.ObjectById(pile.Id));
    }

    /// <summary>A Portal's object state (<c>0x004A3D50</c>, Q1874): the centre of the owner's or an ally's takes what
    /// lies there; beside it, or on another keeper's, it stays.</summary>
    [Theory]
    [InlineData(5, Keeper, false, true, Dk2TerrainFixture.PortalTerrain)]
    [InlineData(4, Keeper, false, false, Dk2TerrainFixture.PortalTerrain)]
    [InlineData(5, Rival, false, false, Dk2TerrainFixture.PortalTerrain)]
    [InlineData(5, Rival, true, true, Dk2TerrainFixture.PortalTerrain)]
    [InlineData(5, Rival, true, false, Dk2TerrainFixture.HeroPortalTerrain)]   // room type 3 only (0x004A3D6F)
    public void AnObjectOnAPortalsCentreLeavesByIt(int x, byte portal, bool allied, bool leaves, byte terrain)
    {
        Run run = Start(terrain);
        for (int y = 4; y <= 6; y++)
        {
            for (int tx = 4; tx <= 6; tx++)
            {
                run.World.Tile(tx, y).OwnerPlayerId = portal;
            }
        }

        run.World.SetAllied(Keeper, Rival, allied);
        ObjectState box = run.Thing(Special, new TilePos(x, 5), owner: Keeper);
        box.ProcessState = ObjectLandingRules.FallingState;

        run.Sim.Run(1);
        Assert.Equal(ObjectLandingRules.PortalState, box.ProcessState);
        run.Sim.Run(1);

        Assert.Equal(leaves, run.World.ObjectById(box.Id) is null);
        if (!leaves)
        {
            Assert.Equal(0, box.ProcessState);
        }
    }

    /// <summary>Gold takes a Temple's state and a store's only (<c>0x0049F07F</c>-<c>0x0049F097</c>): on a Portal it lies
    /// as on the floor.</summary>
    [Fact]
    public void GoldTakesNoPortalState()
    {
        Run run = Start(Dk2TerrainFixture.PortalTerrain);
        ObjectState pile = run.Thing(FloorGold.FloorGoldObjectId, Spot, 200);
        pile.ProcessState = ObjectLandingRules.FallingState;

        run.Sim.Run(3);

        Assert.Equal((200, (byte)16), (run.World.ObjectById(pile.Id)!.GoldHeld, pile.ProcessState));
    }

    /// <summary>The walk over the tile's chain asks neither height nor state, so gold and a neutral chicken are taken in
    /// the air, before they land.</summary>
    [Fact]
    public void LooseGoldAndAChickenAreTakenInTheAir()
    {
        Run run = Start(new WalkOverGoldSystem());
        var objects = (IDictionary<byte, ObjectDef>)run.Db.Objects;
        objects[HatcheryRules.ChickenObjectId] = objects[HatcheryRules.ChickenObjectId] with { DeathEffectId = 76 };
        CreatureState goblin = run.World.SpawnCreature(run.Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Spot);
        ObjectState pile = run.Thing(FloorGold.FloorGoldObjectId, Aside, 200), bird = run.Thing(HatcheryRules.ChickenObjectId, Aside);
        run.Sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, pile.Id), new PickUpObjectCommand(Keeper, bird.Id)));
        run.Sim.Tick(InputFrame.Of(new DropCommand(Keeper, Spot), new DropCommand(Keeper, Spot)));

        Assert.Null(run.World.ObjectById(pile.Id));
        Assert.Null(run.World.ObjectById(bird.Id));
        Assert.Equal(200, goblin.GoldHeld);
        Assert.DoesNotContain(run.Sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.DropLanded);
        Assert.DoesNotContain(run.Sink.Events, e => e.System == "chicken" && e.EffectRequest is not null);
    }

    /// <summary>The bird's own update removes it, after every creature's: two on its tile both eat it.</summary>
    [Fact]
    public void TwoCreaturesEatTheSameChicken()
    {
        Run run = Start(new WalkOverGoldSystem());
        run.World.SpawnCreature(run.Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Spot);
        run.World.SpawnCreature(run.Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, Spot);
        ObjectState bird = run.Thing(HatcheryRules.ChickenObjectId, Spot);

        run.Sim.Tick();

        Assert.Null(run.World.ObjectById(bird.Id));
        Assert.Equal(2, run.Sink.Events.Count(e => e.Kind == "chicken_walked_over"));
    }

    /// <summary>The walk is the update's first work: the gold of the tile it stands on, not of the one a later step
    /// takes it to; and gold that another creature's update put down this turn is there for the next one.</summary>
    [Theory]
    [InlineData(Dk2TerrainFixture.GoblinCreatureId)]
    [InlineData(Dk2TerrainFixture.ImpCreatureId)]
    public void TheWalkComesBeforeEveryOtherStepOfTheUpdate(byte type)
    {
        var step = new MoveAway();
        Run run = type == Dk2TerrainFixture.ImpCreatureId ? Start(new ImpTaskSystem().Prelude, step) : Start(new WalkOverGoldSystem(), step);
        CreatureState older = run.World.SpawnCreature(run.Db, type, Keeper, Aside);
        CreatureState newer = run.World.SpawnCreature(run.Db, type, Keeper, Spot);
        step.Walker = newer;
        ObjectState under = run.Thing(FloorGold.FloorGoldObjectId, Spot, 100), ahead = run.Thing(FloorGold.FloorGoldObjectId, MoveAway.To, 70);

        run.Sim.Tick();

        Assert.Null(run.World.ObjectById(under.Id));
        Assert.Equal((100, 70, 40), (newer.GoldHeld, ahead.GoldHeld, older.GoldHeld));
        run.Sim.Tick();
        Assert.Equal(170, newer.GoldHeld);
    }

    private sealed class MoveAway : ICreatureUpdateStep
    {
        public static readonly TilePos To = new TilePos(6, 5);
        public CreatureState? Walker { get; set; }

        public string Name
        {
            get
            {
                return "move away";
            }
        }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            if (creature == Walker && creature.Tile == Spot)
            {
                creature.PosX = CreatureState.CentreOf(To.X);
                FloorGold.Drop(context.World, context.Database, context.World.TileIndex(Aside), 40);
            }
        }
    }

    /// <summary>Every keeper's Imp takes gold in passing, whatever its state (<c>0x0048903B</c>-<c>0x004890E4</c>), and
    /// one pile a turn: the newest link of the tile's chain.</summary>
    [Theory]
    [InlineData(CreatureStateMachine.Idle)]
    [InlineData(PrisonRules.InTheCellState)]
    [InlineData(Combat.ThreatFleeRules.FledState)]
    public void AnImpTakesTheNewestPileInAnyState(int state)
    {
        Run run = Start(new ImpTaskSystem().Prelude);
        CreatureState imp = run.World.SpawnCreature(run.Db, Dk2TerrainFixture.ImpCreatureId, Keeper, Spot);
        StatePlacement.Place(imp, state);
        ObjectState older = run.Thing(FloorGold.FloorGoldObjectId, Spot, 30), newer = run.Thing(FloorGold.FloorGoldObjectId, Spot, 20);

        run.Sim.Tick();

        Assert.Equal((20, 30), (imp.GoldHeld, older.GoldHeld));
        Assert.Null(run.World.ObjectById(newer.Id));
    }

    /// <summary>A worker takes no other keeper's pile, and nothing once it holds the hands test's mark, 340 below its
    /// maximum (<c>0x00464360</c>).</summary>
    [Theory]
    [InlineData(0, PlayerIds.Neutral, true)]
    [InlineData(0, Rival, false)]
    [InlineData(-1, PlayerIds.Neutral, true)]
    [InlineData(1, PlayerIds.Neutral, false)]
    public void AnImpPassesByAKeepersPile_AndANeutralOneWithItsHandsFull(int mark, byte owner, bool takes)
    {
        Run run = Start(new ImpTaskSystem().Prelude);
        CreatureState imp = run.World.SpawnCreature(run.Db, Dk2TerrainFixture.ImpCreatureId, Keeper, Spot);
        int full = run.Db.CreatureById(imp.CreatureTypeId).MaxGoldHeld - run.Db[VariableTypeId.GameTicks];
        imp.GoldHeld = mark == 0 ? 0 : mark < 0 ? full - 1 : full;
        int before = imp.GoldHeld;
        run.Thing(FloorGold.FloorGoldObjectId, Spot, 20, owner);

        run.Sim.Tick();

        Assert.Equal(before + (takes ? 20 : 0), imp.GoldHeld);
    }

    /// <summary>The walk asks nothing of the hand: one held keeps its point (<c>0x004BC500</c>) and takes what comes onto
    /// the tile it was lifted from. Let go, a worker takes what lies under it as it falls; the other arm passes by in state
    /// 76 (<c>0x004892A6</c>), which the landing ends after the walk, so it takes it the turn after.</summary>
    [Theory]
    [InlineData(Dk2TerrainFixture.GoblinCreatureId, "gold_taken", 1)]
    [InlineData(Dk2TerrainFixture.ImpCreatureId, "gold_picked_up_in_passing", -1)]
    public void AHeldCreatureTakesWhatComesToItsTile_AndADroppedOneWhatItFallsOn(byte type, string taken, int fromLanding)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = Start().World;
        var sim = new GameSimulation(db, world, 1,
            [new HandSystem { LandsInCreatureUpdate = true }, new CreatureUpdateSystem(new ImpTaskSystem().Prelude, new WalkOverGoldSystem())]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        CreatureState creature = world.SpawnCreature(db, type, Keeper, Aside);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, creature.Id)));
        for (int i = 0; i < 10 && !creature.InHand; i++)
        {
            sim.Tick();
        }

        Assert.True(creature.InHand);
        world.SpawnObject(db, FloorGold.FloorGoldObjectId, PlayerIds.Neutral, world.TileIndex(Aside)).GoldHeld = 20;
        sim.Tick();
        Assert.Equal((20, true), (creature.GoldHeld, creature.InHand));

        world.SpawnObject(db, FloorGold.FloorGoldObjectId, PlayerIds.Neutral, world.TileIndex(Spot)).GoldHeld = 30;
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Spot)));
        sim.Run(2);

        Assert.Equal(50, creature.GoldHeld);
        long landed = sink.Events.First(e => e.ThingSound?.Event == ThingSoundEvent.DropLanded).Tick.Value;
        Assert.Equal(landed + fromLanding, sink.Events.Last(e => e.Kind == taken).Tick.Value);
    }

    /// <summary>Gravity takes only what has mass (<c>0x004B7230</c>); and what comes to rest exactly on the floor has
    /// spent its fall (<c>0x0049CD70</c>).</summary>
    [Theory]
    [InlineData(0, 0x1F00, 0)]
    [InlineData(8192, 0x1000, 0)]
    public void AnObjectWithoutMassHangs_AndAFallEndsOnTheFloorItself(int mass, int height, int velocity)
    {
        Run run = Start();
        var objects = (IDictionary<byte, ObjectDef>)run.Db.Objects;
        objects[Special] = objects[Special] with { Mass = new Fp32(mass) };
        ObjectState box = run.Thing(Special, Spot, owner: Keeper);
        (box.PosX, box.PosY, box.PosZ) = (CreatureState.CentreOf(Spot.X), CreatureState.CentreOf(Spot.Y), 0x1F00);

        run.Sim.Tick();

        Assert.Equal((height, velocity), (box.PosZ, box.PhysicalVelocityZ));
    }
}
