// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

public class TutorialTileHighlightTests
{
    [Fact]
    public void AnIndefiniteRectangleIsInclusiveAndOnlyTheScriptClearsIt()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        Run(db, world, 1, true, 0);
        Assert.True(world.TileHighlights.Contains(new TilePos(2, 3)));
        Assert.True(world.TileHighlights.Contains(new TilePos(3, 4)));
        Assert.False(world.TileHighlights.Contains(new TilePos(4, 4)));
        Assert.Equal(-1, world.TileHighlights.Slots[0].RemainingTicks);
        new GameSimulation(db, world, 1, []).Run(20);
        Assert.True(world.TileHighlights.Contains(new TilePos(2, 3)));
        Run(db, world, 1, false, 0);
        Assert.False(world.TileHighlights.HasActive);
    }

    [Theory]
    [InlineData(2, 8)]
    [InlineData(1, 4)]
    [InlineData(-2, 20)]
    public void FiniteDurationsAreSecondsAndNegativeDurationsRemain(int durationSeconds, int ticks)
    {
        (GameDatabase? db, WorldState? world) = Setup();
        Run(db, world, 1, true, durationSeconds);
        var sim = new GameSimulation(db, world, 1, []);
        sim.Run(ticks - 1);
        Assert.True(world.TileHighlights.HasActive);
        sim.Tick();
        Assert.Equal(durationSeconds < 0, world.TileHighlights.HasActive);
    }

    [Fact]
    public void ExpirationPrecedesTheTurnsTriggerActions()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        var sim = new GameSimulation(db, world, 1, [], new TriggerTree([Record(1, true, 1) with { RepeatCount = 1 }], 0xFFFF));
        sim.Tick();
        Assert.Equal(4, world.TileHighlights.Slots[0].RemainingTicks);
        sim.Run(4);
        Assert.False(world.TileHighlights.HasActive);
    }

    [Fact]
    public void FourSlotsChooseTheFirstFreeOrMatchingEntryAndClearOnlyOneMatch()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        for (byte id = 1; id <= 5; id++)
        {
            Run(db, world, id, true, 0);
        }

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, world.TileHighlights.Slots.ToArray().Select(s => s.ActionPoint.Value));
        Run(db, world, 2, false, 0);
        Run(db, world, 4, true, 0);
        Assert.Equal(new byte[] { 1, 4, 3, 4 }, world.TileHighlights.Slots.ToArray().Select(s => s.ActionPoint.Value));
        Run(db, world, 4, false, 0);
        Assert.Equal(new byte[] { 1, 0, 3, 4 }, world.TileHighlights.Slots.ToArray().Select(s => s.ActionPoint.Value));
    }

    [Fact]
    public void AnUnknownActionPointRetainsTheSlotsPreviousRectangle()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        Run(db, world, 1, true, 0); Run(db, world, 1, false, 0); Run(db, world, 99, true, 0);
        Assert.Equal(new ActionPointId(99), world.TileHighlights.Slots[0].ActionPoint);
        Assert.True(world.TileHighlights.Contains(new TilePos(2, 3)));
    }

    [Fact]
    public void RectanglesAndCountdownsAreHashedAndSurviveSaveRestore()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        var sim = new GameSimulation(db, world, 1, []);
        ulong before = sim.StateHash();
        Run(db, world, 1, true, 3); Run(db, world, 2, true, 0);
        Assert.NotEqual(before, sim.StateHash());
        sim.Tick();
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        Assert.Equal(world.TileHighlights.Slots.ToArray(), restored.World.TileHighlights.Slots.ToArray());
        sim.Run(11); restored.Run(11);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        Assert.Equal(ActionPointId.None, restored.World.TileHighlights.Slots[0].ActionPoint);
        Assert.Equal(new ActionPointId(2), restored.World.TileHighlights.Slots[1].ActionPoint);
    }

    [Fact]
    public void Action16IsPerformedAsTheWorldActionItIs()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var record = new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8], Type = 16, TriggerId = 0xFFFF,
            Parameters = new Dictionary<string, long> { ["ActionPointId"] = 1, ["Available"] = 1, ["Value"] = 0 },
        };
        var tree = new TriggerTree([record], 0xFFFF);
        TriggerRunResult result = new TriggerExecutor(tree, world.Triggers, world, db).Run(1);
        Assert.Empty(result.Partial);
    }

    private static (GameDatabase, WorldState) Setup()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        ThingProjection.Place(world, db, Enumerable.Range(1, 5).Select(id => new ActionPointThing(new byte[24])
        { ActionPointId = (byte)id, StartX = 2, StartY = 3, EndX = 3, EndY = 4, Name = "test" }));
        return (db, world);
    }

    private static ActionTriggerRecord Record(byte id, bool enabled, int durationSeconds)
    {
        return new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8],
            Type = 16,
            TriggerId = 0xFFFF,
            Parameters = new Dictionary<string, long> { ["ActionPointId"] = id, ["Available"] = enabled ? 1 : 0, ["Value"] = durationSeconds },
        };
    }

    private static void Run(GameDatabase db, WorldState world, byte id, bool enabled, int durationSeconds)
    {
        new TriggerExecutor(new TriggerTree([Record(id, enabled, durationSeconds)], 0xFFFF), world.Triggers, world, db).Run(1);
    }
}
