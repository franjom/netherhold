// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text.Json;
using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Players;

namespace DK2.Behavior.Tests;

public sealed class PlayerMiningDiagnosticsTests
{
    private sealed class WaitController : IPlayerController
    {
        public WaitController() { }

        public PlayerDecision Decide(PlayerObservation observation)
        {
            return new PlayerDecision([], 4, "wait");
        }
    }

    private static readonly PlayerId Self = PlayerObservationTests.Viewer;
    private const PlayerTileFlags Floor = PlayerTileFlags.Known;
    private const PlayerTileFlags Earth = Floor | PlayerTileFlags.Solid | PlayerTileFlags.Diggable;
    private const PlayerTileFlags Gold = Earth | PlayerTileFlags.GoldSeam;

    private static PlayerObservation View(params PlayerTile[] tiles)
    {
        return new PlayerObservation
        {
            Stamp = new PlayerStamp(PlayerObservationTests.Run, Self, new GameTick(0), new PlayerRevision(1)),
            Tiles = new PlayerTileGrid(tiles.Length, 1, tiles),
        };
    }

    private static PlayerTile Tile(PlayerTileFlags flags, byte owner = PlayerIds.Unowned)
    {
        return new PlayerTile(flags, new PlayerId(owner), default);
    }

    private static (WorldState World, PlayerRunDiagnostics Diagnostics) Fixture()
    {
        (GameDatabase database, WorldState world) = WorldWithStorage();
        return (world, new PlayerRunDiagnostics(database, Self, sampleEveryTicks: 1));
    }

    private static (GameDatabase Database, WorldState World) WorldWithStorage()
    {
        (GameDatabase database, WorldState world) = PlayerObservationTests.World();
        RoomDef treasury = database.Room(RoomTypeId.Treasury);
        RoomDef lair = treasury with { RoomId = (byte)RoomTypeId.Lair, TerrainId = 9 };
        database = new GameDatabase(database.Terrain.Values, [treasury, lair], database.Creatures.Values,
            database.Variables, database.KeeperSpells.Values, database.Objects.Values);
        world.Tile(PlayerObservationTests.OwnFloor).TerrainId = PlayerObservationTests.Treasury;
        return (database, world);
    }

    private static JsonElement Mining(PlayerRunDiagnostics diagnostics)
    {
        return JsonSerializer.SerializeToElement(diagnostics.Summary([])).GetProperty("mining");
    }

