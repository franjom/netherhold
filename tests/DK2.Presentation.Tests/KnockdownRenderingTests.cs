// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class KnockdownRenderingTests
{
    [InstallTheory]
    [InlineData(5)]
    [InlineData(27)]
    public void ShippedRecoveryProjectsTheCurrentClipAndPhaseAcrossBothActionBoundaries(byte creatureId)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        const int size = 16;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        world.Player(PlayerIds.FirstKeeper).Mana = 1000000;
        CreatureState creature = world.SpawnCreature(database, creatureId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, TremorRules.KnockdownState));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        var view = new WorldView(database);
        simulation.Tick();
        AssertProjection("stunned", true);
        for (int i = 0; i < 100 && creature.Dk2StateId == TremorRules.WaitingState; i++) { simulation.Tick(); }
        Assert.Equal(TremorRules.GettingUpState, creature.Dk2StateId);
        AssertProjection("getting_up", true);
        for (int i = 0; i < 100 && creature.Dk2StateId == TremorRules.GettingUpState; i++) { simulation.Tick(); }
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
        AssertProjection("movement_idle", false);

        void AssertProjection(string role, bool clocked)
        {
            CreatureView projected = view.Creatures(world).Single(c => c.Id == creature.Id);
            var expected = AssetRef.ForCreature(database.CreatureById(creatureId).Name, AssetKind.Animation, role);
            Assert.Equal(expected, projected.Animation);
            Assert.Equal(expected, projected.Mesh);
            if (clocked)
            {
                Assert.False(projected.AnimationLoops);
                CreatureAnimationPose pose = Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
                Assert.Equal(creature.ActionAnimationPhase / (float)Fp32.One, pose.Sample(1).Phase);
            }
            else { Assert.Null(projected.AnimationPose); }
        }
    }
}
