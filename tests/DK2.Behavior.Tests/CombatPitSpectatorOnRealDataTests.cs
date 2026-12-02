// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class CombatPitSpectatorOnRealDataTests
{
    [InstallTheory]
    [InlineData(1U, CombatPitActionId.SpectatorCheer, 73, 420, 11)]
    [InlineData(2U, CombatPitActionId.SpectatorCheer, 73, 420, 31)]
    [InlineData(3U, CombatPitActionId.SpectatorOtherCheer, 190, 161, 27)]
    public void TheDefaultActorUsesTheShippedCountedCheerAndPreservesItAcrossSnapshotAndCopy(uint seed,
        CombatPitActionId action, ushort frames, int rate, int holdTicks)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef definition = database.CreatureById(7);
        byte slot = action == CombatPitActionId.SpectatorCheer ? (byte)8 : (byte)20;
        Assert.Equal(frames, definition.ArtSlot(slot).FrameCount);
        Assert.Equal(30, definition.ArtSlot(slot).FramesPerSecond);
        // Native rate truncates 4096 * 30 / (frames * 4). One requested play completes once;
        // two retain Loop until three cycles. A completed clip needs a count poll and a zero-rate poll.
        const int size = 16;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var tile = new TilePos(7, 8);
        for (int y = 7; y <= 9; y++)
        {
            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.CombatPit), PlayerIds.FirstKeeper);
            }
        }
        world.Player(PlayerIds.FirstKeeper).Mana = 1000000;
        CreatureState creature = world.SpawnCreature(database, 7, PlayerIds.FirstKeeper, tile);
        creature.CurrentJob = JobType.CombatPitSpectate;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature,
            CombatPitSpectatorRules.FacingState));
        creature.PitStateEnteredTick = -1;
        creature.HeldPlace = new RoomPlace(world.TileIndex(tile), RoomCapacityRules.Units);
        creature.Heading = Bearing.Of(CreatureState.CentreOf(8) - creature.PosX, CreatureState.CentreOf(8) - creature.PosY);
        creature.HookCountdown = 1000;
        var rng = new Dk2Lcg(seed);
        var simulation = new GameSimulation(database, world, new SimRandom(rng), SimulationSystems.Default());
        rng.Reseed(seed);
        simulation.Tick();
        Assert.Equal(action, creature.CombatPitAction);
        Assert.Equal(slot, creature.ActionArtSlot);
        Assert.Equal(seed == 2 ? 3 : 2, creature.ActionCount);
        Assert.Equal(rate, creature.ActionAnimationPhase);
        Assert.Equal(rate, creature.ActionAnimationRate);
        Assert.Equal(0, creature.ActionUntilTick);
        GameSimulation resumed = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database,
            SimulationSystems.Default());
        var copied = new CreatureState();
        copied.CopyFrom(creature);
        Assert.Equal(creature.CombatPitAction, copied.CombatPitAction);
        Assert.Equal(creature.ActionArtSlot, copied.ActionArtSlot);
        Assert.Equal(creature.ActionCount, copied.ActionCount);
        Assert.Equal(creature.ActionAnimationPhase, copied.ActionAnimationPhase);
        Assert.Equal(creature.ActionAnimationPreviousPhase, copied.ActionAnimationPreviousPhase);
        Assert.Equal(creature.ActionAnimationRate, copied.ActionAnimationRate);
        Assert.Equal(creature.ActionAnimationFlags, copied.ActionAnimationFlags);
        var view = new WorldView(database);
        var expected = AssetRef.ForCreature(definition.Name, AssetKind.Animation,
            AssetCatalogue.CreaturePreviewAnimation(slot));
        for (int held = 1; held <= holdTicks; held++)
        {
            Assert.Equal(CombatPitSpectatorRules.CheeringState, creature.Dk2StateId);
            Assert.Equal(action, creature.CombatPitAction);
            Assert.Equal(simulation.StateHash(), resumed.StateHash());
            CreatureView projected = Assert.Single(view.Creatures(world));
            Assert.Equal(expected, projected.Animation);
            Assert.Equal(expected, projected.Mesh);
            Assert.False(projected.AnimationLoops);
            CreatureAnimationPose pose = Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
            Assert.Equal(creature.ActionAnimationPhase / (float)Fp32.One, pose.Sample(1).Phase);
            if (held == holdTicks)
            {
                Assert.Equal(0, creature.ActionAnimationRate);
                Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete));
            }
            simulation.Tick();
            resumed.Tick();
        }
        Assert.Equal(simulation.StateHash(), resumed.StateHash());
        Assert.Equal(CombatPitActionId.None, creature.CombatPitAction);
        Assert.Equal(holdTicks > 16 ? CreatureStateMachine.Idle : CombatPitSpectatorRules.ChoosingState,
            creature.Dk2StateId);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.True(creature.LateChooserOwnsArt);
    }
}
