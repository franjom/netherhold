// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Q1403 against the state handler exits: a handler that answers 0 puts the imp in state 1
/// (<c>0x004772AE</c>), which 1's handler then hands to 10 on its own turn — not 10 at once, which
/// chooses a turn early. State 31/33 with no Library destination answer 0 (00466CB0, 00466F30), and
/// every delivery to a Lair ends in 0 through the chooser's refusal of the freed body
/// (0x004684DD..0x00468502, 00468420). The stored arm and the rest of the carry keep their
/// behaviour: a store that succeeds sets 10 explicitly, and the Q1401/Q1402 walk timing is separate.</summary>
public class Q1403CarryExitTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 1;
    private const byte ImpId = Dk2TerrainFixture.ImpCreatureId;
    private const byte GoblinId = 7;
    private const byte BookId = Dk2TerrainFixture.SpellBookObjectId;
    private const int Second = SimulationTiming.TicksPerSecond;

    // The fixture map's walkable ground is a 3x3 claimed room at (1..3, 1..3).
    private static readonly TilePos Spot = new TilePos(2, 3);

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(
        db, Dk2TerrainFixture.Map(), [(byte)0, Rival, PlayerIds.Neutral, Keeper]);
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world, ListEventSink? sink = null)
    {
        var sim = new GameSimulation(db, world, seed: 42,
        [
            new CreatureMovementSystem(),
            new ImpTaskSystem(),
            new CreatureSleepSystem(),
            new CreatureHealthSystem(),
            new ManaSystem(),
        ]);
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

    /// <summary>Books a collapse immediately instead of through the per-second death pass.</summary>
    private static void Down(in StateHookContext hooks, CreatureState creature)
    {
        creature.Health = 0;
        Assert.True(CreatureDeathRules.Collapse(hooks, creature));
    }

    /// <summary>The 00466CB0/00466F30 arm: state 31 carrying a spell book with no Library left for it
    /// answers 0, so the dispatcher puts the imp in state 1, and 10 comes on the following turn.</summary>
    [Fact]
    public void ABookWithNoLibraryLeftEndsInIdleNotTaskSelection()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Spot);
        ObjectState book = world.SpawnObject(db, BookId, Keeper, (Spot.Y * world.Width) + Spot.X);
        ObjectCarryRules.PickUp(imp, book);
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), imp, ImpStates.CarryingStateFor(ObjectFlags.TypeSpellBook)));

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        sim.Tick();

        // The book was dropped at the imp's feet, loose and unowned-for; no Library anywhere, so no re-route.
        Assert.Equal(-1, imp.CarriedObjectId);
        Assert.Equal((Spot.Y * world.Width) + Spot.X, book.TileIndex);
        Assert.False(book.InHand);
        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == Dk2TerrainFixture.BookCaseObjectId);
        Assert.Equal(CreatureStateMachine.Idle, imp.Dk2StateId);

        // 1's handler is the next turn's: it hands the imp to 10, and 10 looks one turn after that.
        sim.Tick();
        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    /// <summary>The 00468420 arm: a delivery to a Lair (the own casualty carried to its bed) ends in 0
    /// through the chooser's refusal of the freed body, so the imp stands in state 1 and 10 comes next turn.
    /// The delivery itself completes: the goblin is asleep in its own bed, where the lair heals it.
    /// The whole record remains HYPOTHESIS; the final idle exit was independently checked in disassembly.</summary>
    [Fact]
    public void ACompletedLairDeliveryEndsInIdleNotTaskSelection_HYPOTHESIS()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        var lair = new TilePos(1, 1);
        Paint(db, world, RoomTypeId.Lair, lair);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, lair);
        Assert.True(LairRules.TryPlaceBedInAnyLair(world, db, goblin));
        goblin.PosX = CreatureState.CentreOf(3);
        goblin.PosY = CreatureState.CentreOf(3);
        Down(new StateHookContext(world, db), goblin);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Spot);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 30 * Second; i++)
        {
            sim.Tick();
            if (sink.Events.Any(e => e.Kind == "creature_rescued"))
            {
                break;
            }
        }
        // The controls first: the delivery completed - the goblin is asleep in its own bed, which is
        // where a lair heals (ADR-0049) - before the intended state assertion below (the HYPOTHESIS part).
        Assert.Contains(sink.Events, e => e.Kind == "creature_rescued");
        Assert.Equal(CreatureActivity.Sleeping, goblin.Activity);
        Assert.True(LairRules.HasBed(world, db, goblin));

        // The intended state: the imp stands in 1; 10 comes on its own next update.
        Assert.Equal(CreatureStateMachine.Idle, imp.Dk2StateId);

        sim.Tick();
        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    /// <summary>The stored control: with a Library that takes the book, state 31's success arm sets 10
    /// explicitly (0x00466CB0) — the state 1 boundary belongs to the 0 arms only, so this one must stay 10
    /// through the fix.</summary>
    [Fact]
    public void ABookStoredInTheLibraryStillEndsInTaskSelection()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = World(db);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 3; x <= 5; x++)
            {
                Paint(db, world, RoomTypeId.Library, new TilePos(x, y));
            }
        }

        ObjectState bookcase = world.SpawnObject(db, Dk2TerrainFixture.BookCaseObjectId, Keeper, world.TileIndex(new TilePos(4, 2)));
        bookcase.AutoPlaced = true;
        ObjectState book = world.SpawnObject(db, BookId, PlayerIds.Unowned, (2 * world.Width) + 2);
        CreatureState imp = world.SpawnCreature(db, ImpId, Keeper, Spot);

        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world, sink);
        for (int i = 0; i < 30 * Second; i++)
        {
            sim.Tick();
            if (sink.Events.Any(e => e.Kind == "object_stored"))
            {
                break;
            }
        }

        Assert.Contains(sink.Events, e => e.Kind == "object_stored");
        // Shelved: on a library tile and the keeper's, out of IsLoose (ObjectCarryingTests).
        Assert.Equal(Keeper, book.OwnerPlayerId);
        Assert.Equal(-1, book.CarriedByCreatureId);
        Assert.False(ObjectCarryRules.IsLoose(db, book));
        // The store's arm sets 10 explicitly, in the same update it stores.
        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
    }
}
