// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Navigation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The Prison: capture, withering, skeletons and the jail break
/// (ADR-0064) — the other branch of DK2's imp task kind 13, and the half of
/// carrying ADR-0063 stopped short of. CONFIRMED (owner, 2026-09-05): only an imp
/// can carry a corpse to a graveyard, an injured creature to its bed, or an enemy
/// creature to prison; a hand of evil can then pick that creature up from prison
/// and drop it around the dungeon, back in prison, or onto a torture rack. So the
/// hand never touches a body, and a prisoner is the one creature a keeper may lift
/// that it does not own.</summary>
public class PrisonTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte ImpId = Dk2TerrainFixture.ImpCreatureId;
    private const byte GoblinId = 7;
    private const byte SkeletonId = Dk2TerrainFixture.SkeletonCreatureId;
    private const int Second = SimulationTiming.TicksPerSecond;

    // A real 3x3 prison at (4..6, 3..5) — DK2's smallest working one, and the size
    // the owner read a capacity of TWO off the status bar (Q166). The three named
    // cells are three of its nine tiles; the floor around it is paved so there is
    // somewhere to stand imps and lay bodies down. A 1x3 column is not a prison at
    // all under the capacity rule: no inner tile, no capacity, no room.
    private static readonly TilePos CellA = new TilePos(4, 3);
    private static readonly TilePos CellB = new TilePos(5, 4);
    private static readonly TilePos CellC = new TilePos(6, 5);
    private static readonly TilePos Floor = new TilePos(2, 3);

    private static GameDatabase Db
    {
        get
        {
            return Dk2TerrainFixture.Database();
        }
    }

    private static WorldState World(GameDatabase db)
    {
        return Dk2TerrainFixture.Sellable(WorldState.FromMap(
        db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]));
    }

    private static GameSimulation Simulation(
        GameDatabase db, WorldState world, ListEventSink? sink = null, ISimulationSystem? last = null)
    {
        var systems = new List<ISimulationSystem>
        {
            new HandSystem(),
            new RoomSellSystem(),
            new CreatureMovementSystem(),
            new ImpTaskSystem(),
            new CreatureSleepSystem(),
            new CreatureUpdateSystem(new CreatureEatSystem()),
            new CreatureHealthSystem(),
            new PrisonSystem(),
            new PrisonerSystem(),
        };
        if (last is not null)
        {
            systems.Add(last);
        }

        var sim = new GameSimulation(db, world, seed: 42, systems);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    /// <summary>Lays a room tile down without going through the build rules.</summary>
    private static void Paint(GameDatabase db, WorldState world, RoomTypeId type, TilePos at)
    {
        ref TileState tile = ref world.Tile(at.X, at.Y);
        RoomRules.Place(db, ref tile, db.Room(type), Keeper);
    }

    /// <summary>
    /// Paves the ground and paints DK2's smallest working prison on it: 3x3 at
    /// (4..6, 3..5), which holds two.
    /// </summary>
    private static void Prison(GameDatabase db, WorldState world)
    {
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 8; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        for (int y = 3; y <= 5; y++)
        {
            for (int x = 4; x <= 6; x++)
            {
                Paint(db, world, RoomTypeId.Prison, new TilePos(x, y));
            }
        }
    }

    /// <summary>A 5x5 prison, <b>whose fenced interior is exactly the 3x3 that
    /// <see cref="Prison"/> is</b>, so <c>CellA</c>, <c>CellB</c> and <c>CellC</c> mean the
    /// same tiles in both. Used wherever a prisoner has to move: a 3x3's interior is one
    /// tile and nothing can walk anywhere in it (owner, 2026-09-11, Q306). DK2 shows
    /// "Captives held: 6 / 10" on a room this size.</summary>
    private static void BigPrison(GameDatabase db, WorldState world)
    {
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 8; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        for (int y = 2; y <= 6; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                Paint(db, world, RoomTypeId.Prison, new TilePos(x, y));
            }
        }
    }

    /// <summary>
    /// Puts a creature on the floor before tick 0 — the same helper
    /// <c>CarryingTests</c> uses, and for the same reason: a collapse is booked
    /// once a game second, so setting health to zero alone leaves nineteen ticks
    /// in which an imp takes some other job.
    /// </summary>
    private static void Down(in StateHookContext hooks, CreatureState creature)
    {
        creature.Health = 0;
        Assert.True(CreatureDeathRules.Collapse(hooks, creature));
    }

    /// <summary>Imprisons a second captive in <see cref="CellB"/> the first tick the imp is
    /// carrying, so the 3x3 prison fills during the walk.</summary>
    private sealed class FillWhenCarrying : ISimulationSystem
    {
        private readonly GameDatabase _db;
        private readonly CreatureState _imp;
        private readonly bool _atTheDoor;

        public FillWhenCarrying(GameDatabase db, CreatureState imp, bool atTheDoor = false)
        {
            _db = db;
            _imp = imp;
            _atTheDoor = atTheDoor;
        }

        private bool _filled;
        public string Name
        {
            get
            {
                return "FillWhenCarrying";
            }
        }

        /// <summary>With <paramref name="atTheDoor"/>, waits until the imp has set off from the door into the
        /// cell (state 44's walk), so the Prison fills after state 43's own check.</summary>
        public void Execute(SimulationContext context)
        {
            if (_filled || _imp.Activity != CreatureActivity.CarryingBody)
            {
                return;
            }

            if (_atTheDoor && _imp.UtilityNewState != ImpStates.AtThePrisonDoor)
            {
                return;
            }

            _filled = true;
            Prisoner(_db, context.World, CellB);
        }
    }

    /// <summary>The hand's put-in on the first turn, through the simulation's own hooks, so the claim can draw.</summary>
    private sealed class PutInOnce : ISimulationSystem
    {
        private readonly CreatureState _captive;
        private readonly byte _keeper;

        public PutInOnce(CreatureState captive, byte keeper)
        {
            _captive = captive;
            _keeper = keeper;
        }

        public string Name
        {
            get
            {
                return "PutInOnce";
            }
        }

        public void Execute(SimulationContext context)
        {
            if (context.Tick.Value == 0)
            {
                Assert.True(PrisonRules.Imprison(context.Hooks, _captive, _keeper,
                    (_captive.Tile.Y * context.World.Width) + _captive.Tile.X, dropped: true));
            }
        }
    }

    private static CreatureState Prisoner(
        GameDatabase db, WorldState world, TilePos cell, byte owner = Rival)
    {
        CreatureState captive = world.SpawnCreature(db, GoblinId, owner, cell);
        int index = (cell.Y * world.Width) + cell.X;
        // Freshly knocked out, as an imp's prisoner is: its whole dying window left.
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), captive));
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, index));
        if (RoomIndex.RoomAt(world, db, index) is { } room && !room.IsInterior(index))
        {
            // No captive is let in on the rim (114 asks for the floor); one already past 114 there stays one.
            StatePlacement.Place(captive, PrisonRules.DecidingState);
        }

        return captive;
    }

    // ---- capture ----------------------------------------------------------

    [Fact]
    public void AnImpDragsAnEnemyToAPrisonRatherThanToABed()
    {
        // Kind 13's other branch. Same task, same priority, different room -
        // the original's handler carries the pair of room ids (2 and 11) and
        // picks between them on ownership.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);

        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        world.SpawnCreature(db, ImpId, Keeper, Floor);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 30 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(CreatureActivity.Imprisoned, enemy.Activity);
        Assert.Equal(Keeper, enemy.PrisonOwnerPlayerId);

        // Still the rival's creature. A prisoner changes jailers, not keepers.
        Assert.Equal(Rival, enemy.OwnerPlayerId);
        Assert.Contains(sink.Events, e => e.Kind == "creature_imprisoned");
    }

    [Fact]
    public void AnAdmittedPrisonerIsFortyThreeFortyFourThenFortySix()
    {
        // 42 walks an enemy in 6 to 43, which on the door tile walks into the cell resuming 44; 44
        // admits it and walks back to the door resuming 46 (0x00467DD0, 0x00468010, ADR-0681).
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);
        imp.Flags = 0x20;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Assert.Equal(
            [(ImpStates.TaskSelection, 0, 0),
             (6, ImpStates.TaskSelection, ImpStates.PickingUpCasualty),
             (ImpStates.PickingUpCasualty, ImpStates.TaskSelection, CreatureStateMachine.Idle),
             (6, ImpStates.PickingUpCasualty, ImpStates.CarryingToPrison),
             (ImpStates.CarryingToPrison, ImpStates.PickingUpCasualty, CreatureStateMachine.Idle),
             (6, ImpStates.CarryingToPrison, ImpStates.AtThePrisonDoor),
             (ImpStates.AtThePrisonDoor, ImpStates.CarryingToPrison, CreatureStateMachine.Idle),
             (6, ImpStates.AtThePrisonDoor, ImpStates.LeavingThePrisoner),
             (ImpStates.LeavingThePrisoner, ImpStates.AtThePrisonDoor, CreatureStateMachine.Idle),
             (ImpStates.TaskSelection, ImpStates.AtThePrisonDoor, CreatureStateMachine.Idle)],
            ImpStateTrace.Seen(sim, imp, 30 * Second,
                () => sink.Events.Any(e => e.Kind == "creature_imprisoned")
                      && imp.Dk2StateId == ImpStates.TaskSelection));
        Assert.Equal((byte)0x29, imp.Flags);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void ARefusedBodyIsPutDownThroughFortySevenAndFortyEight()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        Prisoner(db, world, CellA);
        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);
        imp.Flags = 0x20;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, new FillWhenCarrying(db, imp, atTheDoor: true));

        // The walk into 48 is 47's, so 47 is the saved caller the id is handed back with.
        Assert.Equal(
            [(ImpStates.TaskSelection, 0, 0),
             (6, ImpStates.TaskSelection, ImpStates.PickingUpCasualty),
             (ImpStates.PickingUpCasualty, ImpStates.TaskSelection, CreatureStateMachine.Idle),
             (6, ImpStates.PickingUpCasualty, ImpStates.CarryingToPrison),
             (ImpStates.CarryingToPrison, ImpStates.PickingUpCasualty, CreatureStateMachine.Idle),
             (6, ImpStates.CarryingToPrison, ImpStates.AtThePrisonDoor),
             (ImpStates.AtThePrisonDoor, ImpStates.CarryingToPrison, CreatureStateMachine.Idle),
             (ImpStates.TaskSelection, ImpStates.TakingTheRefusedBody, CreatureStateMachine.Idle)],
            ImpStateTrace.Seen(sim, imp, 30 * Second,
                () => sink.Events.Any(e => e.Kind == "body_dropped")));
        Assert.Equal((byte)0x29, imp.Flags);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    /// <summary>State 44's test (<c>0x00468010</c>): an interior cell of an open Prison with room, not
    /// who stands on it; a closed door (<c>+0x59</c>) or a full room refuses.</summary>
    [Fact]
    public void ThePrisonAdmitsOnAnOccupiedCellWithRoom_ButNotWhenFull_ClosedOrOnTheRim()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        int cell = (CellB.Y * world.Width) + CellB.X;
        Prisoner(db, world, CellB);

        Assert.True(PrisonRules.AdmitsAt(world, db, cell));
        Assert.False(PrisonRules.AdmitsAt(world, db, (CellA.Y * world.Width) + CellA.X));

        RoomInstance prison = Assert.Single(RoomIndex.Build(world, db), r => r.Definition.TypeId == RoomTypeId.Prison);
        JailBreakRules.DoorOf(world, prison) &= unchecked((byte)~JailBreakRules.Activated);
        Assert.False(PrisonRules.AdmitsAt(world, db, cell));
        JailBreakRules.DoorOf(world, prison) |= JailBreakRules.Activated;

        Prisoner(db, world, CellC);
        Assert.False(PrisonRules.AdmitsAt(world, db, cell));
    }

    /// <summary>Exit 2: a Prison full at the door sends the imp on with the body to the nearest other
    /// one with space (<c>0x004C6610</c>), resuming 43.</summary>
    [Fact]
    public void AnImpTurnedAwayAtAFullPrisonCarriesTheBodyOnToAnotherWithSpace()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 9; x <= 14; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        for (int y = 3; y <= 5; y++)
        {
            for (int x = 10; x <= 12; x++)
            {
                Paint(db, world, RoomTypeId.Prison, new TilePos(x, y));
            }
        }

        Prisoner(db, world, CellA);
        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, new FillWhenCarrying(db, imp));

        for (int i = 0; i < 60 * Second && !PrisonRules.IsImprisoned(enemy); i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "prisoner_redirected" && e.Detail.Contains($"body={enemy.Id}"));
        Assert.True(PrisonRules.IsImprisoned(enemy));
        Assert.Equal(new TilePos(11, 4), enemy.Tile);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "body_dropped");
    }

    /// <summary>Exit 4: no Prison under the imp and none with space: the body is put down where the imp
    /// stands, the imp's fight bits set; the body stays dying, as DK2's did when watched (Q729).</summary>
    [Fact]
    public void ABodyWithNoPrisonLeftIsPutDownWhereTheImpStands_StillLying()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, new UnpaintWhenCarrying(imp));

        for (int i = 0; i < 60 * Second && !sink.Events.Any(e => e.Kind == "body_dropped"); i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "body_dropped" && e.Detail.Contains("reason=no_prison"));
        Assert.True(CreatureDeathRules.IsDying(enemy));
        Assert.False(PrisonRules.IsImprisoned(enemy));
        Assert.Equal(enemy.Tile, imp.Tile);
        Assert.Equal(9, imp.Flags & 9);
    }

    /// <summary>Takes the Prison away while the imp carries, so it arrives at no Prison.</summary>
    private sealed class UnpaintWhenCarrying : ISimulationSystem
    {
        private readonly CreatureState _imp;

        public UnpaintWhenCarrying(CreatureState imp)
        {
            _imp = imp;
        }

        private bool _done;
        public string Name
        {
            get
            {
                return "UnpaintWhenCarrying";
            }
        }

        public void Execute(SimulationContext context)
        {
            if (_done || _imp.Activity != CreatureActivity.CarryingBody)
            {
                return;
            }

            _done = true;
            for (int y = 3; y <= 5; y++)
            {
                for (int x = 4; x <= 6; x++)
                {
                    context.World.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                }
            }
        }
    }

    [Fact]
    public void AnImpLeavesAnEnemyLyingWhenItsKeeperHasNoPrison()
    {
        // What ADR-0063 shipped as a deliberate stop, kept as a rule: without
        // somewhere to put a body, nobody sets off for it.
        GameDatabase db = Db;
        WorldState world = World(db);

        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        Assert.False(PrisonRules.IsImprisoned(enemy));
        Assert.NotEqual(CreatureActivity.FetchingBody, imp.Activity);
        Assert.NotEqual(CreatureActivity.CarryingBody, imp.Activity);
    }

    [Fact]
    public void APrisonThatFillsDuringTheCarryTurnsTheBodyAwayAtTheDoor()
    {
        // CONFIRMED (owner, 2026-09-13 and 2026-10-05): a prison that fills while
        // the imp carries a victim to it refuses at delivery, and the body is left
        // bleeding on the rim (ADR-0148).
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);

        // Full is TWO on a 3x3, not one per tile (Q166): one now, one mid-walk.
        Prisoner(db, world, CellA);

        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, new FillWhenCarrying(db, imp));
        for (int i = 0; i < 30 * Second; i++)
        {
            sim.Tick();
        }

        Assert.False(PrisonRules.IsImprisoned(enemy));
        Assert.Contains(sink.Events, e =>
            e.Kind == "body_dropped" && e.Detail.Contains("reason=not_admitted"));

        // It ends up on the room, and on the rim rather than in the one cell.
        RoomInstance prison = RoomIndex.Build(world, db)
            .Single(r => r.Definition.TypeId == RoomTypeId.Prison);
        int at = (enemy.Tile.Y * world.Width) + enemy.Tile.X;
        Assert.Contains(at, prison.TileIndices);
        Assert.False(prison.IsInterior(at));

        // And it is left there: no second carry, so no pick-up-and-drop loop.
        Assert.Single(sink.Events, e => e.Kind == "body_dropped");
    }

    /// <summary>Q1857: a casualty whose window ends in an Imp's arms is freed and its body is a new thing on the floor. The
    /// Imp's tag names nobody (<c>0x0048B693</c>), its walk goes on, and the carry state finds no body at the end
    /// (<c>0x00468010</c>).</summary>
    [Fact]
    public void ACasualtyThatDiesInTheArmsIsLetGoAndTheWalkGoesOn()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);
        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 30 * Second && imp.CarriedCreatureId < 0; i++)
        {
            sim.Tick();
        }

        Assert.Equal(enemy.Id, imp.CarriedCreatureId);
        int target = imp.TargetTileIndex;
        enemy.DyingTicks = CreatureDeathRules.DyingWindowTicks(db);
        sim.Tick();

        Assert.True(CreatureDeathRules.IsCorpse(enemy));
        Assert.Equal((-1, -1), (imp.CarriedCreatureId, enemy.CarriedByCreatureId));
        TilePos lies = enemy.Tile;
        Assert.NotEqual(target, world.TileIndex(imp.Tile));
        for (int i = 0; i < 30 * Second && world.TileIndex(imp.Tile) != target; i++)
        {
            Assert.Equal(CreatureActivity.CarryingBody, imp.Activity);
            sim.Tick();
        }

        // Inside the target tile too, until the route itself is walked out.
        Assert.Equal(target, world.TileIndex(imp.Tile));
        int inside = 0;
        for (; inside < 30 && imp.HasRoute; inside++)
        {
            Assert.Equal(CreatureActivity.CarryingBody, imp.Activity);
            sim.Tick();
        }

        Assert.InRange(inside, 1, 29);
        sim.Run(2);
        Assert.NotEqual(CreatureActivity.CarryingBody, imp.Activity);
        Assert.Equal(lies, enemy.Tile);
    }

    [Fact]
    public void NoImpSetsOffForAnEnemyWhileEveryPrisonIsAlreadyFull()
    {
        // The rescue selector 0x0046D810 raises no task when no Prison has a place,
        // and the owner never saw an imp carry a body to a full prison (ADR-0354).
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        Prisoner(db, world, CellA);
        Prisoner(db, world, CellB);

        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Floor);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
            Assert.NotEqual(CreatureActivity.FetchingBody, imp.Activity);
            Assert.NotEqual(CreatureActivity.CarryingBody, imp.Activity);
        }

        Assert.Equal(new TilePos(1, 1), enemy.Tile);
    }

    [Fact]
    public void APrisonWithSpaceTakesTheBodyAFullerOneWouldRefuse()
    {
        // A full prison is passed over for one with space, where the body goes.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);

        // A second prison further off, with three interior tiles of its own.
        for (int y = 1; y <= 4; y++)
        {
            for (int x = 9; x <= 13; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 9; x <= 13; x++)
            {
                Paint(db, world, RoomTypeId.Prison, new TilePos(x, y));
            }
        }

        Prisoner(db, world, CellA);
        Prisoner(db, world, CellB);

        CreatureState enemy = world.SpawnCreature(db, GoblinId, Rival, new TilePos(1, 1));
        Down(new StateHookContext(world, db), enemy);
        world.SpawnCreature(db, ImpId, Keeper, Floor);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 90 * Second; i++)
        {
            sim.Tick();
        }

        Assert.True(PrisonRules.IsImprisoned(enemy));
        Assert.True(enemy.Tile.X >= 9);
    }

    [Fact]
    public void APrisonerDroppedOnATempleIsSacrificedRatherThanFreed()
    {
        // The Temple is ADR-0064's one exception, and it took an owner to find it:
        // dropping a wizard captive on a Temple sacrificed it, the gods accepting
        // the offering (Q314, CONFIRMED owner 2026-09-16). This test asserted the
        // opposite for a day, under a comment that named the doubt honestly.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);

        // A 3×3 Temple whose centre, (2, 7), is its pool: only there is an offering made (ADR-0400).
        for (int y = 6; y <= 8; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Temple), Keeper);
            }
        }

        CreatureState captive = Prisoner(db, world, CellB);

        // Through DK2's route (ADR-0847): no offering at the drop; 76's enemy arm (0x0046EF29-0x0046EF99) sets 101
        // with the Temple's owner in the jailer word, and 101 offers it the turn after.
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 42, Systems.SimulationSystems.Default());
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, captive.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(2, 7))));
        Assert.Contains(world.Creatures, c => c.Id == captive.Id);
        sim.Tick();
        Assert.Equal(TempleStep.EnteringState, captive.Dk2StateId);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        sim.Run(2);

        Assert.DoesNotContain(world.Creatures, c => c.Id == captive.Id);
        Assert.Contains(sink.Events, e => e.Kind == "sacrificed_in_pool" && e.Detail.Contains($"creature={captive.Id} "));
    }
    [Fact]
    public void ThreeByThreeIsDk2sSmallestPrisonAndItHoldsTwo()
    {
        // CONFIRMED off DK2's own status bar (owner, 2026-09-06):
        // "Captives held: 0 / 2 ... Maximum Skeletons: 2" on a 3x3.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);

        RoomInstance prison = RoomIndex.Build(world, db)
            .Single(r => r.Definition.TypeId == RoomTypeId.Prison);
        Assert.Equal(9, prison.TileCount);
        Assert.Equal(1, prison.InteriorTileCount);
        Assert.Equal(2, PrisonRules.Capacity(prison));

        Prisoner(db, world, CellA);

        // One in, one to go.
        Assert.True(PrisonRules.HasPlaceFor(world, prison));

        Prisoner(db, world, CellB);
        Assert.Equal(2, PrisonRules.PrisonerCount(world, prison));

        // Full at two, with seven empty tiles still in the room.
        Assert.False(PrisonRules.HasPlaceFor(world, prison));
    }

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(2, 2, 0)]
    [InlineData(1, 5, 0)]
    [InlineData(3, 3, 2)]
    [InlineData(3, 4, 3)]
    [InlineData(4, 4, 5)]
    [InlineData(5, 5, 10)]
    public void APrisonHoldsItsInnerTilesPlusOne(int w, int h, int expected)
    {
        // A room with no inner tile has no capacity -- the owner's "any smaller
        // size and it doesn't render like a prison" half -- and DK2's "+1" never
        // fires because the count is zero. Neither the 4x4 nor the 5x5 row is a
        // prediction any more: the status bar read "6 / 10" and "0 / 5" on
        // 2026-09-11 (ADR-0139). interior + 1 fits all three observed sizes, and
        // the 4x4 discriminates: a 3x3 cannot separate it from interior x 2.
        GameDatabase db = Db;
        WorldState world = World(db);

        for (int y = 3; y < 3 + h; y++)
        {
            for (int x = 4; x < 4 + w; x++)
            {
                Paint(db, world, RoomTypeId.Prison, new TilePos(x, y));
            }
        }

        RoomInstance prison = RoomIndex.Build(world, db)
            .Single(r => r.Definition.TypeId == RoomTypeId.Prison);
        Assert.Equal(w * h, prison.TileCount);
        Assert.Equal(expected, PrisonRules.Capacity(prison));
    }

    [Fact]
    public void AnImprisonedCreatureIsNotPickedUpAndCarriedOffAgain()
    {
        // A prisoner is not a body. CarryRules refuses it outright, which is
        // what stops the jailer's own imps ferrying prisoners back and forth.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);

        Assert.False(CarryRules.IsCarryable(captive));
    }

    // ---- withering --------------------------------------------------------

    [Fact]
    public void APrisonerWakesAtItsDyingWindowLeftPlusATenth_AndLosesTwelveHealthEverySeventeenthTurn()
    {
        // Q726 (binary 2026-11-02): the collapse writes the dying window, 240, into health
        // (0x004B2FA0), and the imp's state 44 admits the body (0x004E2C70), which adds a
        // tenth of the level-scaled maximum: a fresh Goblin's 240 + 150. Not ADR-0071's sixth,
        // which only the Stone Knight's blow path (0x00490120) writes.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);

        Assert.Equal(CreatureDeathRules.DyingWindowTicks(db) + (db.CreatureById(GoblinId).Hp / 10), captive.Health);
        Assert.Equal(390, captive.Health);

        GameSimulation sim = Simulation(db, world);

        // Twelve at a time, not three a second: the hook reloads variable19 << 2 (ADR-0171).
        // It bites on the fifth turn after entry and then every 17 (Q424): turns 4, 21, 38.
        for (int i = 0; i < 4; i++)
        {
            sim.Tick();
        }

        Assert.Equal(390, captive.Health);
        sim.Tick();
        Assert.Equal(390 - 12, captive.Health);
        for (int i = 0; i < 16; i++)
        {
            sim.Tick();
        }

        Assert.Equal(390 - 12, captive.Health);
        sim.Tick();
        Assert.Equal(390 - 24, captive.Health);
    }

    [Fact]
    public void ACasualtyThatLayLongerArrivesWithLess_TheWindowItHasLeftPlusATenth_CappedAtItsMaximum()
    {
        // 217 spends the window in health while the body lies undragged (dying-states.md §1).
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState lain = world.SpawnCreature(db, GoblinId, Rival, CellA);
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), lain));
        lain.DyingTicks = 100;
        CreatureDef goblin = db.CreatureById(GoblinId);
        Assert.Equal(140 + 150, PrisonRules.AdmissionHealth(db, goblin, lain));

        CreatureState awake = world.SpawnCreature(db, GoblinId, Rival, CellB);
        awake.Health = goblin.Hp - 10;
        Assert.Equal(goblin.Hp, PrisonRules.AdmissionHealth(db, goblin, awake));
    }

    [Fact]
    public void ACapturedGoblinIsASkeletonInOneHundredAndThirtySevenGameSeconds()
    {
        // The whole clock end to end. A fresh Goblin prisoner sits at 240 + 150 = 390 (Q726), and
        // a bite is 4 x -3 = -12, so the 33rd bite finishes it. The Prison hook bites on the
        // fifth turn after entry and then every 17 (reload 16, Q424): turn 4 + 17 x 32 = 548,
        // so 137 game seconds.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);
        int captiveId = captive.Id;

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 548; i++)
        {
            sim.Tick();
        }

        Assert.NotNull(world.CreatureById(captiveId));

        sim.Tick();
        Assert.Null(world.CreatureById(captiveId));

        CreatureState skeleton = Assert.Single(world.Creatures);
        Assert.Equal(SkeletonId, skeleton.CreatureTypeId);
    }

    [Fact]
    public void APrisonerThatWithersAwayRisesAsASkeletonForItsJailer()
    {
        // The manual, in its own words: "any creatures that perish in Prison
        // will rise as Skeletons under your control". The Prison's
        // CreatedCreatureId is 9 and this is the only thing in the project that
        // reads that column.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);
        captive.Health = 3;
        int captiveId = captive.Id;

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // Where it STOOD, not where it went in. Since ADR-0073 a prisoner
        // shuffles about its cell, so the tile it dies on is whichever one it
        // had wandered to - and "replaced where it stands" is the actual rule,
        // which this used to assert only by accident of the creature never
        // moving.
        TilePos died = captive.Tile;
        // Five seconds, not two: the cell bites once every four (ADR-0171), so a
        // prisoner on 3 health survives the first three seconds whatever its total.
        for (int i = 0; i < 5 * Second; i++)
        {
            sim.Tick();
            if (world.CreatureById(captiveId) is null)
            {
                break;
            }

            died = captive.Tile;
        }

        Assert.Null(world.CreatureById(captiveId));

        CreatureState skeleton = Assert.Single(world.Creatures);
        Assert.Equal(SkeletonId, skeleton.CreatureTypeId);

        // The jailer's, not the rival's. That is the whole point of the room.
        Assert.Equal(Keeper, skeleton.OwnerPlayerId);
        Assert.Equal(died, skeleton.Tile);
        Assert.InRange(skeleton.Tile.X, 4, 6);
        Assert.InRange(skeleton.Tile.Y, 3, 5);
        Assert.Equal(db.CreatureById(SkeletonId).Hp, skeleton.Health);
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_perished");
    }

    [Fact]
    public void ASkeletonInACellDoesNotWitherAtAllBecauseItNeverEats()
    {
        // STRONGLY INFERRED from the binary (Q173): the routine that applies
        // PrisonModifyCreatureHealthPerSecond, in the prison state category's
        // update hook, takes the health off ONLY when the creature's HungerFill is
        // non-zero — the wither is hunger. That makes a Skeleton stable in a cell
        // for ever, and a Skeleton is what a prison makes, so the room's own
        // product is immune to the room.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);

        CreatureState bones = world.SpawnCreature(db, SkeletonId, Rival, CellA);
        Assert.True(PrisonRules.Imprison(
            new StateHookContext(world, db), bones, Keeper, (CellA.Y * world.Width) + CellA.X));

        // Whatever the arrival health is - two petals, like anybody else - it
        // stays there.
        int arrived = bones.Health;

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 60 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(arrived, bones.Health);
        Assert.True(PrisonRules.IsImprisoned(bones));

        // And the control, on the same map and the same clock: a Goblin does.
        CreatureState goblin = Prisoner(db, world, CellB);
        int before = goblin.Health;
        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        Assert.True(goblin.Health < before);
    }

    [Fact]
    public void APrisonerLeavesNoBodyAndNoCorpseBehindIt()
    {
        // Dying in a prison is not the ordinary death: there is no collapse, no
        // rescue window and nothing for another imp to carry to a graveyard.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);
        captive.Health = 1;

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 2 * Second; i++)
        {
            sim.Tick();
        }

        Assert.DoesNotContain(world.Creatures, CreatureDeathRules.IsCorpse);
        Assert.DoesNotContain(world.Creatures, CreatureDeathRules.IsDying);
    }

    /// <summary>
    /// A prisoner does not work, sleep or grow hungry. <b>It used to not walk
    /// either, and that half is gone</b> (ADR-0073): the two assertions this
    /// test lost - that the creature never left its arrival tile and never held
    /// a path - were the stated narrowing Q172 was raised against, and DK2's
    /// prisoners shuffle about their cell. What survives is everything that was
    /// a rule rather than a gap.
    /// </summary>
    [Fact]
    public void APrisonerDoesNotWorkOrSleep()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        // Wandering is not a change of activity: the original stays in its
        // prison states throughout, and so does this. Nor is walking to a
        // chicken - the same three labels cover all six prison states.
        Assert.Equal(CreatureActivity.Imprisoned, captive.Activity);

        // It moved, but only ever inside the cell.
        Assert.InRange(captive.Tile.X, 4, 6);
        Assert.InRange(captive.Tile.Y, 3, 5);
    }

    [Fact]
    public void AnotherKeepersPrisonerDoesGrowHungry()
    {
        // DK2 suppresses the hunger clock on a bit of the state record's flag
        // byte, and the fifteen states that set it are drinking, gambling and
        // dancing — the Casino, not the Prison (ADR-0074). A prisoner's clock runs
        // in the needs routine like any keeper's creature's; a hero's never runs (0x00477106, Q674).
        GameDatabase db = Db;
        const byte otherKeeper = Keeper + 1;
        WorldState world = Dk2TerrainFixture.Sellable(WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper, otherKeeper]));
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellA, otherKeeper);
        CreatureState hero = Prisoner(db, world, CellB);
        CreatureDef goblin = db.CreatureById(GoblinId);

        // A helping falls due five seconds in.
        int period = SimulationTiming.TicksFromSeconds(EatingRules.HungerRateSeconds(goblin));
        captive.LastAteTick = world.CurrentTick.Value - period + (5 * Second);
        captive.HungerNeed = 0;
        hero.LastAteTick = captive.LastAteTick;

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(EatingRules.HungerFill(db, goblin, captive.Level), captive.HungerNeed);
        Assert.Equal(0, hero.HungerNeed);

        // Ten seconds is as far as this can be taken: a Goblin's HungerRate is 180
        // game seconds and PrisonModifyCreatureHealthPerSecond turns a fresh one to bone
        // in 137, so no prisoner ever gets hungry IN a cell. The mechanic is still
        // reachable, because HungerNeed accumulates over a creature's whole life
        // and is paid off only by eating (EatingRules.Tick): a creature three
        // minutes into the map is already hungry when the imps take it.
        Assert.True(captive.Health > 0);
        Assert.Equal(CreatureActivity.Imprisoned, captive.Activity);
    }

    // ---- the hand ---------------------------------------------------------

    [Fact]
    public void TheHandCannotPickUpACreatureBleedingOutOnTheFloor()
    {
        // CONFIRMED by the owner, 2026-09-05, and it corrects ADR-0062: that
        // decision recorded the refusal as a narrowing of ours, invented to
        // excuse a missing mechanic. It is DK2's own rule. Its pick-up handler
        // refuses the state flag at bit 0x200000 and DK2's creature dump names
        // that bit CreatureDying (Q161).
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState mine = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        Down(new StateHookContext(world, db), mine);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, mine.Id)));

        Assert.False(mine.InHand);
        Assert.Empty(world.Player(Keeper).Hand);
        Assert.Contains(sink.Events, e => e.Kind == "pickup_refused");
    }

    [Fact]
    public void TheHandCannotPickUpACorpseEither()
    {
        // "only an imp can carry it to its grave".
        GameDatabase db = Db;
        WorldState world = World(db);
        CreatureState mine = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        Down(new StateHookContext(world, db), mine);
        CreatureDeathRules.BecomeCorpse(world, db, mine);
        Assert.True(CreatureDeathRules.IsCorpse(mine));

        GameSimulation sim = Simulation(db, world);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, mine.Id)));

        Assert.False(mine.InHand);
    }

    [Fact]
    public void TheHandMayLiftAPrisonerOutOfItsOwnPrison()
    {
        // The one ownership exception in the game: "a hand of evil can then
        // pick up that creature from prison".
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);

        GameSimulation sim = Simulation(db, world);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, captive.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command

        Assert.True(captive.InHand);
        Assert.Equal([HandItem.Of(captive)], world.Player(Keeper).Hand);

        // Lifting one out is not freeing one. It is still the keeper's prisoner
        // while it is in the hand, which is what lets the drop put it back.
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
    }

    [Fact]
    public void TheHandStillCannotTouchAnEnemyCreatureWalkingAround()
    {
        // The exception is exactly as wide as the prison. A rival's creature at
        // liberty is not the keeper's to pick up, prison or no prison.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState theirs = world.SpawnCreature(db, GoblinId, Rival, Floor);

        GameSimulation sim = Simulation(db, world);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, theirs.Id)));

        Assert.False(theirs.InHand);
    }

    /// <summary><b>A jailer can slap its own prisoner</b>, which the opposite of this test
    /// asserted until 2026-09-11 — on no evidence, having pinned whatever
    /// <c>CanSlap</c>'s owner test happened to do. The owner slapped a captive Monk to
    /// death and photographed the body (Q306).</summary>
    /// <remarks><b>And only the jailer.</b> "A keeper can't slap its own creature in
    /// someone else's dungeon" (owner) — so a captive answers to whoever holds it and
    /// not to the keeper it was taken from. Prison is the only place this simulation puts a
    /// creature inside another keeper's dungeon, so it is the whole of the rule that can be
    /// modelled; reach in general is not.</remarks>
    [Theory]
    [InlineData(Keeper, true)]
    [InlineData(Rival, false)]
    public void APrisonerIsSlappableByItsJailerAndByNobodyElse(byte slapper, bool lands)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);

        // Owned by Rival, held by Keeper: the two ends of the rule are different
        // players, so a test that passes for one has to fail for the other.
        CreatureState captive = Prisoner(db, world, CellB);
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);

        int health = captive.Health;
        GameSimulation sim = Simulation(db, world);
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(slapper, captive.Id)));

        Assert.Equal(lands, captive.Health < health);
    }

    /// <summary><b>And slapping one to death leaves a body, not a Skeleton</b> — lying
    /// on the prison's rim, outside the bars, where an imp can reach it. Observed
    /// 2026-09-11 (ADR-0140). The Skeleton belongs to the drain alone: this prisoner was
    /// already out of health when the drain came round.</summary>
    [Fact]
    public void APrisonerSlappedToDeathLeavesABodyOnTheRimAndNoSkeleton()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        RoomInstance prison = RoomIndex.Build(world, db)
            .Single(r => r.Definition.TypeId == RoomTypeId.Prison);

        captive.Health = 1;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, captive.Id)));
        Assert.True(captive.Health <= 0, "one slap was not enough to finish it");

        for (int i = 0; i < 2 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "prisoner_slain");
        Assert.DoesNotContain(sink.Events, e => e.Kind == "prisoner_perished");
        Assert.False(PrisonRules.IsImprisoned(captive));

        // Still a tile of the prison, and not one of the fenced ones.
        int body = (captive.Tile.Y * world.Width) + captive.Tile.X;
        Assert.Contains(body, prison.TileIndices);
        Assert.False(prison.IsInterior(body));
    }

    [Fact]
    public void DroppingAPrisonerBackOnAPrisonTilePutsItStraightBack()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);   // CellC is an interior tile only of the 5x5 (0x004E8DA0 takes no rim drop)
        CreatureState captive = Prisoner(db, world, CellA);
        captive.Health = 300;

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, captive.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, CellC)));
        sim.Tick();

        // Admission (0x004E2C70), and its tenth, is the imp's alone (Q726): the hand's drop keeps the health.
        Assert.Equal(300, captive.Health);
        Assert.False(captive.InHand);
        Assert.Equal(CreatureActivity.Imprisoned, captive.Activity);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        Assert.Equal(CellC, captive.Tile);
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_returned");
    }

    [Fact]
    public void DroppingAPrisonerAnywhereElseSetsItFree()
    {
        // "drop it around the dungeon" - and a creature dropped around the
        // dungeon is loose in it, which is the keeper's problem now.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, captive.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        sim.Tick();

        // Loose but lying stunned, still its jailer's to lift until 255 ends (0x004811E5, ADR-0616).
        Assert.Equal(255, captive.Dk2StateId);
        Assert.True(PrisonRules.IsImprisoned(captive));
        var status = new GameSimulation(db, world, 1, [new CreatureStatusSystem()]);
        while (captive.Dk2StateId == 255)
        {
            status.Tick();
        }

        Assert.False(PrisonRules.IsImprisoned(captive));
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.NotEqual(CreatureActivity.Imprisoned, captive.Activity);
        Assert.Contains(sink.Events,
            e => e.Kind == "prisoner_freed" && e.Detail.Contains("dropped_outside"));
    }

    [Fact]
    public void APrisonerWhoseCellIsSoldOutFromUnderItGoesFree()
    {
        // The manual's "losing a prison frees every enemy in it", and the same
        // rule covers selling part of one in use. Checked by asking where the
        // prisoner is standing rather than by hooking the sell path, so digging
        // the tile away or a rival claiming it works the same way.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick(InputFrame.Of(SellRoomCommand.At(Keeper, CellA)));
        for (int i = 0; i < 2 * Second; i++)
        {
            sim.Tick();
        }

        // The Prison's freed and tiles-changed slots kick it to 126, which finds no Prison and lets
        // it go (0x004E2C00, 0x004E2B30, ADR-0406).
        Assert.False(PrisonRules.IsImprisoned(captive));
        Assert.Contains(sink.Events,
            e => e.Kind == "room_evicted" && e.Detail.Contains("to=126"));
    }

    [Fact]
    public void AnOvercrowdedPrisonBreaksOutAndOnlyTheLastOnePutInStays()
    {
        // Fifty percent per extra creature, rolled once as each is put in, so the one that makes two
        // too many is a certainty. That one stays: its own 114 is written over its walk (0x00476F8B).
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);

        // All on the 3x3's one floor tile: the break (0x004E2E70) releases only the
        // floor, and sends each out through the door north of it, (5, 3) (ADR-0229).
        CreatureState first = Prisoner(db, world, CellB);
        CreatureState filler = Prisoner(db, world, CellB);

        // Only a keeper can do this. An imp refuses to deliver into a full
        // prison, so overcrowding is always somebody's own doing - which is
        // exactly what the manual calls it.
        CreatureState second = Prisoner(db, world, CellB);
        CreatureState last = world.SpawnCreature(db, GoblinId, Rival, CellB);

        Dk2TerrainFixture.SetKnownIdentities(world);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink, new PutInOnce(last, Keeper));
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        Assert.False(PrisonRules.IsImprisoned(first));
        Assert.False(PrisonRules.IsImprisoned(filler));
        Assert.False(PrisonRules.IsImprisoned(second));
        Assert.True(PrisonRules.IsImprisoned(last));
        Assert.True(PrisonRules.IsPrisonInmate(last));
        // The break is rolled once and never again while the Prison stays as it is.
        Assert.Equal(4, sink.Events.Count(e => e.Kind == "prisoner_released"));
        Assert.Single(sink.Events, e => e.Kind == "jail_break");
        Assert.Equal(3, sink.Events.Count(e => e.Kind == "prisoner_freed"));
        Assert.All(sink.Events.Where(e => e.Kind == "prisoner_freed"), e => Assert.Contains("at=(5,3) reason=walked_out", e.Detail));
    }

    [Fact]
    public void APrisonThatIsMerelyFullDoesNotBreakOut()
    {
        // Full is not overcrowded. A prison at exactly its capacity holds.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState first = Prisoner(db, world, CellA);
        CreatureState second = Prisoner(db, world, CellB);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 30 * Second; i++)
        {
            sim.Tick();
        }

        Assert.True(PrisonRules.IsImprisoned(first));
        Assert.True(PrisonRules.IsImprisoned(second));
    }

    // ---- bookkeeping ------------------------------------------------------

    [Fact]
    public void APrisonerSurvivesASnapshot()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 3 * Second; i++)
        {
            sim.Tick();
        }

        byte[] bytes = WorldSnapshot.ToBytes(sim);
        GameSimulation restored = WorldSnapshot.FromBytes(
            bytes, db, SimulationSystems.Default());

        Assert.Equal(sim.StateHash(), restored.StateHash());

        CreatureState? back = restored.World.CreatureById(captive.Id);
        Assert.NotNull(back);
        Assert.Equal(Keeper, back!.PrisonOwnerPlayerId);
        Assert.Equal(CreatureActivity.Imprisoned, back.Activity);
    }

    /// <summary><b>A neutral creature in an unclaimed prison does not wither</b>, which is
    /// how a campaign parks one for a keeper to find (Q308). DK2 gates the drain on a
    /// relationship rather than a flag: the room's owner against the creature's own, with
    /// the neutral player exempt when both are it.</summary>
    /// <remarks>Unreachable from a shipped level today — nothing here imprisons a
    /// creature the map placed — so this asserts the rule directly rather than through
    /// a run that could not produce one.</remarks>
    [Theory]
    [InlineData(PlayerIds.Neutral, PlayerIds.Neutral, false)]
    [InlineData(PlayerIds.Neutral, Keeper, true)]
    [InlineData(Rival, PlayerIds.Neutral, true)]
    [InlineData(Rival, Keeper, true)]
    public void OnlyANeutralCreatureInANeutralCellIsSpared(
        byte owner, byte jailer, bool withers)
    {
        var creature = new CreatureState
        {
            OwnerPlayerId = owner, PrisonOwnerPlayerId = jailer,
        };

        Assert.Equal(withers, PrisonRules.Withers(creature));
    }

    /// <summary><b>The confinement is the prisoner's, not the prison's.</b> "Creatures that
    /// are not imprisoned can walk over the rim tiles freely, no restrictions" (owner,
    /// 2026-09-11) — so a prison is not an obstacle to anybody else, and the interior
    /// rule ADR-0139 added must not leak out of <see cref="PrisonerSystem"/>.</summary>
    /// <remarks>Written because the natural next edit after ADR-0139 is to generalise the
    /// rim into a barrier, and nothing else would fail if somebody did.</remarks>
    [Fact]
    public void APrisonIsNoObstacleToACreatureThatIsNotAPrisoner()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        RoomInstance prison = RoomIndex.Build(world, db)
            .Single(r => r.Definition.TypeId == RoomTypeId.Prison);

        // Every tile of it, rim and fenced alike, is ground a walker may stand on.
        var grid = new WorldPathGrid(db, world, db.CreatureById(GoblinId));
        foreach (int tileIndex in prison.TileIndices)
        {
            Assert.True(grid.IsWalkable(tileIndex % world.Width, tileIndex / world.Width));
        }

        // And a free creature standing on one is nobody's prisoner and stays put
        // where a captive would be shuffled about its cell.
        CreatureState free = world.SpawnCreature(db, GoblinId, Keeper, CellA);
        Assert.False(PrisonRules.IsImprisoned(free));

        TilePos start = free.Tile;
        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 5 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(start, free.Tile);
    }

    /// <summary><b>The Skeleton ceiling is per keeper and over that keeper's prisons</b>,
    /// and the tally counts Skeletons the keeper owns anywhere — verified from
    /// `FUN_004E30F0`, which walks the owner's room list adding each prison's capacity and
    /// then the owner's creature list counting the type (Q307, ADR-0143).</summary>
    [Fact]
    public void TheSkeletonCeilingSumsTheKeepersPrisonsAndCountsItsSkeletonsAnywhere()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);

        // One 5x5 prison: nine fenced tiles plus one.
        Assert.Equal(10, PrisonRules.SkeletonCap(world, db, Keeper));

        // A second prison raises the ceiling for both, because the sum is the keeper's.
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 9; x <= 11; x++)
            {
                Paint(db, world, RoomTypeId.Prison, new TilePos(x, y));
            }
        }

        Assert.Equal(12, PrisonRules.SkeletonCap(world, db, Keeper));

        // And a rival's prison is nobody else's ceiling.
        Assert.Equal(0, PrisonRules.SkeletonCap(world, db, Rival));

        // The tally is the keeper's own creatures of that type, wherever they stand:
        // this one is outside every prison and still counts.
        byte skeleton = db.Room(RoomTypeId.Prison).CreatedCreatureId;
        Assert.Equal(0, PrisonRules.SkeletonCount(world, Keeper, skeleton));
        world.SpawnCreature(db, skeleton, Keeper, Floor);
        world.SpawnCreature(db, skeleton, Rival, Floor);
        Assert.Equal(1, PrisonRules.SkeletonCount(world, Keeper, skeleton));
    }

    // ---- wandering the cell (Q172, ADR-0073) ------------------------------

    /// <summary>
    /// <b>A prisoner moves</b>, which it did not before ADR-0073. The mover
    /// used to refuse to walk one at all, and that refusal was written down as
    /// a stated narrowing against this very question.
    /// </summary>
    [Fact]
    public void APrisonerShufflesAboutItsCell()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);

        TilePos start = captive.Tile;
        GameSimulation sim = Simulation(db, world);

        bool moved = false;
        for (int i = 0; i < 5 * Second && !moved; i++)
        {
            sim.Tick();
            moved = captive.Tile != start;
        }

        Assert.True(moved, "a prisoner stood still for five game seconds");
    }

    /// <summary>
    /// <b>And never leaves.</b> The guarantee is not a rule in the mover — it
    /// is that a tile outside the cell is never offered as a candidate, because
    /// the original's scan tests each one against the room instance the
    /// creature is standing in. Run long enough that a random walk would have
    /// escaped a 3x3 many times over if anything let it.
    /// </summary>
    [Fact]
    public void APrisonerNeverWandersOutOfItsCell()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);

        GameSimulation sim = Simulation(db, world);
        var visited = new HashSet<TilePos>();

        // Eighty seconds is nearly the whole of a Goblin's clock, so this also
        // says it wanders right up until the moment it does not.
        for (int i = 0; i < 80 * Second; i++)
        {
            sim.Tick();
            if (world.CreatureById(captive.Id) is null)
            {
                break;
            }

            visited.Add(captive.Tile);
            Assert.InRange(captive.Tile.X, 4, 6);
            Assert.InRange(captive.Tile.Y, 3, 5);
        }

        // It should have got about, not jittered between two tiles.
        Assert.True(visited.Count >= 4,
            $"a prisoner only ever stood on {visited.Count} tiles of nine");
    }

    /// <summary>
    /// <b>The scan order is the original's, and it is not cosmetic.</b> DK2
    /// draws a starting index and then walks its table of offset pairs
    /// forwards, wrapping — north, east, south, west, as stored at
    /// <c>0x006BC350</c>. So the direction a prisoner takes when its first
    /// choice is a wall is decided by that order, and getting it backwards
    /// would be invisible except in the walk it produces.
    ///
    /// <para>The prisoner stands in the cell's north-west corner (4,3): north
    /// and west are outside the room, so a start of 0 (north) has to wrap all
    /// the way to east, and a start of 3 (west) wraps to north, then east.</para>
    /// </summary>
    [Theory]
    [InlineData(0, 5, 3)]  // north is outside -> east
    [InlineData(1, 5, 3)]  // east
    [InlineData(2, 4, 4)]  // south
    [InlineData(3, 5, 3)]  // west is outside -> wraps past north -> east
    public void ThePrisonersStepFollowsDk2sOwnDirectionOrder(int start, int x, int y)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, new TilePos(4, 3));

        Assert.Equal($"to=({x},{y})", StepFrom(db, world, captive, start));
    }

    /// <summary>One turn of 115 whose only draw picks <paramref name="start"/>: where it sets out to, or null.</summary>
    private static string? StepFrom(GameDatabase db, WorldState world, CreatureState captive, int start)
    {
        ulong seed = 1;
        while (new SimRandom(seed).NextInt(4) != start)
        {
            seed++;
        }

        StatePlacement.Place(captive, PrisonRules.DecidingState);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed, [new PrisonerSystem()]);
        sim.ObserveWith(sink);
        sim.Tick();
        Assert.Equal(PrisonRules.InTheCellState, captive.Dk2StateId);
        return sink.Events.Where(e => e.Kind == "prisoner_stepped").Select(e => e.Detail.Split(' ')[^1]).SingleOrDefault();
    }

    /// <summary><b>A prisoner never steps onto the rim.</b> A prison's fence begins at
    /// the inner ring, so its outermost tiles are outside the cell however much they are
    /// part of the room (owner, 2026-09-11, Q306). Before this the mover offered any tile
    /// of the room and a prisoner could shuffle out through the bars.</summary>
    [Fact]
    public void APrisonerNeverStandsOnTheUnfencedRim()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);

        RoomInstance prison = RoomIndex.Build(world, db)
            .Single(r => r.Definition.TypeId == RoomTypeId.Prison);
        Assert.Equal(25, prison.TileCount);
        Assert.Equal(9, prison.InteriorTileCount);

        GameSimulation sim = Simulation(db, world);
        var visited = new HashSet<TilePos>();

        for (int i = 0; i < 60 * Second; i++)
        {
            sim.Tick();
            if (world.CreatureById(captive.Id) is null)
            {
                break;
            }

            visited.Add(captive.Tile);
            Assert.True(
                prison.IsInterior((captive.Tile.Y * world.Width) + captive.Tile.X),
                $"a prisoner reached the rim at ({captive.Tile.X},{captive.Tile.Y})");
        }

        // Non-vacuous: it has to have got about the nine, not stood on one.
        Assert.True(visited.Count >= 4,
            $"a prisoner only ever stood on {visited.Count} tiles of nine");
    }

    /// <summary><b>And on DK2's smallest prison it cannot move at all.</b> Derived first
    /// from two owner observations that had never met — a 3x3 holds two, and a prisoner
    /// stays inside the fence — then <b>observed</b>: on a 3x3 the bars enclose a single
    /// tile of floor, the rim around it rendering as the stone band (owner, 2026-09-11).
    /// Kept because nothing else would notice if the confinement stopped holding.</summary>
    [Fact]
    public void OnAMinimumPrisonTheFencedAreaIsOneTileAndNobodyMoves()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);

        for (int start = 0; start < 4; start++)
        {
            Assert.Null(StepFrom(db, world, captive, start));
        }
    }

    /// <summary>
    /// A prisoner with nowhere to go stands still rather than walking out.
    /// There is no such prison in DK2 — a room this small is not a prison at
    /// all (Q166) — but the scan returning nothing is a case the original
    /// handles and so does this.
    /// </summary>
    [Fact]
    public void APrisonerWithNoNeighbouringCellTileStandsStill()
    {
        GameDatabase db = Db;
        WorldState world = World(db);

        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 8; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        var only = new TilePos(4, 4);
        Paint(db, world, RoomTypeId.Prison, only);

        CreatureState captive = world.SpawnCreature(db, GoblinId, Rival, only);
        captive.PrisonOwnerPlayerId = Keeper;
        StatePlacement.As(captive, CreatureActivity.Imprisoned);

        for (int start = 0; start < 4; start++)
        {
            Assert.Null(StepFrom(db, world, captive, start));
        }
    }

    /// <summary>
    /// <b>Wandering does not buy a prisoner time.</b> The clock is
    /// PrisonSystem's and runs on the second whatever the creature is doing, so
    /// a Goblin that spends its whole sentence walking still turns to bone at
    /// eighty-three seconds. Worth pinning because the two systems now touch
    /// the same creature on the same tick.
    /// </summary>
    [Fact]
    public void AWanderingPrisonerKeepsTheSameClock()
    {
        // Its steps are walks between two captive states, so the hook keeps running and its
        // countdown is never reseeded: the same 345 turns as a prisoner standing still. The
        // 5x5, so it has somewhere to step.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        int captiveId = captive.Id;

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 548; i++)
        {
            sim.Tick();
        }

        Assert.NotNull(world.CreatureById(captiveId));
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_stepped");

        sim.Tick();
        Assert.Null(world.CreatureById(captiveId));
    }

    // ---- the bird (ADR-0074, Q195) ----------------------------------------

    /// <summary>
    /// Makes a prisoner that arrives already hungry, which is the ordinary case
    /// and not a contrivance: <c>HungerNeed</c> accumulates over a creature's
    /// whole life and is paid off only by eating, so anything the imps drag in
    /// after three minutes on the map is hungry before it lands. It has to be
    /// set up rather than waited for, because a Goblin's HungerRate is 180 game
    /// seconds and a cell turns it to bone in 83.
    /// </summary>
    private static CreatureState HungryPrisoner(
        GameDatabase db, WorldState world, TilePos cell)
    {
        CreatureState captive = Prisoner(db, world, cell);
        return captive.Hungry(EatingRules.HungerFill(db, db.CreatureById(GoblinId), captive.Level));
    }

    private static ObjectState Chicken(GameDatabase db, WorldState world, TilePos at)
    {
        return world.SpawnObject(
            db, HatcheryRules.ChickenObjectId, Keeper, (at.Y * world.Width) + at.X);
    }

    /// <summary>Prison process 3 (<c>0x0049F550</c>): a chicken landed in the cage sends every captive to 117, hungry or
    /// not (<c>0x004E3230</c>), then walks to the middle of a tile of the room and reacts; on the rim it does neither.</summary>
    [Theory]
    [InlineData(5, 4, true)]
    [InlineData(3, 2, false)]
    public void AChickenInTheCageCallsEveryCaptiveHungryOrNot(int x, int y, bool called)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellA), fetching = Prisoner(db, world, CellC);
        fetching.TargetObjectId = 1234;
        Assert.False(EatingRules.IsHungry(db, db.CreatureById(GoblinId), captive));
        ObjectState bird = Chicken(db, world, new TilePos(x, y));
        bird.ProcessState = (byte)ChickenProcess.Prison;

        new GameSimulation(db, world, 42, [new ObjectMovementSystem()]).Tick();

        Assert.Equal(called, captive.Dk2StateId == PrisonRules.SeekingFoodState);
        Assert.Equal(called, fetching.Dk2StateId == PrisonRules.SeekingFoodState);
        Assert.Equal(called ? EatingRules.NoChicken : 1234, fetching.TargetObjectId);
        Assert.Equal(called ? ChickenProcess.Moving : ChickenProcess.None, (ChickenProcess)bird.ProcessState);
        if (called)
        {
            Assert.Equal((0x800, 0x800), (bird.MoveDestinationX & 0xFFF, bird.MoveDestinationY & 0xFFF));
            Assert.Equal(RoomTypeId.Prison, RoomIndex.RoomAt(world, db,
                world.TileIndex(new TilePos(bird.MoveDestinationX >> 12, bird.MoveDestinationY >> 12)))?.Definition.TypeId);
        }
    }

    [Fact]
    public void APrisonerThatIsNotHungryEatsAChickenDroppedInTheCage()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);
        ObjectState bird = Chicken(db, world, CellC);
        bird.ProcessState = (byte)ChickenProcess.Prison;
        GameSimulation sim = Simulation(db, world, last: new ObjectMovementSystem());

        sim.Run(20 * Second);

        Assert.Null(world.ObjectById(bird.Id));
        Assert.True(captive.PrisonOwnerPlayerId == Keeper);
    }

    [Fact]
    public void AHungryPrisonerWalksToAChickenAndEatsIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        ObjectState bird = Chicken(db, world, CellC);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        // The bird is gone, the hunger is paid off, and the Goblin is
        // HpFromChicken better for it — capped at the missing health, and a captive
        // starts at 390 of 1500 (ADR-0628) so there is room for all. The gain is
        // read off the meal and not off the clock, because the prison keeps
        // draining: eating buys health, it does not pause the countdown (ADR-0064).
        Assert.Null(world.ObjectById(bird.Id));
        Assert.Equal(0, captive.HungerNeed);
        Assert.Contains(sink.Events, e =>
            e.Kind == "prisoner_ate"
            && e.Detail.Contains("gained=" + db.CreatureById(GoblinId).HpFromChicken));

        // It walked to the bird rather than eating from where it stood - read
        // off the meal again, because a fed prisoner goes straight back to
        // shuffling and will not be standing there when the run ends.
        Assert.Contains(sink.Events, e =>
            e.Kind == "prisoner_ate" && e.Detail.Contains("at=(6,5)"));
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_food_chosen");

        // And it is still a prisoner in a prison state throughout: 117, 118 and
        // 119 carry the same label, group tag and category as 114, 115 and 116.
        Assert.Equal(CreatureActivity.Imprisoned, captive.Activity);
        Assert.True(PrisonRules.IsImprisoned(captive));
        Assert.InRange(captive.Tile.X, 4, 6);
        Assert.InRange(captive.Tile.Y, 3, 5);
    }

    [Fact]
    public void OneBirdPaysOffTheWholeOfHungerFillInACell()
    {
        // The prison's own number, written down two sittings before anything
        // could call it: DK2's state 118 passes the level-scaled HungerFill to
        // the routine its hatchery state passes a literal 1 to. A prisoner that
        // has gone four helpings without eating is filled by one chicken.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureDef goblin = db.CreatureById(GoblinId);
        int fill = EatingRules.HungerFill(db, goblin, 1);

        CreatureState captive = Prisoner(db, world, CellA);
        captive.HungerNeed = 4 * fill;
        Chicken(db, world, CellA);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 30 * Second && captive.HungerNeed == 4 * fill; i++)
        {
            sim.Tick();
        }

        Assert.Equal(3 * fill, captive.HungerNeed);
    }

    [Fact]
    public void ARaceForOneChickenAndOnlyOnePrisonerEats()
    {
        // The owner watched exactly this (Q172): "they rush toward that chicken,
        // the first one to reach it eats it". Nothing reserves the bird in the
        // original and nothing reserves it here - the loser arrives, finds its
        // tile empty, and goes back to looking.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState near = HungryPrisoner(db, world, CellB);
        CreatureState far = HungryPrisoner(db, world, CellA);
        ObjectState bird = Chicken(db, world, CellC);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Null(world.ObjectById(bird.Id));

        // Exactly one meal was served.
        Assert.Single(sink.Events, e => e.Kind == "prisoner_ate");

        // And it was the nearer of the two: (5,4) is one step from (6,5), (4,3)
        // is two. Straight-line squared distance, which is the original's
        // ranking and not a path length.
        Assert.Equal(0, near.HungerNeed);
        Assert.True(far.HungerNeed > 0);

        // The loser noticed, rather than standing over an empty tile for ever.
        Assert.Contains(sink.Events, e =>
            e.Kind == "prisoner_food_lost" && e.Detail.Contains("creature=" + far.Id));
    }

    [Fact]
    public void AHungryPrisonerWithNothingToEatGrowsAngry()
    {
        // AngerNoFood is 100 for a Goblin and what lands is 25. The creature
        // loader divides every angerNo* field by DK2's four ticks a game second
        // as it loads it, so what the engine holds is anger per TICK - and the
        // prison adds one of those per failed search rather than one per tick.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);

        Assert.Equal(25, PrisonRules.AngerPerFailedFoodSearch(db.CreatureById(GoblinId)));
        Assert.True(captive.Anger.IsCalm);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 20 * Second; i++)
        {
            sim.Tick();
        }

        // Only 115 asks, which 116's roll sends it to, and not twice in a game second: 25 each time.
        long[] asked = [.. sink.Events.Where(e => e.Kind == "prisoner_no_food").Select(e => e.Tick.Value)];
        Assert.InRange(asked.Length, 2, 19);
        Assert.All(asked.Zip(asked.Skip(1)), pair => Assert.True(pair.Second - pair.First >= EatingRules.RetryTicks));
        Assert.Equal(asked.Length * 25, captive.Anger.Hunger);
    }

    [Fact]
    public void AChickenOutsideTheCellIsNotFood()
    {
        // The containment ADR-0073 found in the wander applies to the search as
        // well, and for the same reason: the original walks the room's own tile
        // chain, so a tile outside the room is never a candidate in the first
        // place. A bird on the corridor is not a bird a prisoner can see.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        ObjectState bird = Chicken(db, world, Floor);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        Assert.NotNull(world.ObjectById(bird.Id));
        Assert.True(captive.HungerNeed > 0);
        Assert.InRange(captive.Tile.X, 4, 6);
        Assert.InRange(captive.Tile.Y, 3, 5);
    }

    [Fact]
    public void APrisonerOnItsWayToAChickenDoesNotAlsoShuffle()
    {
        // The original asks about hunger FIRST and wanders only when the answer
        // is no - one handler, in that order - so the walk to the bird is never
        // interrupted by a random sideways step.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        HungryPrisoner(db, world, CellA);
        Chicken(db, world, CellC);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        List<SimEvent> events = [.. sink.Events];
        int chosen = events.FindIndex(e => e.Kind == "prisoner_food_chosen");
        int ate = events.FindIndex(e => e.Kind == "prisoner_ate");
        Assert.True(chosen >= 0 && ate > chosen);

        Assert.DoesNotContain(
            events.GetRange(chosen, ate - chosen),
            e => e.Kind == "prisoner_stepped");
    }

    [Fact]
    public void AFedPrisonerStillWithersAndStillTurnsToBone()
    {
        // A chicken buys time and nothing else. The prison's drain is untouched
        // by eating, so the extra health is extra seconds and then the same
        // Skeleton (ADR-0064, ADR-0071).
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        Chicken(db, world, CellA);
        int captiveId = captive.Id;

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 5 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(0, captive.HungerNeed);

        for (int i = 0; i < 400 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Null(world.CreatureById(captiveId));
        Assert.Contains(world.Creatures, c =>
            c.CreatureTypeId == SkeletonId && c.OwnerPlayerId == Keeper);
    }
    [Fact]
    public void AKeeperStocksACellAndThePrisonersRaceForIt()
    {
        // The whole mechanic end to end: ADR-0074 gives a prisoner the hunger, the
        // hunt and the meal, ADR-0075 gives the keeper a way to put a bird within
        // reach. CONFIRMED by the owner at both ends — "I can pick up a chicken
        // and drop it in the prison" and "they rush toward that chicken, the first
        // one to reach it eats it".
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState near = HungryPrisoner(db, world, CellB);
        CreatureState far = HungryPrisoner(db, world, CellA);

        // A bird on the keeper's floor outside the cell, where no prisoner can
        // see it: the prison search walks the room's own tiles only.
        ObjectState bird = Chicken(db, world, Floor);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 3 * Second; i++)
        {
            sim.Tick();
        }

        Assert.True(near.HungerNeed > 0);
        Assert.NotNull(world.ObjectById(bird.Id));

        // The keeper lifts it and puts it down in the far corner of the cell.
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, bird.Id)));
        Assert.True(bird.InHand);

        sim.Tick(InputFrame.Of(new DropCommand(Keeper, CellC)));
        Assert.False(bird.InHand);
        Assert.Equal((CellC.Y * world.Width) + CellC.X, bird.TileIndex);

        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        // One bird, two hungry prisoners, one meal - and it went to the nearer.
        Assert.Null(world.ObjectById(bird.Id));
        Assert.Single(sink.Events, e => e.Kind == "prisoner_ate");
        Assert.Equal(0, near.HungerNeed);
        Assert.True(far.HungerNeed > 0);
    }

    // ---- the captive's own states (ADR-0191) --------------------------------

    private const int Walk = 6;   // the point walk

    [Fact]
    public void AnAdmittedCaptiveIsInOneFifteenAndItWalksEachStepInOneSixteenNotInSix()
    {
        // 44 puts the captive in 114, and 114 moves it to 115 on an interior slab. From
        // 115 a step starts a walk in 6 resuming in 116, then sets 116 at once: it walks in
        // 116 with resume 116 and saved 115, as DK2's world log shows (Q422).
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        Assert.Equal(PrisonRules.AdmittedState, captive.Dk2StateId);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick();
        Assert.Equal(PrisonRules.DecidingState, captive.Dk2StateId);
        List<(int State, int Saved, int Resume)> seen = ImpStateTrace.Seen(sim, captive, 20 * Second);

        Assert.Contains((PrisonRules.InTheCellState, PrisonRules.DecidingState, PrisonRules.InTheCellState), seen);
        Assert.True(sink.Events.Count(e => e.Kind == "prisoner_stepped" && e.Detail.Contains($"creature={captive.Id} ")) >= 2);

        // No turn ends in the walk: 115 leaves it for 116 in the same call.
        Assert.All(seen, s => Assert.True(
            s.State is PrisonRules.DecidingState or PrisonRules.InTheCellState));
        Assert.All(seen.Where(s => s.State == PrisonRules.InTheCellState && s.Resume != CreatureStateMachine.Idle),
            s => Assert.Equal(PrisonRules.DecidingState, s.Saved));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void AHungryCaptiveEatsThroughOneSeventeenOneEighteenAndOneNineteen()
    {
        // 115 finds it hungry and moves to 117, which walks in 6 to the bird resuming in
        // 118; 118 eats and, filled, sets 119, which waits out the meal and sets 117 on a
        // later turn (0x00473750 re-read 2026-09-30).
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        Chicken(db, world, CellC);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        List<(int State, int Saved, int Resume)> seen = ImpStateTrace.Seen(sim, captive, 10 * Second,
            () => sink.Events.Any(e => e.Kind == "prisoner_ate"));

        Assert.Contains((Walk, PrisonRules.SeekingFoodState, PrisonRules.EatingState), seen);
        Assert.Equal(0, captive.HungerNeed);
        Assert.Equal(PrisonRules.AfterEatingState, captive.Dk2StateId);

        sim.Tick();
        Assert.Equal(PrisonRules.SeekingFoodState, captive.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Theory]
    [InlineData(13, 4)]
    [InlineData(8, 4)]
    [InlineData(0, 1)]
    public void AFilledPrisonerWaitsForTheMealClipThenSearchesAgain(int slot, int holdTicks)
    {
        GameDatabase basis = Db;
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (slot != 0)
        {
            slots[slot] = new CreatureAnimationTiming
            { ResourceType = 6, FrameCount = 8, FramesPerSecond = 8 };
        }

        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == GoblinId ? c with { ArtSlots = slots } : c),
            basis.Variables, objects: basis.Objects.Values);
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        ObjectState bird = Chicken(db, world, CellA);
        StatePlacement.Place(captive, PrisonRules.EatingState);
        GameSimulation simulation = Simulation(db, world);
        simulation.Tick();
        Assert.Null(world.ObjectById(bird.Id));
        Assert.Equal(PrisonRules.AfterEatingState, captive.Dk2StateId);
        for (int tick = 1; tick < holdTicks; tick++)
        {
            simulation.Tick();
            Assert.Equal(PrisonRules.AfterEatingState, captive.Dk2StateId);
        }
        simulation.Tick();
        Assert.Equal(PrisonRules.SeekingFoodState, captive.Dk2StateId);
        Assert.False(CreatureCurrentAction.IsRunning(captive, world.CurrentTick));
    }

    [Fact]
    public void EatingWipesAPrisonersHungerGrievance()
    {
        // 118 calls 0x00486F80(1) on the food before it eats: bucket 1 goes to zero.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        captive.Anger.Hunger = 5000;
        Chicken(db, world, CellC);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 10 * Second && !sink.Events.Any(e => e.Kind == "prisoner_ate"); i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "prisoner_ate");
        Assert.Equal(0, captive.Anger.Hunger);
    }

    [Fact]
    public void AStillHungryCaptiveGoesStraightBackToOneSeventeenAndSearchesWithoutTheHungerTest()
    {
        // Owing one helping more than a bird pays: after the meal 0x00477AD0 returns the
        // need still owed, so 118 goes back to 117, and 117 searches on the next turn with
        // no hunger threshold and no retry wait. With no second bird it finds none and
        // drops to 116 with the no-food anger. Ours used to pass 119 to 115, whose hunger
        // test (need >= HungerFill) then kept it from searching at all.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        captive.HungerNeed += 1;
        Chicken(db, world, CellC);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 10 * Second && !sink.Events.Any(e => e.Kind == "prisoner_ate"); i++)
        {
            sim.Tick();
        }

        Assert.Equal(1, captive.HungerNeed);
        Assert.Equal(PrisonRules.SeekingFoodState, captive.Dk2StateId);

        sim.Tick();
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_no_food" && e.Detail.Contains($"creature={captive.Id} "));
        Assert.Equal(PrisonRules.InTheCellState, captive.Dk2StateId);
    }

    [Fact]
    public void ACaptiveWhoseBirdIsGoneGoesBackToOneSeventeenNotOneFifteen()
    {
        // 118 with nothing edible underfoot sets 117, not 115; 117 then looks again.
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);
        ObjectState bird = Chicken(db, world, CellC);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 5 * Second && !sink.Events.Any(e => e.Kind == "prisoner_food_chosen"); i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "prisoner_food_chosen");

        world.RemoveObject(bird.Id);
        for (int i = 0; i < 15 * Second && !sink.Events.Any(e => e.Kind == "prisoner_food_lost"); i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "prisoner_food_lost");
        Assert.Equal(PrisonRules.SeekingFoodState, captive.Dk2StateId);

        sim.Tick();
        Assert.Equal(PrisonRules.InTheCellState, captive.Dk2StateId);
    }

    [Fact]
    public void AHungryCaptiveWithNoBirdInItsCellGoesFromOneSeventeenToOneSixteen()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = HungryPrisoner(db, world, CellA);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        List<(int State, int Saved, int Resume)> seen = ImpStateTrace.Seen(sim, captive, 5 * Second,
            () => sink.Events.Any(e => e.Kind == "prisoner_no_food"));

        Assert.Equal(PrisonRules.InTheCellState, captive.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    /// <summary>A captive dropped outside a cell goes free and lands stunned like any drop (76 tests no
    /// prison field; owner, 2026-11-01, ADR-0616); one the Prison lets go itself is idle at once.</summary>
    public void ADroppedCaptiveIsBackInItsOwnStates_AFreedOneLandsStunned_AndAReleasedOneIsIdle()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);   // CellC is an interior tile only of the 5x5 (0x004E8DA0 takes no rim drop)
        CreatureState captive = Prisoner(db, world, CellA);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, captive.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, CellC)));
        sim.Tick();
        Assert.Equal(CreatureStateCategory.Prison, CreatureStateMachine.UpdatingCategory(captive));

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, captive.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        sim.Tick();
        Assert.Equal(255, captive.Dk2StateId);
        Assert.True(PrisonRules.IsImprisoned(captive));   // until 255 ends (0x004811E5)
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");

        // And letting one go makes it idle there and then, whatever runs next.
        CreatureState other = Prisoner(db, world, CellA);
        PrisonRules.Release(new StateHookContext(world, db), other);
        Assert.Equal(CreatureStateMachine.Idle, other.Dk2StateId);
    }

    [Fact]
    public void ACaptiveOutOfThePrisonStatesTakesNoDrain()
    {
        // The drain is the Prison category's update hook (ADR-0191): it reads the state, and a
        // prisoner (still the keeper's) that holds state 1 is not in the category.
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellA);
        StatePlacement.Place(captive, CreatureStateMachine.Idle);

        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 10 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(390, captive.Health);
    }

    // ---- the Angry flourish (Q188) ------------------------------------------

    private const byte FlourishingId = 12;

    /// <summary>A Goblin with a Firefly's Angry animation: type 6, file flag bit 0 clear, 34 frames at 30.</summary>
    private static GameDatabase FlourishDb()
    {
        return Dk2TerrainFixture.Database(
        Dk2TerrainFixture.Database().CreatureById(GoblinId) with
        {
            CreatureId = FlourishingId,
            Name = "Flourisher",
            AngryArtType = 6,
            AngryFrames = 34,
            AngryFramesPerSecond = 30,
        });
    }

    /// <summary>State 116 sees an Angry type of 1..8 and nothing else: the file's bit 0 does not decide it,
    /// since <c>0x00504D80</c> sets the runtime bit from the type (Q188).</summary>
    [Theory]
    [InlineData(0, 0u, false)]
    [InlineData(0, 1u, false)]
    [InlineData(1, 0u, true)]
    [InlineData(6, 0u, true)]
    [InlineData(8, 0u, true)]
    [InlineData(9, 0u, false)]
    public void TheFlourishFollowsTheAngryTypeNotTheFileBitQ188(byte type, uint flags, bool expected)
    {
        CreatureDef def = Dk2TerrainFixture.Database().CreatureById(GoblinId) with { AngryArtType = type, AngryArtFlags = flags };
        Assert.Equal(expected, PrisonRules.HasAngryFlourish(def));
    }

    /// <summary>Action 41 plays the Angry animation rand(3) + 2 + 1 times, at its frames and rate,
    /// rounded up as action 49's Entrance is (0x00496A30, 0x00496AA0).</summary>
    [Theory]
    [InlineData(2, 14)]
    [InlineData(3, 19)]
    [InlineData(4, 23)]
    public void TheFlourishPlaysTheAngryAnimationOneMoreTimeThanItsVariant(int variant, int ticks)
    {
        CreatureDef flourisher = FlourishDb().CreatureById(FlourishingId);
        Assert.Equal(ticks, PrisonRules.FlourishTicks(flourisher, variant));
        Assert.Equal(0, PrisonRules.FlourishTicks(Db.CreatureById(GoblinId), variant));
    }

    /// <summary>Notes the hundred that state 116 is about to draw.</summary>
    private sealed class NextHundred : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "NextHundred";
            }
        }

        public int Roll { get; private set; }

        public void Execute(SimulationContext context)
        {
            Roll = SimRandom.Restore(context.Rng.SaveState()).NextInt(100);
        }
    }

    /// <summary>State 116's two limits, every roll: below 10 (<c>0x004734E4</c>) the flourish for a creature with an Angry
    /// clip, below 20 (<c>0x00473523</c>) 115, from 20 it stays; without the clip 115 from 0.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryRollOfAHundredInTheCellFlourishesDecidesOrStays(bool angryClip)
    {
        GameDatabase db = FlourishDb();
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = world.SpawnCreature(db, angryClip ? FlourishingId : GoblinId, Rival, CellB);
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, (CellB.Y * world.Width) + CellB.X));
        var next = new NextHundred();
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, [next, new PrisonerSystem()]);
        sim.ObserveWith(sink);

        var seen = new HashSet<int>();
        for (int i = 0; i < 3000 && seen.Count < 100; i++)
        {
            captive.ActionUntilTick = 0;
            captive.Health = 1000;
            StatePlacement.Place(captive, PrisonRules.InTheCellState);
            int events = sink.Events.Count;
            sim.Tick();

            seen.Add(next.Roll);
            bool flourishes = angryClip && next.Roll < 10;
            Assert.Equal(flourishes, sink.Events.Skip(events).Any(e => e.Kind == "prisoner_flourish"));
            Assert.Equal(next.Roll < 20 && !flourishes ? PrisonRules.DecidingState : PrisonRules.InTheCellState, captive.Dk2StateId);
        }

        Assert.Equal(100, seen.Count);
    }

    /// <summary>State 116 with HasArt(9): rolls 0..9 start action 41 and the prisoner stands until it
    /// ends; only 10..19 step (0x004734E4). The length is HYPOTHESIS, read from the cycle count.</summary>
    [Fact]
    public void APrisonerWithTheAngryFlagFlourishesAndPicksNoStepWhileItRuns()
    {
        GameDatabase db = FlourishDb();
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = world.SpawnCreature(db, FlourishingId, Rival, CellB);
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, (CellB.Y * world.Width) + CellB.X));

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        int flourishes = 0;
        for (int i = 0; i < 60 * Second && world.CreatureById(captive.Id) is not null; i++)
        {
            bool holding = world.CurrentTick.Value < captive.ActionUntilTick;
            int seen = sink.Events.Count;
            sim.Tick();
            if (holding)
            {
                Assert.DoesNotContain(sink.Events.Skip(seen), e => e.Kind == "prisoner_stepped");
            }
            flourishes = sink.Events.Count(e => e.Kind == "prisoner_flourish");
        }

        Assert.True(flourishes > 0, "a flagged prisoner never flourished in a minute");
    }

    /// <summary>Action 41's begin asks its record's <c>0xD0</c> in the prisoner's own category, with its handle,
    /// at its position, once per flourish and on the flourish's tick (0x00496A30, 0x004968BC).</summary>
    [Fact]
    public void EachFlourishAsksD0InThePrisonersCategoryOnTheTickItStarts()
    {
        GameDatabase db = FlourishDb();
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState captive = world.SpawnCreature(db, FlourishingId, Rival, CellB);
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, (CellB.Y * world.Width) + CellB.X));

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        // A clip left part way through: DK2's install zeroes both phases before the gate, so it still sounds.
        captive.ActionAnimationPreviousPhase = 0;
        captive.ActionAnimationPhase = 5;
        string category = db.CreatureById(FlourishingId).SoundCategory;
        Assert.NotEmpty(category);
        int flourishes = 0;
        for (int i = 0; i < 60 * Second && world.CreatureById(captive.Id) is not null; i++)
        {
            int seen = sink.Events.Count;
            sim.Tick();
            SimEvent[] tick = [.. sink.Events.Skip(seen)];
            bool flourished = tick.Any(e => e.Kind == "prisoner_flourish");
            ThingSoundRequest[] d0 = [.. tick.Where(e => e.ThingSound is { } s && (ushort)s.Event == 0xD0).Select(e => e.ThingSound!.Value)];
            Assert.Equal(flourished ? 1 : 0, d0.Length);
            if (flourished)
            {
                flourishes++;
                Assert.Equal(category, d0[0].Category);
                Assert.Equal(SoundSourceId.Of(new CreatureId(captive.Id)), d0[0].Source);
                Assert.True(d0[0].Voiced);
            }
        }

        Assert.True(flourishes > 0, "a flagged prisoner never flourished in a minute");
    }

    [Fact]
    public void APrisonerWithoutTheAngryFlagNeverFlourishes()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        Prisoner(db, world, CellB);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 60 * Second; i++)
        {
            sim.Tick();
        }

        Assert.DoesNotContain(sink.Events, e => e.Kind == "prisoner_flourish");
        Assert.Contains(sink.Events, e => e.Kind == "prisoner_stepped");
    }

    // ---- the rise is announced (type 65, 0x004E3205) ------------------------

    /// <summary>Ticks until the prisoner on 3 health has withered away, at most five seconds (ADR-0171).</summary>
    private static void Starve(GameSimulation sim, WorldState world, CreatureState captive)
    {
        captive.Health = 3;
        int id = captive.Id;
        for (int i = 0; i < 5 * Second && world.CreatureById(id) is not null; i++)
        {
            sim.Tick();
        }

        Assert.Null(world.CreatureById(id));
    }

    [Fact]
    public void ARisingSkeletonIsAnnouncedToTheJailerAndStandsWhereThePrisonerDied()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        captive.PosX += 300;
        captive.PosY -= 200;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Starve(sim, world, captive);

        CreatureState skeleton = Assert.Single(world.Creatures);
        Assert.Contains("leaves_body=False", Assert.Single(sink.Events, e => e.Kind == "creature_died").Detail); // counted (0x004B31F8, Q1653)
        Assert.Equal((captive.PosX, captive.PosY, captive.PosZ), (skeleton.PosX, skeleton.PosY, skeleton.PosZ));
        PlayerMessage told = Assert.Single(world.Messages.Entries, m => m.Kind == PlayerMessageKind.PrisonerRoseAsSkeleton);
        Assert.Equal((Keeper, 0, 0), (told.PlayerId, told.Data1, told.Data2));
        Assert.Equal((uint)SimulationTiming.TicksFromSeconds(60), told.Timeout);
        ViewEffectRequest effect = Assert.Single(sink.Events, e => e.EffectRequest.HasValue).EffectRequest!.Value;
        Assert.Equal(RaiseDeadRules.RaisedEffect, effect.EffectId);
        Assert.Equal(new PlayerId(Keeper), effect.Owner);
        Assert.Equal(new FpPosition3(new Fp32(captive.PosX), new Fp32(captive.PosY), new Fp32(captive.PosZ)), effect.Position);
    }

    /// <summary>DK2 spends no purse at 0x004B31EB, so the death bookkeeping spills it (0x0048814B, Q1653).</summary>
    [Fact]
    public void ARisingPrisonersGoldFallsToTheFloor()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        captive.GoldHeld = 300;
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Starve(sim, world, captive);

        Assert.Contains("gold_dropped=300 ", Assert.Single(sink.Events, e => e.Kind == "creature_died").Detail);
        Assert.Equal(300, world.Objects.Sum(o => o.GoldHeld));
    }

    // ---- the risen creature walks out (123, 124, 125) ----------------------

    [Fact]
    public void NoOrdinaryWalkLeavesTheCellARisenSkeletonStandsIn()
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        WorldState world = World(db);
        Prison(db, world);
        CreatureState skeleton = world.SpawnCreature(db, SkeletonId, Keeper, CellB);
        var steering = new WorldSteering(db, world);
        steering.Refresh();

        Assert.False(steering.TryRoute(skeleton, Floor, MoveOptions.Loose));
        Assert.True(steering.TryRoute(skeleton, new TilePos(CellB.X, CellB.Y - 1), MoveOptions.CaptiveSpot));
    }

    [Fact]
    public void ARisenSkeletonWalksOutThroughTheDoorAndIsThenAnIdleCreatureOfTheJailer()
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        RoomInstance prison = RoomIndex.RoomAt(world, db, (CellB.Y * world.Width) + CellB.X)!;
        int door = JailBreakRules.DoorTile(world, prison);
        Assert.Equal(((CellB.Y - 1) * world.Width) + CellB.X, door);

        Starve(sim, world, captive);
        CreatureState skeleton = Assert.Single(world.Creatures);
        Assert.True(PrisonRiseRules.IsLeaving(skeleton));
        Assert.Equal(1, RoomCapacityRules.Occupants(world, prison));

        bool opened = false;
        for (int i = 0; i < 20 * Second && skeleton.Dk2StateId != CreatureStateMachine.Idle; i++)
        {
            sim.Tick();
            opened |= (JailBreakRules.DoorOf(world, prison) & JailBreakRules.Open) != 0;
        }

        Assert.Equal(CreatureStateMachine.Idle, skeleton.Dk2StateId);
        Assert.Equal(new TilePos(CellB.X, CellB.Y - 1), skeleton.Tile);
        Assert.True(opened);
        Assert.Equal(0, JailBreakRules.DoorOf(world, prison) & JailBreakRules.Open);
        Assert.False(PrisonRules.HasKeeperBinding(skeleton));
        Assert.Equal(Keeper, skeleton.OwnerPlayerId);
        Assert.Equal(0, RoomCapacityRules.Occupants(world, prison));
        Assert.DoesNotContain(sink.Events, e => e.Kind is "state_refused" or "enter_refused");
    }

    [Fact]
    public void ARisenSkeletonUnlocksALockedPrisonOnItsWayOut()
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        GameSimulation sim = Simulation(db, world);
        RoomInstance prison = RoomIndex.RoomAt(world, db, (CellB.Y * world.Width) + CellB.X)!;
        JailBreakRules.DoorOf(world, prison) &= unchecked((byte)~JailBreakRules.Activated);

        Starve(sim, world, captive);
        CreatureState skeleton = Assert.Single(world.Creatures);
        for (int i = 0; i < 20 * Second && skeleton.Dk2StateId != CreatureStateMachine.Idle; i++)
        {
            sim.Tick();
        }

        Assert.Equal(CreatureStateMachine.Idle, skeleton.Dk2StateId);
        Assert.NotEqual(0, JailBreakRules.DoorOf(world, prison) & JailBreakRules.Activated);
    }

    [Fact]
    public void ARisenSkeletonWhosePrisonIsSoldUnderItGoesIdleAndIsNoInmate()
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        WorldState world = World(db);
        Prison(db, world);
        CreatureState captive = Prisoner(db, world, CellB);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);

        Starve(sim, world, captive);
        CreatureState skeleton = Assert.Single(world.Creatures);
        Assert.True(PrisonRiseRules.IsLeaving(skeleton));
        sim.Tick(InputFrame.Of(SellRoomCommand.At(Keeper, skeleton.Tile)));
        sim.Run(5 * Second);

        Assert.Equal(CreatureStateMachine.Idle, skeleton.Dk2StateId);
        Assert.False(PrisonRules.IsPrisonInmate(skeleton));
        Assert.False(skeleton.HeldPlace.IsHeld);
        Assert.Contains(sink.Events, e => e.Kind == "room_evicted" && e.Detail.Contains($"creature={skeleton.Id}"));
    }

    [Fact]
    public void ASecondRiseInsideTheMinuteAddsNoSecondAnnouncement()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        BigPrison(db, world);
        CreatureState first = Prisoner(db, world, CellA);
        CreatureState second = Prisoner(db, world, CellC);
        GameSimulation sim = Simulation(db, world);

        Starve(sim, world, first);
        Starve(sim, world, second);

        Assert.Equal(2, PrisonRules.SkeletonCount(world, Keeper, SkeletonId));
        Assert.Single(world.Messages.Entries, m => m.Kind == PlayerMessageKind.PrisonerRoseAsSkeleton);
    }

    [Fact]
    public void APrisonerRefusedAtTheSkeletonCeilingIsNotAnnounced()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Prison(db, world);
        for (int i = PrisonRules.SkeletonCap(world, db, Keeper); i > 0; i--)
        {
            world.SpawnCreature(db, SkeletonId, Keeper, Floor);
        }

        int before = PrisonRules.SkeletonCount(world, Keeper, SkeletonId);
        CreatureState captive = Prisoner(db, world, CellB);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        captive.Health = 3;
        for (int i = 0; i < 5 * Second; i++)
        {
            sim.Tick();
        }

        Assert.Equal(before, PrisonRules.SkeletonCount(world, Keeper, SkeletonId));
        Assert.DoesNotContain(world.Messages.Entries, m => m.Kind == PlayerMessageKind.PrisonerRoseAsSkeleton);
        Assert.DoesNotContain(sink.Events, e => e.EffectRequest.HasValue && e.EffectRequest.Value.EffectId == RaiseDeadRules.RaisedEffect);
    }
}
