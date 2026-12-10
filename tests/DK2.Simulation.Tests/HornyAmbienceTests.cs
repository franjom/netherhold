// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary><c>Creature_Update</c>'s early <c>random(20)</c> for a Horny creature once its keeper's finale has
/// started (Creature.cpp 1555, <c>0x00488F13</c>; ADR-0675).</summary>
public sealed class HornyAmbienceTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const int Turns = 5;

    /// <summary>One draw a turn for a Horny creature of a keeper whose finale bit is set, in any state
    /// but 233; none without the bit, in 233, or for a creature that is not Horny.</summary>
    [Theory]
    [InlineData(true, true, CreatureStateMachine.Idle, Turns)]
    [InlineData(false, true, CreatureStateMachine.Idle, 0)]
    [InlineData(true, false, CreatureStateMachine.Idle, 0)]
    [InlineData(true, true, 233, 0)]
    public void AHornyCreatureDrawsOnceATurnAfterTheFinaleStarts(bool started, bool horny, int state, int draws)
    {
        GameSimulation with = Run(started, horny, state);
        GameSimulation without = Run(started: false, horny: false, state);
        for (int t = 0; t < Turns; t++) { with.Tick(); without.Tick(); }

        var expected = new Dk2Lcg(((Dk2Lcg)without.Rng.Algorithm).Seed);
        for (int i = 0; i < draws; i++)
        {
            expected.NextInt(20);
        }

        Assert.Equal(expected.Seed, ((Dk2Lcg)with.Rng.Algorithm).Seed);
    }

    private static GameSimulation Run(bool started, bool horny, int state)
    {
        CreatureDef reaper = Dk2TerrainFixture.Goblin() with
        {
            CreatureId = 100, Flags = horny ? CreatureFlags.IsHorny : Dk2TerrainFixture.Goblin().Flags,
        };
        GameDatabase db = Dk2TerrainFixture.Database([reaper]);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        CreatureState c = world.SpawnCreature(db, 100, Keeper, new TilePos(4, 4));
        Dk2TerrainFixture.SetKnownIdentities(world);
        c.Dk2StateId = state;
        if (started)
        {
            world.Player(Keeper).Finale.Flags = FinaleRules.SequenceStarted;
        }

        return new GameSimulation(db, world, new SimRandom(new Dk2Lcg(42)), [new CreatureStatusSystem()]);
    }

    /// <summary>Draws in order with their bounds; any draw past the script answers its highest value.</summary>
    private sealed class Scripted : IRandomAlgorithm
    {
        private readonly Queue<int> _draws;
        public readonly List<int> Bounds = [];

        public Scripted(params int[] draws)
        {
            _draws = new Queue<int>(draws);
        }

        public int NextInt(int exclusiveMax)
        {
            Bounds.Add(exclusiveMax);
            return _draws.Count > 0 ? _draws.Dequeue() : exclusiveMax - 1;
        }

        public void HashInto(ref Hash64 hash) { }
    }

    /// <summary>A Reaper standing in a Treasury (5..7, 5) with store gold on (5,5), (7,5) and, out of reach,
    /// (10,5); the Treasury's <c>+0x423</c> effect is <paramref name="effect"/>.</summary>
    private static (GameSimulation Sim, ListEventSink Sink, WorldState World) TreasuryRun(Scripted rng, int state = CreatureStateMachine.Idle,
        ushort effect = 35, int standX = 6, bool column = false)
    {
        CreatureDef reaper = Dk2TerrainFixture.Goblin() with { CreatureId = 100, Flags = CreatureFlags.IsHorny };
        GameDatabase basis = Dk2TerrainFixture.Database([reaper]);
        var db = new GameDatabase(basis.Terrain.Values,
            basis.Rooms.Values.Select(r => r.TypeId == RoomTypeId.Treasury ? r with { CreatedObjectEffectId = effect } : r),
            basis.Creatures.Values, basis.Variables, basis.KeeperSpells.Values, objects: basis.Objects.Values, shots: basis.Shots.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        TerrainDef treasury = db.TerrainById(Dk2TerrainFixture.TreasuryTerrain);
        foreach (int x in new[] { 5, 6, 7, 10 })
        {
            ref TileState tile = ref world.Tile(x, 5);
            tile.TerrainId = treasury.TerrainId;
            tile.OwnerPlayerId = Keeper;
            tile.Health = treasury.StartingHealth;
        }
        world.Tile(5, 5).GoldHeld = 500;
        world.Tile(7, 5).GoldHeld = 1;
        world.Tile(10, 5).GoldHeld = 900;
        if (column)
        {
            // A second pile in column 5 tells x outer from y outer: (5,6) comes before (7,5) only then.
            ref TileState below = ref world.Tile(5, 6);
            below.TerrainId = treasury.TerrainId;
            below.OwnerPlayerId = Keeper;
            below.Health = treasury.StartingHealth;
            below.GoldHeld = 50;
        }
        CreatureState c = world.SpawnCreature(db, 100, Keeper, new TilePos(standX, 5));
        Dk2TerrainFixture.SetKnownIdentities(world);
        c.Dk2StateId = state;
        world.Player(Keeper).Finale.Flags = FinaleRules.SequenceStarted;
        var sim = new GameSimulation(db, world, new SimRandom(rng), [new CreatureStatusSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick();
        return (sim, sink, world);
    }

    /// <summary><c>0x004F48E0</c>, reached through the room response before the ambience draw: one
    /// <c>random(100)</c> per store pile in the 7 x 7 box, x outer and y inner, and below 10 the Treasury's
    /// <c>+0x423</c> effect above that pile for the room's owner.</summary>
    [Fact]
    public void AReaperInATreasuryDrawsOncePerPileInReachBeforeItsAmbience()
    {
        var rng = new Scripted(10, 9, 10, 5);
        (_, ListEventSink sink, WorldState world) = TreasuryRun(rng, column: true);

        Assert.Equal([100, 100, 100, 20], rng.Bounds);   // (5,5), (5,6), (7,5), then Creature.cpp 1555
        ViewEffectRequest effect = Assert.Single(sink.Events, e => e.EffectRequest is not null).EffectRequest!.Value;
        Assert.Equal(35, effect.EffectId.Value);
        Assert.Equal(Keeper, effect.Owner.Value);
        Assert.Equal(new TilePos(5, 6), effect.Tile);
        Assert.Equal(Fp32.One + 1068, effect.Height.Raw);   // floor plus Gold Pile 1's Height
        Assert.Equal(500, world.Tile(5, 5).GoldHeld);
    }

    /// <summary>The room response comes before the state-233 test (<c>0x00488ED7</c>, <c>0x00488EEE</c>); a
    /// Treasury whose <c>+0x423</c> is 0 draws nothing; a creature off every room draws only its ambience.</summary>
    [Theory]
    [InlineData(233, 35, 6, new[] { 100, 100 })]
    [InlineData(CreatureStateMachine.Idle, 0, 6, new[] { 20 })]
    [InlineData(CreatureStateMachine.Idle, 35, 4, new[] { 20 })]
    public void TheRoomResponseRunsInState233AndOnlyOnARoomWithAnEffect(int state, int effect, int standX, int[] bounds)
    {
        var rng = new Scripted();
        TreasuryRun(rng, state, (ushort)effect, standX);
        Assert.Equal(bounds, rng.Bounds);
    }

    /// <summary><c>0x004E8179</c>: a Reaper in a Workshop halves its steam and smoke countdowns and divides
    /// the lava spill's by 8; the lava bubbling's is left, and nothing is drawn but the ambience.</summary>
    [Fact]
    public void AReaperInAWorkshopShortensItsEffectCountdowns()
    {
        CreatureDef reaper = Dk2TerrainFixture.Goblin() with { CreatureId = 100, Flags = CreatureFlags.IsHorny };
        GameDatabase db = Dk2TerrainFixture.Database([reaper]);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        TerrainDef workshop = db.TerrainById(Dk2TerrainFixture.WorkshopTerrain);
        for (int x = 5; x <= 7; x++)
        {
            ref TileState tile = ref world.Tile(x, 5);
            tile.TerrainId = workshop.TerrainId;
            tile.OwnerPlayerId = Keeper;
            tile.Health = workshop.StartingHealth;
        }
        RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(new TilePos(5, 5)))!;
        ref TileState timers = ref world.TileAtIndex(room.TileIndices[0]);
        (timers.WorkshopSteamTimer, timers.WorkshopSmokeTimer, timers.WorkshopLavaSpillTimer, timers.WorkshopLavaBubblingTimer) = (9, 7, 20, 13);
        CreatureState c = world.SpawnCreature(db, 100, Keeper, new TilePos(6, 5));
        Dk2TerrainFixture.SetKnownIdentities(world);
        c.Dk2StateId = CreatureStateMachine.Idle;
        world.Player(Keeper).Finale.Flags = FinaleRules.SequenceStarted;
        var rng = new Scripted();
        new GameSimulation(db, world, new SimRandom(rng), [new CreatureStatusSystem()]).Tick();

        ref TileState after = ref world.TileAtIndex(room.TileIndices[0]);
        Assert.Equal((4, 3, 2, 13), (after.WorkshopSteamTimer, after.WorkshopSmokeTimer, after.WorkshopLavaSpillTimer, after.WorkshopLavaBubblingTimer));
        Assert.Equal([20], rng.Bounds);
    }
}
