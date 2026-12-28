// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class WhipActionOnRealDataTests
{
    [InstallFact]
    public void EveryShippedWhipClipKeepsItsRecordedTimingAndNeverDrawsAnAlternate()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef[] creatures = [.. database.Creatures.Values.Where(c => c.ArtSlot(32).ResourceType != 0)];
        Assert.Equal(9, creatures.Length);
        foreach (CreatureDef creature in creatures)
        {
            CreatureAnimationTiming art = creature.ArtSlot(32);
            Assert.Equal(6, art.ResourceType);
            Assert.Equal(0u, (uint)art.Flags & 0xFC00);
            Assert.Equal(0, art.StartSegmentFrames);
            Assert.Equal(0, art.EndSegmentFrames);
            (int frames, int fps) = creature.Name.Contains("Mistress", StringComparison.Ordinal) ? (100, 30)
                : creature.Name.Contains("Skeleton", StringComparison.Ordinal) ? (23, 30)
                : creature.Name.Contains("Vampire", StringComparison.Ordinal) ? (43, 30)
                : creature.Name.Contains("Angel", StringComparison.Ordinal) ? (46, 30)
                : (20, 20);
            Assert.Equal(frames, art.FrameCount);
            Assert.Equal(fps, art.FramesPerSecond);
        }
    }

    [InstallFact]
    public void BothShippedTorturersRunTheRealWhipClipAndEmitExactlyOneEffectBeforeItEnds()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef[] torturers = [.. database.Creatures.Values.Where(c => c.HappyJobs.Any(j => j.Job == JobType.Torture))];
        Assert.Equal(2, torturers.Length);
        foreach (CreatureDef definition in torturers)
        {
            (GameSimulation simulation, CreatureState actor, CreatureState victim, ListEventSink events) = Start(database, definition);
            simulation.Tick();
            Assert.Equal(63, CreatureCurrentAction.IndexOf(actor, definition, simulation.CurrentTick));
            Assert.Equal(32, actor.ActionArtSlot);
            Assert.Contains(events.Events, e => e.ThingSound is { } sound && (ushort)sound.Event == 207);
            simulation.Run(5);
            Assert.Empty(Effects(events));
            simulation.Tick();
            ViewEffectRequest effect = Assert.Single(Effects(events));
            Assert.Equal(new PlayerId(PlayerIds.FirstKeeper), effect.Owner);
            Assert.Equal(new FpPosition3(new Fp32(victim.PosX), new Fp32(victim.PosY), new Fp32(victim.PosZ + Fp32.One)), effect.Position);
            Assert.Equal(TortureRules.TorturerWhippingState, actor.Dk2StateId);
            Assert.Equal(63, CreatureCurrentAction.IndexOf(actor, definition, simulation.CurrentTick));
            Assert.Equal(database.CreatureById(victim.CreatureTypeId).Hp, victim.Health);
            for (int i = 0; i < 32 && actor.IdleAction == IdleActionId.Whip; i++) { simulation.Tick(); }
            Assert.Equal(IdleActionId.None, actor.IdleAction);
            Assert.Single(Effects(events));
            Assert.Equal(39, actor.ActionArtSlot);
            Assert.Equal(5, ActionAnimationClock.ArtOf(actor, definition).ResourceType);
            Assert.Equal(0, actor.ActionAnimationRate);
            Assert.Equal(0, actor.ActionAnimationPhase);
            Assert.Equal(0, actor.ActionAnimationPreviousPhase);
        }
    }

    private static ViewEffectRequest[] Effects(ListEventSink events)
    {
        return [.. events.Events.Where(e => e.EffectRequest is { EffectId.Value: 237 }).Select(e => e.EffectRequest!.Value)];
    }

    private static (GameSimulation Simulation, CreatureState Actor, CreatureState Victim, ListEventSink Events) Start(
        GameDatabase database, CreatureDef definition)
    {
        const int width = 16;
        const int height = 12;
        const byte keeper = PlayerIds.FirstKeeper;
        var tiles = new MapTile[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool border = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                tiles[(y * width) + x] = new MapTile(border ? (byte)1 : (byte)8, keeper, 0, 0);
            }
        }
        var world = WorldState.FromMap(database, new LevelMap(width, height, tiles), [0, 1, PlayerIds.Neutral, keeper]);
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.TortureChamber), keeper);
            }
        }
        var target = new TilePos(8, 3);
        int targetIndex = (target.Y * width) + target.X;
        world.SpawnObject(database, TortureRules.WheelObjectId, keeper, targetIndex).AutoPlaced = true;
        CreatureState victim = world.SpawnCreature(database, definition.CreatureId, keeper, target);
        Assert.True(TortureRules.TryStrap(new StateHookContext(world, database), victim, keeper, targetIndex));
        Assert.True(TortureRules.TryStrapAtCurrentDevice(new StateHookContext(world, database), victim));
        victim.StateEnteredTick = -1;
        CreatureState actor = world.SpawnCreature(database, definition.CreatureId, keeper, new TilePos(8, 4));
        actor.CurrentJob = JobType.Torture;
        actor.JobTileIndex = (actor.Tile.Y * width) + actor.Tile.X;
        actor.TortureTargetTile = targetIndex;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), actor, TortureRules.TorturerFacingState));
        actor.Heading = Bearing.Of(victim.PosX - actor.PosX, victim.PosY - actor.PosY);
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        var events = new ListEventSink();
        simulation.ObserveWith(events);
        return (simulation, actor, victim, events);
    }
}
