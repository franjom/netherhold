// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A Prison's door and a jail break: <c>0x004E8660</c>'s Prison arm, states 122 and 121,
/// and the release <c>0x004E2E70</c> (ADR-0229, <c>jail-break.md</c>).</summary>
public sealed class JailBreakTests
{
    private const int TravelToPoint = 6, Approaching = 8, Fleeing = 203;
    private const byte Keeper = 4;
    private const byte Hero = PlayerIds.Good;
    private const byte Rival = 5;
    private const byte GoblinId = Dk2TerrainFixture.GoblinCreatureId;

    // A 5x5 prison at (4..8, 2..6): its floor is the 3x3 at (5..7, 3..5). Placed as the map places a room, its
    // slab chain is row-major, so its door is (5, 2), at the west end (room-slab-chain.md §6; SlabChainTests builds).
    private static readonly TilePos Door = new TilePos(5, 2);
    private static readonly TilePos Cell = new TilePos(6, 4);
    private static readonly TilePos Outside = new TilePos(10, 4);
    private static readonly TilePos Rim = new TilePos(8, 4);

    private static (GameDatabase, WorldState) World(int size = 5, bool convertible = false)
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        if (convertible)
        {
            // The shipped Prison terrain is an attackable room, which a rival's worker converts.
            db = new GameDatabase(db.Terrain.Values.Select(t => t.TerrainId == Dk2TerrainFixture.PrisonTerrain
                    ? t with { Flags = t.Flags | TerrainFlags.Room | TerrainFlags.Attackable } : t),
                db.Rooms.Values, db.Creatures.Values, db.Variables, db.KeeperSpells.Values,
                objects: db.Objects.Values, shots: db.Shots.Values);
        }

        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, Hero, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
        {
            ref TileState tile = ref world.Tile(x, y);
            tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
            tile.OwnerPlayerId = Keeper;
        }
        }

        int x0 = size == 5 ? 4 : 5, y0 = size == 5 ? 2 : 3;
        for (int y = y0; y < y0 + size; y++)
        {
            for (int x = x0; x < x0 + size; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), Keeper);
            }
        }

        return (db, world);
    }

    private static int Index(WorldState world, TilePos at)
    {
        return (at.Y * world.Width) + at.X;
    }

    private static CreatureState Prisoner(GameDatabase db, WorldState world, byte owner, TilePos at)
    {
        CreatureState c = world.SpawnCreature(db, GoblinId, owner, at);
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), c, Keeper, Index(world, at)));
        return c;
    }

    private sealed class PutIn : ISimulationSystem
    {
        private readonly CreatureState _captive;
        private readonly int _tile;

        public PutIn(CreatureState captive, int tile)
        {
            _captive = captive;
            _tile = tile;
        }

        public string Name
        {
            get
            {
                return "PutIn";
            }
        }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value == 0)
            {
                Assert.True(PrisonRules.Imprison(context.Hooks, _captive, Keeper, _tile, dropped: true));
            }
        }
    }

    private static (GameSimulation, ListEventSink) Simulation(GameDatabase db, WorldState world, params ISimulationSystem[] first)
    {
        var sim = new GameSimulation(db, world, seed: 42,
            [.. first, new CreatureMovementSystem(), new PrisonSystem(), new PrisonerSystem(), new RescueSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }

    private static CreatureState Rescuer(GameDatabase db, WorldState world, byte flags = RescueRules.FreesFriendsFlag)
    {
        CreatureState hero = world.SpawnCreature(db, GoblinId, Hero, Outside);
        hero.Flags = flags;
        return hero;
    }

    private static void StepOnto(CreatureState c, TilePos at)
    {
        c.PosX = CreatureState.CentreOf(at.X);
        c.PosY = CreatureState.CentreOf(at.Y);
    }

    private static RoomInstance Prison(GameDatabase db, WorldState world)
    {
        return RoomIndex.RoomAt(world, db, Index(world, Cell))!;
    }

    [Fact]
    public void TheDoorIsNorthOfTheFirstFloorTileWhoseThreeNorthernNeighboursAreNotFloor_WestEndForAMapRoomsRowMajorChain()
    {
        (GameDatabase db, WorldState world) = World();
        Assert.Equal(Index(world, Door), JailBreakRules.DoorTile(world, Prison(db, world)));

        (GameDatabase db3, WorldState world3) = World(3);   // 3x3 at (5..7, 3..5): one floor tile, (6, 4)
        Assert.Equal(Index(world3, new TilePos(6, 3)), JailBreakRules.DoorTile(world3, Prison(db3, world3)));
    }

    [Fact]
    public void AHeroInAnEnemyPrisonWalksToTheDoor_OpensIt_AndItsComradeWalksOut()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState comrade = Prisoner(db, world, Hero, Cell);
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);
        CreatureState hero = Rescuer(db, world);
        sim.Tick();

        StepOnto(hero, Rim);
        sim.Tick();
        Assert.Equal((CreatureActivity.Rescuing, JailBreakRules.BreakingOutState), (hero.Activity, hero.Dk2StateId));

        for (int i = 0; i < 300 && PrisonRules.IsImprisoned(comrade); i++)
        {
            sim.Tick();
        }

        Assert.False(PrisonRules.IsImprisoned(comrade));
        Assert.Contains(sink.Events, e => e.Kind == "rescuer_to_door");
        Assert.Contains(sink.Events, e => e.Kind == "prison_door_opened");
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_released" && e.Detail.StartsWith($"creature={comrade.Id} ", StringComparison.Ordinal));
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_freed" && e.Detail.Contains("reason=walked_out"));
        // 0x004E2F93, 0x004E30CC: the jailer hears once for the room, not per prisoner while the record lives.
        Assert.Equal(Prison(db, world).TileIndices[0],
            Assert.Single(world.Messages.Entries, m => m.PlayerId == Keeper && m.Kind == PlayerMessageKind.PrisonersReleased).Data1);
        Assert.Equal(ImpStates.Wandering, hero.Dk2StateId);   // 1, then 87
        byte door = world.TileAtIndex(Prison(db, world).TileIndices[0]).PrisonDoor;
        Assert.Equal(JailBreakRules.Activated | JailBreakRules.Open | JailBreakRules.Broken, door);
    }

    /// <summary>The unlock goes through the lock toggle <c>0x004E3680</c>, which begins with
    /// <c>0x004E2D40(0)</c>: a stale <c>PrisonJailBroken</c> is clear on the turn the door opens, and
    /// set again only when the comrade is released (<c>0x004E2E70</c>, once per creature).</summary>
    [Fact]
    public void UnlockingClearsTheBrokenMark_AndReleasingSetsItAgain()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState comrade = Prisoner(db, world, Hero, Cell);
        JailBreakRules.DoorOf(world, Prison(db, world)) = JailBreakRules.Broken;
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);
        CreatureState hero = Rescuer(db, world);
        sim.Tick();
        StepOnto(hero, Rim);

        for (int i = 0; i < 300 && !sink.Events.Any(e => e.Kind == "prison_door_opened"); i++)
        {
            sim.Tick();
        }

        Assert.Equal(JailBreakRules.Activated | JailBreakRules.Open, JailBreakRules.DoorOf(world, Prison(db, world)));
        // The unlock is the keeper's own toggle (OpenKeeper #1527): message 63 to the Prison's owner and 0xEA at the bar.
        Assert.Contains(world.Messages.Entries, m => m.PlayerId == Keeper && m.Kind == PlayerMessageKind.PrisonUnlocked);
        Assert.Contains(sink.Events, e => e.ThingSound is { Event: ThingSoundEvent.DoorUnlocked, Category: "ROOM_PRISON" });
        for (int i = 0; i < 300 && PrisonRules.IsImprisoned(comrade); i++)
        {
            sim.Tick();
        }

        Assert.Equal(JailBreakRules.Activated | JailBreakRules.Open | JailBreakRules.Broken, JailBreakRules.DoorOf(world, Prison(db, world)));
    }

    /// <summary><c>0x004E2E70(1, owner, 0)</c> releases the rescuer's own side: another keeper's
    /// prisoner in the same cell stays.</summary>
    [Fact]
    public void OnlyTheRescuersSideWalksOut()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState comrade = Prisoner(db, world, Hero, Cell);
        CreatureState stranger = Prisoner(db, world, Rival, new TilePos(7, 5));
        (GameSimulation sim, _) = Simulation(db, world);
        CreatureState hero = Rescuer(db, world);
        sim.Tick();
        StepOnto(hero, Rim);

        for (int i = 0; i < 300 && PrisonRules.IsImprisoned(comrade); i++)
        {
            sim.Tick();
        }

        for (int i = 0; i < 40; i++)
        {
            sim.Tick();
        }

        Assert.False(PrisonRules.IsImprisoned(comrade));
        Assert.True(PrisonRules.IsImprisoned(stranger));
    }

    /// <summary>Q971: a Prison taken by its captive's keeper runs its slot <c>+0x0D</c> (<c>0x004E2C30</c>),
    /// which after the kick calls <c>0x004E2E70(0, new owner, 0)</c>: the taker's creature on the cell floor
    /// walks out through the door in 121 and is free once off the floor; another side's captive stays.</summary>
    [Fact]
    public void APrisonTakenByItsCaptivesKeeperLetsTheCaptiveWalkOutThroughTheDoor()
    {
        (GameDatabase db, WorldState world) = World(convertible: true);
        CreatureState captive = Prisoner(db, world, Rival, Cell);
        CreatureState stranger = Prisoner(db, world, Hero, new TilePos(7, 5));
        var sim = new GameSimulation(db, world, seed: 42,
            [new TileWorkSystem(), new CreatureMovementSystem(), new PrisonSystem(), new PrisonerSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        for (int i = 0; i < 2000 && Prison(db, world).OwnerPlayerId != Rival; i++)
        {
            world.QueueWork(Rim.X, Rim.Y, TileWorkKind.ConvertRoom, Rival);
            sim.Tick();
        }

        Assert.Equal(Rival, Prison(db, world).OwnerPlayerId);
        Assert.True(JailBreakRules.IsEscaping(captive));
        // 0x004E2C63 passes 0 for the message: a change of owner tells neither keeper of a jail break.
        Assert.DoesNotContain(world.Messages.Entries, m => m.Kind == PlayerMessageKind.PrisonersReleased);
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_released" && e.Detail.StartsWith($"creature={captive.Id} ", StringComparison.Ordinal));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "prisoner_released" && e.Detail.StartsWith($"creature={stranger.Id} ", StringComparison.Ordinal));

        bool crossedTheDoor = false;
        for (int i = 0; i < 400 && PrisonRules.IsImprisoned(captive); i++)
        {
            sim.Tick();
            crossedTheDoor |= captive.Tile == Door;
        }

        Assert.False(PrisonRules.IsImprisoned(captive));
        Assert.True(crossedTheDoor, "the captive did not leave through the door");
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_freed" && e.Detail.StartsWith($"creature={captive.Id} ", StringComparison.Ordinal)
            && e.Detail.Contains("reason=walked_out"));
    }

    /// <summary>Q976: the overcrowding break calls <c>0x004E2E70(1, 0, 1)</c>, which asks a creature's
    /// container state and owner, not captivity: the keeper's own creature standing in the cell walks
    /// out with the captives and is idle once off the floor.</summary>
    [Fact]
    public void AnOvercrowdingBreakSendsOutTheKeepersOwnCreatureStandingInTheCell()
    {
        (GameDatabase db, WorldState world) = World(3);   // one floor tile, (6, 4): capacity two
        var floor = new TilePos(6, 4);
        for (int i = 0; i < 4; i++)
        {
            Prisoner(db, world, Rival, floor);
        }

        CreatureState visitor = world.SpawnCreature(db, GoblinId, Keeper, floor);
        CreatureState last = world.SpawnCreature(db, GoblinId, Rival, floor);
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world, new PutIn(last, Index(world, floor)));
        sim.Tick();

        Assert.Contains(sink.Events, e => e.Kind == "jail_break");
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_released" && e.Detail.StartsWith($"creature={visitor.Id} ", StringComparison.Ordinal));
        Assert.True(JailBreakRules.IsEscaping(visitor));

        RoomInstance prison = Prison(db, world);
        for (int i = 0; i < 400 && JailBreakRules.IsEscaping(visitor); i++)
        {
            sim.Tick();
        }

        Assert.False(JailBreakRules.IsEscaping(visitor));
        Assert.False(prison.IsInterior(Index(world, visitor.Tile)));
        Assert.Equal(CreatureStateMachine.Idle, visitor.Dk2StateId);
    }

    /// <summary>Q1940: 0x004E8722-0x004E8754 refuses only a captive's states (14), a fight (22) and a creature already
    /// at 122 or bound for it.</summary>
    [Theory]
    [InlineData(ThreatFleeRules.FledState, 0, true)]
    [InlineData(TravelToPoint, ThreatFleeRules.FledState, true)]
    [InlineData(TravelToPoint, 169, true)]
    [InlineData(TravelToPoint, 92, true)]
    [InlineData(TravelToPoint, 131, true)]    // a device's state is the other arm's
    [InlineData(TravelToPoint, 116, false)]
    [InlineData(Approaching, 200, false)]
    [InlineData(Fleeing, 0, false)]
    [InlineData(ThreatFleeRules.FledState, JailBreakRules.BreakingOutState, false)]   // the word is read whatever the state
    public void ACreatureBreaksOffAllButCaptivityAndAFightToBreakIn(int state, int behind, bool breaksIn)
    {
        (GameDatabase db, WorldState world) = World();
        Prisoner(db, world, Hero, Cell);
        var sim = new GameSimulation(db, world, seed: 42, [new RescueSystem()]);
        CreatureState hero = Rescuer(db, world);
        sim.Tick();
        hero.Dk2StateId = state;
        hero.UtilityNewState = behind;

        StepOnto(hero, Rim);
        sim.Tick();

        Assert.Equal(breaksIn ? JailBreakRules.BreakingOutState : state, hero.Dk2StateId);
    }

    [Fact]
    public void WithNoAllyInTheCell_OrWithoutTheFlag_NobodyBreaksIn()
    {
        (GameDatabase db, WorldState world) = World();
        Prisoner(db, world, Rival, Cell);
        (GameSimulation sim, _) = Simulation(db, world);
        CreatureState hero = Rescuer(db, world);
        sim.Tick();
        StepOnto(hero, Rim);
        sim.Tick();
        Assert.NotEqual(JailBreakRules.BreakingOutState, hero.Dk2StateId);

        (GameDatabase db2, WorldState world2) = World();
        Prisoner(db2, world2, Hero, Cell);
        (GameSimulation sim2, _) = Simulation(db2, world2);
        CreatureState plain = Rescuer(db2, world2, flags: 0);
        sim2.Tick();
        StepOnto(plain, Rim);
        sim2.Tick();
        Assert.NotEqual(JailBreakRules.BreakingOutState, plain.Dk2StateId);
    }

    /// <summary>Q1719: <c>0x004739E0</c> zeroes <c>DroppedToDoJobId</c> (creature <c>+0x2BC</c>) on the walk
    /// out. The door-step arm <c>0x00473B38</c>-<c>0x00473B5D</c> stores the zero when
    /// <c>0x00471890</c> accepted the step onto the door; the ordinary approach to the tile south of the
    /// door (<c>0x00473B6D</c>-<c>0x00473C2D</c>) stores nothing. The refused-step and no-door arms are not
    /// covered here: no supported fixture was found that reaches them, and whether a refused route input
    /// can arise at all (dynamic blockers, cached origins) remains qualified. They are recorded in the
    /// handoff, not fixtured.</summary>
    [Fact]
    public void WalkingOutOfTheDoorClearsTheDroppedJob_AndTheApproachLegKeepsIt()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState comrade = Prisoner(db, world, Hero, Cell);
        comrade.DroppedToDoJob = JobType.Research;
        CreatureState stranger = Prisoner(db, world, Rival, new TilePos(7, 5));
        stranger.DroppedToDoJob = JobType.Train;
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);
        CreatureState hero = Rescuer(db, world);
        sim.Tick();
        StepOnto(hero, Rim);

        bool sawOrdinarySouthLeg = false;
        bool crossedTheDoor = false;
        for (int i = 0; i < 300 && PrisonRules.IsImprisoned(comrade); i++)
        {
            sim.Tick();
            // The first escape run from the cell floor walks to a random point of the tile south of the
            // door (0x00473C10/0x00473C2D): the leg is reached when the route aims at (5, 3) from the floor.
            if (!sawOrdinarySouthLeg
                && JailBreakRules.IsEscaping(comrade)
                && comrade.Tile == Cell
                && comrade.Body.PathTargetPos.X >> 16 == Door.X
                && comrade.Body.PathTargetPos.Y >> 16 == Door.Y + 1
                && comrade.Body.PathTotalCount != 0)
            {
                sawOrdinarySouthLeg = true;
                // The approach stores nothing (0x00473B6D-0x00473C2D): the job is still there mid-leg.
                Assert.Equal(JobType.Research, comrade.DroppedToDoJob);
            }

            crossedTheDoor |= comrade.Tile == Door;
        }

        Assert.True(sawOrdinarySouthLeg, "the ordinary approach to the south tile was never reached");
        Assert.True(crossedTheDoor, "the comrade did not step onto the door tile");
        Assert.False(PrisonRules.IsImprisoned(comrade));
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_freed" && e.Detail.StartsWith($"creature={comrade.Id} ", StringComparison.Ordinal)
            && e.Detail.Contains("reason=walked_out"));
        // 0x00473B38 accepted the step (0x00473B3D), the door opened, and 0x00473B5D zeroed +0x2BC.
        byte door = world.TileAtIndex(Prison(db, world).TileIndices[0]).PrisonDoor;
        Assert.Equal(JailBreakRules.Activated | JailBreakRules.Open | JailBreakRules.Broken, door);
        Assert.Equal(JobType.None, comrade.DroppedToDoJob);
        // A captive the release does not take keeps its job (independent control in the same fixture).
        Assert.True(PrisonRules.IsImprisoned(stranger));
        Assert.Equal(JobType.Train, stranger.DroppedToDoJob);
    }
}