    [Fact]
    public void MarkedGoldWithoutAnActualMinerIsReportedBeforeAndAfterOpening()
    {
        (GameDatabase database, WorldState world) = PlayerObservationTests.World();
        var diagnostics = new PlayerRunDiagnostics(database, Self, sampleEveryTicks: 1);
        CreatureState imp = world.SpawnCreature(database, PlayerObservationTests.Imp, Self, new TilePos(1, 1));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold | PlayerTileFlags.Tagged)));
        diagnostics.AfterTick(world, new GameTick(1));
        diagnostics.AfterTick(world, new GameTick(2));
        imp.Dk2StateId = ImpStates.For(TileWorkKind.MineGold).Work;
        diagnostics.AfterTick(world, new GameTick(3));
        imp.InHand = true;
        diagnostics.AfterTick(world, new GameTick(4));
        imp.InHand = false;
        imp.Dk2StateId = 1;
        diagnostics.AfterTick(world, new GameTick(5));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(6));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile((Gold | PlayerTileFlags.Tagged) & ~PlayerTileFlags.Known)));
        diagnostics.AfterTick(world, new GameTick(7));

        JsonElement mining = Mining(diagnostics);
        Assert.Equal(4, mining.GetProperty("marked_unworked_gold_ticks").GetInt64());
        Assert.Equal(2, mining.GetProperty("post_opening_marked_unworked_gold_ticks").GetInt64());
    }

    [Fact]
    public void CountsEveryIdleTickAgainstLatestObservationIncludingLongUnmarkedTunnel()
    {
        (WorldState world, PlayerRunDiagnostics diagnostics) = Fixture();
        PlayerTile[] tiles = [Tile(Floor, Self.Value), .. Enumerable.Repeat(Tile(Earth), 60), Tile(Gold)];
        diagnostics.AfterTick(world, new GameTick(1));
        diagnostics.Observe(View(tiles));
        for (int tick = 2; tick <= 8; tick++)
        {
            diagnostics.AfterTick(world, new GameTick(tick));
        }

        JsonElement mining = Mining(diagnostics);
        Assert.Equal(7, mining.GetProperty("total_reachable_gold_ticks").GetInt64());
        Assert.Equal(7, mining.GetProperty("idle_gold_ticks").GetInt64());
        Assert.Equal(7, mining.GetProperty("longest_idle_gold_span").GetInt64());
        Assert.True(mining.GetProperty("never_started_mining").GetBoolean());
        Assert.Equal(0, mining.GetProperty("post_opening_idle_gold_ticks").GetInt64());
        Assert.Equal(7, diagnostics.Samples[^1].IdleGoldTicks);
    }

    [Fact]
    public void FullStorageBreaksIdleSpansAndSpendingReopensIdleWithoutASecondObservation()
    {
        (GameDatabase database, WorldState world) = WorldWithStorage();
        var diagnostics = new PlayerRunDiagnostics(database, Self, sampleEveryTicks: 1);
        TilePos treasury = PlayerObservationTests.OwnFloor;
        int capacity = GoldStore.Capacity(database, world.Tile(treasury));
        Assert.True(capacity > 1);
        world.Tile(PlayerObservationTests.HiddenRoom).TerrainId = PlayerObservationTests.Treasury;
        world.Tile(treasury).GoldHeld = capacity - 1;
        CreatureState imp = world.SpawnCreature(database, PlayerObservationTests.Imp, Self, treasury);
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(1));
        world.Tile(treasury).GoldHeld = capacity;
        diagnostics.AfterTick(world, new GameTick(2));
        imp.Dk2StateId = ImpStates.For(TileWorkKind.MineGold).Work;
        diagnostics.AfterTick(world, new GameTick(3));
        imp.Dk2StateId = 1;
        diagnostics.AfterTick(world, new GameTick(4));
        world.Tile(treasury).GoldHeld = capacity - 1;
        diagnostics.AfterTick(world, new GameTick(5));

        JsonElement mining = Mining(diagnostics);
        Assert.Equal(5, mining.GetProperty("total_reachable_gold_ticks").GetInt64());
        Assert.Equal(2, mining.GetProperty("idle_gold_ticks").GetInt64());
        Assert.Equal(1, mining.GetProperty("longest_idle_gold_span").GetInt64());
        Assert.Equal(3, mining.GetProperty("full_storage_gold_ticks").GetInt64());
        Assert.Equal(2, mining.GetProperty("post_opening_full_storage_gold_ticks").GetInt64());
        Assert.Equal(1, mining.GetProperty("post_opening_idle_gold_ticks").GetInt64());
        Assert.Equal(1, mining.GetProperty("longest_post_opening_idle_gold_span").GetInt64());
    }

    [Fact]
    public void ReachableUnmarkedGoldWithNoStorageDoesNotCountAsIdle()
    {
        (GameDatabase database, WorldState world) = PlayerObservationTests.World();
        var diagnostics = new PlayerRunDiagnostics(database, Self, sampleEveryTicks: 1);
        diagnostics.AfterTick(world, new GameTick(1));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(2));

        JsonElement mining = Mining(diagnostics);
        Assert.Equal(1, mining.GetProperty("total_reachable_gold_ticks").GetInt64());
        Assert.Equal(0, mining.GetProperty("idle_gold_ticks").GetInt64());
        Assert.Equal(2, mining.GetProperty("full_storage_gold_ticks").GetInt64());
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("rock")]
    [InlineData("water")]
    [InlineData("lava")]
    [InlineData("hostile")]
    [InlineData("locked")]
    [InlineData("enemy-door")]
    [InlineData("threat")]
    [InlineData("trap")]
    public void ExcludesGoldBehindObservableBarriers(string barrier)
    {
        (WorldState world, PlayerRunDiagnostics diagnostics) = Fixture();
        PlayerTile middle = barrier switch
        {
            "unknown" => Tile(0),
            "rock" => Tile(Floor | PlayerTileFlags.Solid),
            "water" => Tile(Floor | PlayerTileFlags.Water),
            "lava" => Tile(Floor | PlayerTileFlags.Lava),
            "hostile" => Tile(Floor, 4),
            _ => Tile(Earth),
        };
        PlayerObservation basic = View(Tile(Floor, Self.Value), middle, Tile(Gold));
        var observation = new PlayerObservation
        {
            Stamp = basic.Stamp,
            Tiles = basic.Tiles,
            Doors = barrier is "locked" or "enemy-door"
                ? [new PlayerVisibleDoor(new TilePos(1, 0), 1, barrier == "locked" ? Self : new PlayerId(4), barrier == "locked")]
                : [],
            Things = barrier == "threat"
                ? [new PlayerVisibleThing(new PlayerThingHandle(new PlayerRevision(1), 1), PlayerThingKind.Creature,
                    new TilePos(1, 0), new PlayerId(4), PlayerThingActions.None, new CreatureTypeId(2))]
                : [],
            EnemyTraps = barrier == "trap" ? [new PlayerVisibleTrap(new TilePos(1, 0), 1, new PlayerId(4), 0)] : [],
        };
        diagnostics.Observe(observation);
        diagnostics.AfterTick(world, new GameTick(1));
        Assert.Equal(0, Mining(diagnostics).GetProperty("total_reachable_gold_ticks").GetInt64());
        Assert.Equal(0, diagnostics.Samples[^1].IdleGoldTicks);
    }

    [Fact]
    public void TaggedGoldSuppressesIdleUntilANewObservationShowsItUnmarked()
    {
        (WorldState world, PlayerRunDiagnostics diagnostics) = Fixture();
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold | PlayerTileFlags.Tagged)));
        diagnostics.AfterTick(world, new GameTick(1));
        diagnostics.AfterTick(world, new GameTick(2));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(3));
        JsonElement mining = Mining(diagnostics);
        Assert.Equal(3, mining.GetProperty("total_reachable_gold_ticks").GetInt64());
        Assert.Equal(1, mining.GetProperty("idle_gold_ticks").GetInt64());
    }

    [Theory]
    [InlineData("neutral")]
    [InlineData("own-unlocked-door")]
    [InlineData("corpse")]
    [InlineData("downed")]
    [InlineData("far-threat")]
    public void ReachabilityKeepsObservableSafeRoutes(string safe)
    {
        (WorldState world, PlayerRunDiagnostics diagnostics) = Fixture();
        PlayerObservation basic = View(Tile(Floor, Self.Value), Tile(Earth,
            safe == "neutral" ? PlayerIds.Neutral : PlayerIds.Unowned), Tile(Gold));
        var observation = new PlayerObservation
        {
            Stamp = basic.Stamp,
            Tiles = basic.Tiles,
            Doors = safe == "own-unlocked-door" ? [new PlayerVisibleDoor(new TilePos(1, 0), 1, Self, false)] : [],
            Things = safe is "corpse" or "downed" or "far-threat"
                ? [new PlayerVisibleThing(new PlayerThingHandle(new PlayerRevision(1), 1), PlayerThingKind.Creature,
                    safe == "far-threat" ? new TilePos(20, 0) : new TilePos(1, 0), new PlayerId(4),
                    PlayerThingActions.None, new CreatureTypeId(2))
                {
                    IsCorpse = safe == "corpse",
                    Level = 1,
                    Petals = safe == "downed" ? 1 : 6,
                }]
                : [],
        };
        diagnostics.Observe(observation);
        diagnostics.AfterTick(world, new GameTick(1));
        Assert.Equal(1, Mining(diagnostics).GetProperty("idle_gold_ticks").GetInt64());
    }

    [Fact]
    public void NoGoldOrNoOwnFloorDoesNotCountAndBreaksAnIdleSpan()
    {
        (WorldState world, PlayerRunDiagnostics diagnostics) = Fixture();
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(1));
        diagnostics.AfterTick(world, new GameTick(2));
        diagnostics.Observe(View(Tile(Floor), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(3));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Floor)));
        diagnostics.AfterTick(world, new GameTick(4));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(5));
        Assert.Equal(3, Mining(diagnostics).GetProperty("idle_gold_ticks").GetInt64());
        Assert.Equal(2, Mining(diagnostics).GetProperty("longest_idle_gold_span").GetInt64());
    }

    [Fact]
    public void CoordinatorAccountsForTheDeliveredObservationUntilTheNextDecision()
    {
        (GameDatabase database, WorldState world) = WorldWithStorage();
        var seam = new TilePos(2, 1);
        world.Tile(seam).TerrainId = PlayerObservationTests.Gold;
        var coordinator = new PlayerRunCoordinator(database,
            new PlayerRunOptions(new WaitController(), Self, PlayerObservationTests.Run));
        coordinator.AfterTick(world, new GameTick(1));
        Assert.Equal(0, Mining(coordinator.Diagnostics).GetProperty("idle_gold_ticks").GetInt64());
        world.Tile(seam).TerrainId = PlayerObservationTests.DirtPath;
        for (int tick = 2; tick <= 5; tick++) { coordinator.AfterTick(world, new GameTick(tick)); }
        Assert.Equal(4, Mining(coordinator.Diagnostics).GetProperty("idle_gold_ticks").GetInt64());
        coordinator.AfterTick(world, new GameTick(6));
        Assert.Equal(4, Mining(coordinator.Diagnostics).GetProperty("total_reachable_gold_ticks").GetInt64());
    }

    [Fact]
    public void ActualMiningStartsOpeningAndBreaksIdleSpansWithoutReobserving()
    {
        (GameDatabase database, WorldState world) = WorldWithStorage();
        var diagnostics = new PlayerRunDiagnostics(database, Self, sampleEveryTicks: 1);
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        CreatureState imp = world.SpawnCreature(database, PlayerObservationTests.Imp, Self, new TilePos(1, 1));
        diagnostics.AfterTick(world, new GameTick(1));
        diagnostics.AfterTick(world, new GameTick(2));
        imp.Dk2StateId = ImpStates.For(TileWorkKind.MineGold).Work;
        diagnostics.AfterTick(world, new GameTick(3));
        imp.Dk2StateId = 1;
        diagnostics.AfterTick(world, new GameTick(4));
        diagnostics.AfterTick(world, new GameTick(5));
        diagnostics.AfterTick(world, new GameTick(6));
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold | PlayerTileFlags.Tagged)));
        diagnostics.AfterTick(world, new GameTick(7));
        JsonElement mining = Mining(diagnostics);
        Assert.False(mining.GetProperty("never_started_mining").GetBoolean());
        Assert.Equal(3, mining.GetProperty("first_mining_tick").GetInt64());
        Assert.Equal(7, mining.GetProperty("total_reachable_gold_ticks").GetInt64());
        Assert.Equal(5, mining.GetProperty("idle_gold_ticks").GetInt64());
        Assert.Equal(3, mining.GetProperty("longest_idle_gold_span").GetInt64());
        Assert.Equal(5, mining.GetProperty("post_opening_reachable_gold_ticks").GetInt64());
        Assert.Equal(3, mining.GetProperty("post_opening_idle_gold_ticks").GetInt64());
        Assert.Equal(3, mining.GetProperty("longest_post_opening_idle_gold_span").GetInt64());
    }

    [Theory]
    [InlineData("held")]
    [InlineData("possessed")]
    [InlineData("fighter")]
    [InlineData("enemy")]
    [InlineData("dead")]
    [InlineData("turning")]
    public void OnlyAnOwnLivingUnheldUnpossessedWorkerInMiningWorkCounts(string other)
    {
        (GameDatabase database, WorldState world) = WorldWithStorage();
        var diagnostics = new PlayerRunDiagnostics(database, Self, sampleEveryTicks: 1);
        CreatureState creature = world.SpawnCreature(database,
            other == "fighter" ? PlayerObservationTests.Fighter : PlayerObservationTests.Imp,
            other == "enemy" ? new PlayerId(4) : Self, new TilePos(1, 1));
        creature.Dk2StateId = other == "turning" ? ImpStates.For(TileWorkKind.MineGold).Entry : ImpStates.For(TileWorkKind.MineGold).Work;
        creature.InHand = other == "held";
        creature.Possessed = other == "possessed";
        if (other == "dead") { creature.Health = 0; }
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(1));
        Assert.Equal(1, Mining(diagnostics).GetProperty("idle_gold_ticks").GetInt64());
        Assert.True(Mining(diagnostics).GetProperty("never_started_mining").GetBoolean());
    }

    [Fact]
    public void ObservationAndTickAccountingDoNotMutateTheWorldAndWriteCumulativeTsv()
    {
        (GameDatabase database, WorldState world) = WorldWithStorage();
        world.Player(Self).GoldMined = 123;
        var simulation = new GameSimulation(database, world, 1, []);
        ulong before = simulation.StateHash();
        var diagnostics = new PlayerRunDiagnostics(database, Self, sampleEveryTicks: 1);
        diagnostics.Observe(View(Tile(Floor, Self.Value), Tile(Gold)));
        diagnostics.AfterTick(world, new GameTick(1));
        diagnostics.AfterTick(world, new GameTick(2));
        Assert.Equal(before, simulation.StateHash());
        string directory = Path.Combine(Path.GetTempPath(), "dk2-mining-diagnostics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        diagnostics.Write(directory, []);
        string[] lines = File.ReadAllLines(Path.Combine(directory, PlayerRunDiagnostics.MetricsFile));
        string[] headings = lines[0].Split('\t');
        string[] values = lines[^1].Split('\t');
        Assert.Equal(headings.Length, values.Length);
        Assert.Equal("0", values[Array.IndexOf(headings, "marked_unworked_gold_ticks")]);
        Assert.Equal("0", values[Array.IndexOf(headings, "post_opening_marked_unworked_gold_ticks")]);
        Assert.Equal("2", values[Array.IndexOf(headings, "idle_gold_ticks")]);
        Assert.Equal("2", values[Array.IndexOf(headings, "total_reachable_gold_ticks")]);
        Assert.Equal("1", values[Array.IndexOf(headings, "never_started_mining")]);
        Assert.Equal("0", values[Array.IndexOf(headings, "post_opening_idle_gold_ticks")]);
        Assert.Equal("0", values[Array.IndexOf(headings, "full_storage_gold_ticks")]);
        Assert.Equal("0", values[Array.IndexOf(headings, "post_opening_full_storage_gold_ticks")]);
        Assert.Equal("123", values[Array.IndexOf(headings, "gold_released")]);
        Assert.Equal(123, Mining(diagnostics).GetProperty("gold_released").GetInt32());
    }
}
