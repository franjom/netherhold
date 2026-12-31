// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>States 194 to 196, the walk out of the dungeon (creature-leaving.md, <c>0x00459DE0</c>, <c>0x0045A000</c>,
/// <c>0x0045A0D0</c>): the entrance chosen, both walks and the turn of each.</summary>
public class LeavingRouteTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private static readonly TilePos Start = new TilePos(10, 10);

    private static readonly GameDatabase Db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Deserter());

    private static WorldState World()
    {
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < 19; y++)
        {
            for (int x = 1; x < 19; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper;
            }
        }

        return world;
    }

    private static void Portal(WorldState world, int x, int y, byte owner = Keeper, RoomTypeId type = RoomTypeId.Portal)
    {
        for (int i = 0; i < 9; i++)
        {
            RoomRules.Place(Db, ref world.Tile(x + (i % 3), y + (i / 3)), Db.Room(type), owner);
        }
    }

    private static CreatureState Leaver(WorldState world)
    {
        CreatureState creature = world.SpawnCreature(Db, Dk2TerrainFixture.DeserterCreatureId, Keeper, Start);
        StatePlacement.Place(creature, LeavingRules.ChoosingState);
        return creature;
    }

    private static GameSimulation Simulation(WorldState world, ListEventSink? sink = null)
    {
        var simulation = new GameSimulation(Db, world, 1,
            [new CreatureUpdateSystem(new TravelArrivalSystem(), new CreatureAngerSystem(), new CreatureJobSystem(), new CreatureMovementSystem()),
                new CreatureHealthSystem()]);
        if (sink is not null)
        {
            simulation.ObserveWith(sink);
        }

        return simulation;
    }

    /// <summary>One keeper's two Portals: the nearest first slab wins, not the nearest tile or the nearest hole
    /// (<c>0x004C61C0</c>).</summary>
    [Fact]
    public void OfOneKeepersPortalsTheNearestFirstSlabIsTaken()
    {
        WorldState world = World();
        Portal(world, 6, 9);      // slab 4 tiles off, but its hole 3 and its rim 2
        Portal(world, 13, 11);    // slab 3 and 1 off, its hole 4 and 2
        CreatureState creature = Leaver(world);

        Simulation(world).Tick();

        Assert.Equal((14, 11), Target(creature));
    }

    /// <summary>Two first slabs as near as each other: the first of the keeper's list, its newest room, is kept
    /// (<c>0x004C62A5</c>).</summary>
    [Fact]
    public void OfTwoAsNearTheKeepersNewestIsTaken()
    {
        WorldState world = World();
        Portal(world, 7, 10);
        Portal(world, 13, 10);
        RoomInstance newest = RoomLists.Of(world, Db, new PlayerId(Keeper)).First();
        CreatureState creature = Leaver(world);

        Simulation(world).Tick();

        TilePos slab = world.TilePosition(SlabChain.FirstSlab(world, newest));
        Assert.Equal((slab.X + 1, slab.Y), Target(creature));
    }

    /// <summary>Between keepers the nearest hole wins (<c>0x00459E56-0x00459EC4</c>), and a Hero Portal counts.</summary>
    [Theory]
    [InlineData(RoomTypeId.Portal)]
    [InlineData(RoomTypeId.HeroPortal)]
    public void BetweenKeepersTheNearestHoleIsTaken(RoomTypeId rivals)
    {
        WorldState world = World();
        Portal(world, 6, 9, Rival, rivals);
        Portal(world, 13, 11);
        CreatureState creature = Leaver(world);

        Simulation(world).Tick();

        Assert.Equal((7, 9), Target(creature));
    }

    /// <summary>The whole way: to the tile east of the first slab, a turn in 195, on into the hole a quarter tile short of
    /// its centre, a turn in 196, gone. Standing on the rim is not leaving.</summary>
    [Fact]
    public void ItWalksToTheRimThenIntoTheHoleAndIsGone()
    {
        WorldState world = World();
        Portal(world, 12, 12);
        CreatureState creature = Leaver(world);
        GameSimulation simulation = Simulation(world);
        var states = new List<int>();
        TilePos rim = default;
        (int, int) last = default;
        for (int t = 0; t < 400 && world.CreatureById(creature.Id) is not null; t++)
        {
            simulation.Tick();
            int state = creature.Dk2StateId == 6 ? 6000 + creature.UtilityNewState : creature.Dk2StateId;
            if (states.Count == 0 || states[^1] != state)
            {
                states.Add(state);
            }

            if (state == LeavingRules.AtTheEntranceState)
            {
                rim = creature.Tile;
            }

            last = (creature.PosX, creature.PosY);
        }

        Assert.Equal([6195, 195, 6196, 196], states);
        Assert.Equal(new TilePos(13, 12), rim);
        Assert.Null(world.CreatureById(creature.Id));
        Assert.InRange(last.Item1, CreatureState.CentreOf(13) - 0x100, CreatureState.CentreOf(13) + 0x100);
        Assert.InRange(last.Item2, CreatureState.CentreOf(13) - 0x500, CreatureState.CentreOf(13) - 0x300);
    }

    /// <summary>The handlers run by state, whatever the mood: one whose anger is gone still goes (Q1636).</summary>
    [Fact]
    public void ALeaverWhoseAngerCoolsStillLeaves()
    {
        WorldState world = World();
        Portal(world, 12, 12);
        CreatureState creature = Leaver(world);
        Assert.Equal(0, creature.Anger.Max);

        Simulation(world).Run(200);

        Assert.Null(world.CreatureById(creature.Id));
    }

    /// <summary>With no entrance on the map it goes idle and wanders, 87 (<c>0x00459FAC-0x00459FBD</c>).</summary>
    [Fact]
    public void WithNoEntranceItWanders()
    {
        WorldState world = World();
        CreatureState creature = Leaver(world);
        var sink = new ListEventSink();
        GameSimulation simulation = Simulation(world, sink);

        simulation.Tick();
        Assert.Equal(ImpStates.Wandering, creature.Dk2StateId);
        Assert.Single(sink.Events, e => e.Kind == "creature_leave_blocked");

        simulation.Tick();
        Assert.Equal((6, CreatureStateMachine.Idle), (creature.Dk2StateId, creature.UtilityNewState));
        simulation.Run(20);
        Assert.NotEqual((CreatureState.CentreOf(Start.X), CreatureState.CentreOf(Start.Y)), (creature.PosX, creature.PosY));
    }

    /// <summary>Its keeper's locked door stops the first walk, option 8 (<c>0x00459F63</c>): it stays in 194 and asks
    /// again each turn, and goes when the door is unlocked (Q1638).</summary>
    [Fact]
    public void ItsKeepersLockedDoorHoldsItUntilUnlocked()
    {
        WorldState world = World();
        for (int y = 1; y < 19; y++)
        {
            if (y != 10)
            {
                world.Tile(12, y).TerrainId = Dk2TerrainFixture.ImpenetrableRock;
            }
        }

        Portal(world, 14, 9);
        ThingProjection.Place(world, Db, [new DoorThing(new byte[20])
            { X = 12, Y = 10, PlayerId = Keeper, Flags = 0, DoorId = 1, Unknown_0011 = new byte[3] }]);
        DoorState door = world.DoorAt(12, 10)!;
        door.LockMode = 3;
        CreatureState creature = Leaver(world);
        var sink = new ListEventSink();
        GameSimulation simulation = Simulation(world, sink);

        simulation.Run(20);
        Assert.Equal(LeavingRules.ChoosingState, creature.Dk2StateId);
        Assert.Equal(Start, creature.Tile);
        Assert.Single(sink.Events, e => e.Kind == "creature_leave_blocked");

        door.LockMode = 0;
        simulation.Tick();
        Assert.Equal((6, LeavingRules.AtTheEntranceState), (creature.Dk2StateId, creature.UtilityNewState));
    }

    /// <summary>The handler waits for the turn after the one that set the state (Q1640), and a route left from an earlier
    /// walk is dropped with the decision.</summary>
    [Fact]
    public void TheFirstStepIsTheTurnAfterTheDecision()
    {
        WorldState world = World();
        Portal(world, 12, 12);
        CreatureState creature = world.SpawnCreature(Db, Dk2TerrainFixture.DeserterCreatureId, Keeper, Start);
        creature.Anger.Lair = CreatureAngerRules.Ceiling + 1;
        creature.Body.PathTotalCount = 1;
        creature.Body.PathTotalDist = 0x10000;
        var simulation = new GameSimulation(Db, world, 1, [new CreatureUpdateSystem(new CreatureAngerSystem(), new CreatureJobSystem(),
            new CreatureMovementSystem())]);
        for (int t = 0; t < 8 && creature.Dk2StateId != LeavingRules.ChoosingState; t++)
        {
            simulation.Tick();
        }

        Assert.Equal(LeavingRules.ChoosingState, creature.Dk2StateId);
        Assert.False(creature.HasRoute);
        simulation.Tick();
        Assert.Equal((6, LeavingRules.AtTheEntranceState), (creature.Dk2StateId, creature.UtilityNewState));
    }

    /// <summary>The mark (<c>+0x3E6</c> bit 14): set by 194's handler, kept through a pick-up and saved. It keeps the
    /// creature from its needs and a bed of its own, from looking for a fight, and from being a target (Q1582).</summary>
    [Fact]
    public void TheLeavingMarkStaysOnACreatureThatWasStopped()
    {
        WorldState world = World();
        CreatureState creature = Leaver(world);
        GameSimulation simulation = Simulation(world);
        Assert.False(creature.LeavingDungeon);
        simulation.Tick();
        Assert.True(creature.LeavingDungeon);
        ulong hash = simulation.StateHash();

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), Db);
        Assert.True(Assert.Single(restored.World.Creatures).LeavingDungeon);

        StatePlacement.Place(creature, CreatureStateMachine.Idle);   // picked up and put down
        CombatRulesFacts(world, creature, marked: true);
        creature.LeavingDungeon = false;
        CombatRulesFacts(world, creature, marked: false);
        StatePlacement.Place(creature, ImpStates.Wandering);
        Assert.NotEqual(hash, simulation.StateHash());
    }

    private static void CombatRulesFacts(WorldState world, CreatureState creature, bool marked)
    {
        Assert.Equal(!marked, Combat.CombatRules.ComputeAttackable(creature));
        Assert.Equal(!marked, Combat.CombatRules.MayLookForAFight(world, Db, creature, force: false));
        Assert.True(Combat.CombatRules.MayLookForAFight(world, Db, creature, force: true));
        Assert.Equal(marked, NeedRules.IsBusy(world, creature, 100));
    }

    private static (int X, int Y) Target(CreatureState creature)
    {
        Assert.Equal((6, LeavingRules.AtTheEntranceState), (creature.Dk2StateId, creature.UtilityNewState));
        return (creature.Body.PathTargetPos.X >> 16, creature.Body.PathTargetPos.Y >> 16);
    }
}
