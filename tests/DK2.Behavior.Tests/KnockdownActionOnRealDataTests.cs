// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class KnockdownActionOnRealDataTests
{
    [InstallTheory]
    [InlineData(1, 0, 0)]
    [InlineData(5, 5, 8)]
    [InlineData(7, 7, 11)]
    [InlineData(10, 5, 5)]
    [InlineData(12, 3, 13)]
    [InlineData(14, 3, 4)]
    [InlineData(27, 1, 9)]
    [InlineData(29, 5, 4)]
    public void DefaultActorUpdateRunsTheShippedKnockdownThenGetUpAndReturnsIdle(byte creatureId, int knockdownHoldTicks, int getUpHoldTicks)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        const int size = 16;
        var tiles = new MapTile[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                tiles[(y * size) + x] = new MapTile(border ? (byte)1 : (byte)8, PlayerIds.FirstKeeper, 0, 0);
            }
        }
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        world.Player(PlayerIds.FirstKeeper).Mana = 1000000;
        CreatureState creature = world.SpawnCreature(database, creatureId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, TremorRules.KnockdownState));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        simulation.Navigation.Refresh();
        Assert.True(simulation.Navigation.TryRoute(creature, new TilePos(10, 8), DK2.Simulation.Navigation.MoveOptions.Loose));
        int routePoints = creature.Body.PathTotalCount;
        int initialX = creature.PosX;
        creature.PhysicalVelocityX = Fp32.One;
        var events = new ListEventSink();
        simulation.ObserveWith(events);
        simulation.Tick();
        Assert.Equal(64, CreatureCurrentAction.IndexOf(creature, database.CreatureById(creatureId), simulation.CurrentTick));
        Assert.Equal(TremorRules.WaitingState, creature.Dk2StateId);
        Assert.Equal(24, creature.ActionArtSlot);
        Assert.Equal(2, creature.ActionCount);
        Assert.Equal(0, creature.ActionUntilTick);
        Assert.Equal(routePoints, creature.Body.PathTotalCount);
        Assert.True(creature.PosX > initialX);
        Assert.True(creature.TremorRoutePaused);
        Assert.Contains(events.Events, e => e.ThingSound is { Event: ThingSoundEvent.KnockedDown });
        int held = 1;
        for (int i = 0; i < 100 && creature.Dk2StateId == TremorRules.WaitingState; i++)
        {
            simulation.Tick();
            if (creature.Dk2StateId == TremorRules.WaitingState) { held++; }
        }
        if (knockdownHoldTicks > 0) { Assert.Equal(knockdownHoldTicks, held); }
        Assert.Equal(TremorRules.GettingUpState, creature.Dk2StateId);
        Assert.Equal(IdleActionId.GetUp, creature.IdleAction);
        Assert.Equal(27, creature.ActionArtSlot);
        held = 1;
        for (int i = 0; i < 100 && creature.Dk2StateId == TremorRules.GettingUpState; i++)
        {
            simulation.Tick();
            if (creature.Dk2StateId == TremorRules.GettingUpState) { held++; }
        }
        if (getUpHoldTicks > 0) { Assert.Equal(getUpHoldTicks, held); }
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(39, creature.ActionArtSlot);
    }
}
