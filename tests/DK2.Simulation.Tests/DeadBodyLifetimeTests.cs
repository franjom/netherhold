// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A body's lifetime (<c>0x004B1664</c>, <c>0x004B168E</c>): one a turn from the turn after it is made, and the
/// destruction in that turn's second walk (<c>0x004B7891</c>), newest body first.</summary>
public sealed class DeadBodyLifetimeTests
{
    private const byte Keeper = 3;

    /// <summary>Whatever turn of the second it was made on.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ABodyLiesForItsWholeLifetimeFromTheTurnAfterItsDeath(int turn)
    {
        (GameSimulation sim, ListEventSink events) = Start();
        sim.Run(turn);
        CreatureState goblin = Dying(sim, 4);
        sim.Tick();
        Assert.Equal((true, 0), (CreatureDeathRules.IsCorpse(goblin), goblin.DyingTicks));

        int lifetime = CreatureDeathRules.BodyWindowTicks(sim.Database);
        sim.Run(lifetime - 1);
        Assert.Equal(lifetime - 1, goblin.DyingTicks);
        Assert.Contains(goblin, sim.World.Creatures);

        sim.Tick();
        Assert.DoesNotContain(goblin, sim.World.Creatures);
        Assert.Single(events.Events, e => e.Kind == "corpse_rotted");
    }

    /// <summary>The body made last goes first, whichever of the creatures is the older.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoThatEndTogetherGoNewestBodyFirst(bool olderDiesLast)
    {
        (GameSimulation sim, ListEventSink events) = Start();
        CreatureState a = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(4, 6));
        CreatureState b = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 6));
        (CreatureState early, CreatureState late) = olderDiesLast ? (b, a) : (a, b);
        ToItsLastTurn(sim, early);
        sim.Tick();
        ToItsLastTurn(sim, late);
        sim.Tick();
        early.DyingTicks = late.DyingTicks = CreatureDeathRules.BodyWindowTicks(sim.Database) - 1;

        sim.Tick();

        string[] gone = [.. events.Events.Where(e => e.Kind == "corpse_rotted").Select(e => e.Detail)];
        Assert.Equal(2, gone.Length);
        Assert.StartsWith($"creature={late.Id} ", gone[0]);
        Assert.StartsWith($"creature={early.Id} ", gone[1]);
    }

    private static CreatureState Dying(GameSimulation sim, int x)
    {
        CreatureState goblin = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(x, 6));
        ToItsLastTurn(sim, goblin);
        return goblin;
    }

    private static void ToItsLastTurn(GameSimulation sim, CreatureState creature)
    {
        creature.Health = 0;
        StatePlacement.Place(creature, CreatureDeathRules.DyingState);
        creature.DyingTicks = CreatureDeathRules.DyingWindowTicks(sim.Database) - 1;
    }

    private static (GameSimulation Sim, ListEventSink Events) Start()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, PlayerIds.Neutral, Keeper]);
        for (int x = 3; x < 10; x++)
        {
            world.Tile(x, 6).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(x, 6).OwnerPlayerId = Keeper;
        }

        var sim = new GameSimulation(db, world, 5, Dk2TerrainFixture.DefaultSystems());
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, events);
    }
}
