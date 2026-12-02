// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>Action 79's shipped fallback and live state wait; see combat-alarm.md.</summary>
public sealed class AlarmActionOnRealDataTests
{
    private const byte ClaimedPath = 8;
    private const int RespondingToThreat = 251;
    private const int StandingDown = 252;
    [InstallFact]
    public void TheDefaultActorPlaysTheImpsWalkFallbackAndLeaves252OnTheFifthTurn()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef imp = database.Creatures.Values.Single(c => c.Name == "Imp");
        Assert.Equal(0, imp.ArtSlot(29).ResourceType);
        Assert.Equal(1, AnimationTimingRules.ResolveArtSlot(imp, 29));
        Assert.Equal(6, imp.ArtSlot(1).ResourceType);
        Assert.Equal(12, imp.ArtSlot(1).FrameCount);
        Assert.Equal(20, imp.ArtSlot(1).FramesPerSecond);
        const int size = 8;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(ClaimedPath, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, imp.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, RespondingToThreat));
        creature.StateEnteredTick = -1;
        var simulation = new GameSimulation(database, world, 42, SimulationSystems.Default());
        var view = new WorldView(database);
        var expected = AssetRef.ForCreature(imp.Name, AssetKind.Animation, AssetCatalogue.CreaturePreviewAnimation(1));
        int[] phases = [1707, 3414, 4096, 4096];
        for (int tick = 0; tick < phases.Length; tick++)
        {
            simulation.Tick();
            Assert.Equal(StandingDown, creature.Dk2StateId);
            Assert.Equal(IdleActionId.Alarm, creature.IdleAction);
            Assert.Equal(phases[tick], creature.ActionAnimationPhase);
            CreatureView projected = Assert.Single(view.Creatures(world));
            Assert.Equal(expected, projected.Animation);
            Assert.Equal(expected, projected.Mesh);
            Assert.False(projected.AnimationLoops);
            Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
        }
        simulation.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(39, creature.ActionArtSlot);
    }
}
