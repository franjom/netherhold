// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Assets;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.Presentation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class CasinoActionOnRealDataTests
{
    [InstallTheory]
    [InlineData(7, CasinoStep.OnTheFloorState, false, 1U, IdleActionId.CasinoStand, 20, 190, 161, 27)]
    [InlineData(7, CasinoStep.AtTheTableState, false, 2U, IdleActionId.CasinoStand, 20, 190, 161, 103)]
    [InlineData(7, CasinoStep.AtTheTableState, false, 1U, IdleActionId.CasinoHappy, 8, 73, 420, 41)]
    [InlineData(7, CasinoStep.AtTheTableState, true, 1U, IdleActionId.CasinoUnhappy, 9, 49, 626, 28)]
    [InlineData(5, CasinoStep.AtTheTableState, false, 3U, IdleActionId.CasinoSpecial, 14, 58, 1462, 38)]
    public void TheDefaultActorUsesTheShippedCountedCasinoClock(byte creatureId, int state, bool stingy, uint seed,
        IdleActionId action, byte slot, ushort frames, int rate, int holdTicks)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef definition = database.CreatureById(creatureId);
        Assert.Equal(frames, definition.ArtSlot(slot).FrameCount);
        Assert.Equal(30, definition.ArtSlot(slot).FramesPerSecond);
        const int size = 16;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var tile = new TilePos(8, 8);
        for (int y = 7; y <= 9; y++)
        {
            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.Casino), PlayerIds.FirstKeeper);
            }
        }
        ObjectState lever = world.SpawnObject(database, AutoFurnitureRules.CasinoLeverObjectId,
            PlayerIds.FirstKeeper, world.TileIndex(tile));
        lever.Setting = stingy ? CasinoRules.Stingy : CasinoRules.Generous;
        RoomInstance casino = RoomIndex.RoomAt(world, database, world.TileIndex(tile))!;
        world.TileAtIndex(casino.TileIndices[0]).CasinoSetting = lever.Setting;
        world.SpawnObject(database, CasinoStep.RouletteTableObjectId, PlayerIds.FirstKeeper,
            world.TileIndex(new TilePos(7, 8))).AutoPlaced = true;
        world.Player(PlayerIds.FirstKeeper).Mana = 1000000;
        CreatureState creature = world.SpawnCreature(database, creatureId, PlayerIds.FirstKeeper, tile);
        creature.CurrentJob = JobType.Drink;
        creature.GoldHeld = 1000;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, state));
        creature.StateEnteredTick = -1;
        creature.HeldPlace = new RoomPlace(world.TileIndex(tile), RoomCapacityRules.Units);
        creature.GoldHeld = 1000;
        creature.HookCountdown = 1000;
        var rng = new Dk2Lcg(seed);
        var simulation = new GameSimulation(database, world, new SimRandom(rng), SimulationSystems.Default());
        rng.Reseed(seed);
        simulation.Tick();
        Assert.Equal(action, creature.IdleAction);
        Assert.Equal(slot, creature.ActionArtSlot);
        Assert.Equal(state == CasinoStep.OnTheFloorState ? 2 : 4, creature.ActionCount);
        Assert.Equal(rate, creature.ActionAnimationPhase);
        Assert.Equal(rate, creature.ActionAnimationRate);
        Assert.Equal(0, creature.ActionUntilTick);
        var view = new WorldView(database);
        var expectedAnimation = AssetRef.ForCreature(definition.Name, AssetKind.Animation,
            AssetCatalogue.CreaturePreviewAnimation(slot));
        AssertProjection();
        int waiting = state == CasinoStep.OnTheFloorState ? CasinoStep.StandingState : CasinoStep.PlayingState;
        for (int held = 1; held < holdTicks; held++)
        {
            Assert.Equal(waiting, creature.Dk2StateId);
            simulation.Tick();
            AssertProjection();
            if (action == IdleActionId.CasinoSpecial)
            {
                switch (held)
                {
                    case 2:
                        Assert.Equal(105, creature.ActionAnimationPhase);
                        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.InStart));
                        break;
                    case 10:
                        Assert.Equal(241, creature.ActionAnimationPhase);
                        Assert.Equal(4, creature.ActionCount);
                        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Wrapped));
                        break;
                    case 11: Assert.Equal(3, creature.ActionCount); break;
                    case 27:
                        Assert.Equal(1, creature.ActionCount);
                        Assert.False(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
                        break;
                    case 33:
                        Assert.Equal(316, creature.ActionAnimationPhase);
                        Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.InEnd));
                        break;
                    case 36: Assert.True(creature.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Complete)); break;
                    case 37:
                        Assert.Equal(byte.MaxValue, creature.ActionCount);
                        Assert.Equal(0, creature.ActionAnimationRate);
                        break;
                }
            }
        }
        Assert.Equal(waiting, creature.Dk2StateId);
        simulation.Tick();
        Assert.Equal(CasinoStep.ChoosingState, creature.Dk2StateId);
        Assert.Equal(IdleActionId.None, creature.IdleAction);
        Assert.Equal(39, creature.ActionArtSlot);
        Assert.True(creature.HeldPlace.IsHeld);
        Assert.Equal(1000, creature.GoldHeld);

        void AssertProjection()
        {
            CreatureView projected = view.Creatures(world).Single(c => c.Id == creature.Id);
            Assert.Equal(expectedAnimation, projected.Animation);
            Assert.Equal(expectedAnimation, projected.Mesh);
            Assert.False(projected.AnimationLoops);
            CreatureAnimationPose pose = Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
            Assert.Equal(creature.ActionAnimationPhase / (float)Fp32.One, pose.Sample(1).Phase);
        }
    }
}
