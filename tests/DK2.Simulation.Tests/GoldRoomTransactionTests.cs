// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

public sealed class GoldRoomTransactionTests
{
    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly TilePos Origin = new TilePos(2, 2);

    [Fact]
    public void FixedPassSharesUseTreasuryCountPlusOneAndNativeNewestFirstOrder()
    {
        (GameDatabase db, WorldState world) = Setup();
        TilePos older = new TilePos(5, 5), newer = new TilePos(9, 5);
        Store(db, world, older, 1);
        Store(db, world, newer, 2);
        int stored = -1;
        Trace trace = Run(db, world, context => stored = GoldStore.DepositRoomTransaction(context, Keeper, Origin, 10));
        Assert.Equal(10, stored);
        Assert.Equal(6, world.Tile(newer).GoldHeld);
        Assert.Equal(4, world.Tile(older).GoldHeld);
        Assert.Empty(world.Objects);
        Assert.Equal(new[] { "effect", "rng:2048", "effect", "rng:2048" }, trace.Order);
        Assert.Collection(trace.Effects,
            effect => AssertStoreEffect(effect, newer),
            effect => AssertStoreEffect(effect, older));
    }

    [Fact]
    public void ZeroQuotientKeepsTheWholePassOfferEvenWhenItOverDeposits_Dk2059()
    {
        (GameDatabase db, WorldState world) = Setup();
        TilePos older = new TilePos(5, 5), newer = new TilePos(9, 5);
        Store(db, world, older, 2);
        Store(db, world, newer, 3);
        world.Tile(newer).GoldHeld = 2999;
        world.Tile(older).GoldHeld = 2998;
        for (int y = 10; y < 15; y++)
        {
            for (int x = 12; x < 17; x++)
            {
                Store(db, world, new TilePos(x, y), 1, Dk2TerrainFixture.DungeonHeartTerrain);
            }
        }
        int stored = -1;
        Trace trace = Run(db, world, context => stored = GoldStore.DepositRoomTransaction(context, Keeper, Origin, 2));
        Assert.Equal(3, stored);
        Assert.Equal(3000, world.Tile(newer).GoldHeld);
        Assert.Equal(3000, world.Tile(older).GoldHeld);
        Assert.Equal(6000, GoldStore.Total(world, Keeper));
        Assert.All(RoomIndex.Build(world, db).Where(room => room.Definition.TypeId == RoomTypeId.DungeonHeart)
            .SelectMany(room => room.TileIndices), tile => Assert.Equal(0, world.TileAtIndex(tile).GoldHeld));
        Assert.Empty(world.Objects);
        Assert.Empty(trace.Order);
    }
    [Fact]
    public void RejectedSharesAreRetriedAndOnlyTheFinalRemainderFallsAtTheOriginalTile()
    {
        (GameDatabase db, WorldState world) = Setup();
        TilePos older = new TilePos(5, 5), newer = new TilePos(9, 5);
        Store(db, world, older, 1);
        Store(db, world, newer, 2);
        world.Tile(newer).GoldHeld = 3000;
        world.Tile(older).GoldHeld = 2998;
        ObjectState existing = FloorGold.Drop(world, db, world.TileIndex(Origin), 7)!;
        int stored = -1;
        Trace trace = Run(db, world, context => stored = GoldStore.DepositRoomTransaction(context, Keeper, Origin, 10));
        Assert.Equal(2, stored);
        Assert.Equal(3000, world.Tile(older).GoldHeld);
        Assert.Equal(3000, world.Tile(newer).GoldHeld);
        ObjectState overflow = Assert.Single(world.Objects, pile => pile.Id != existing.Id);
        Assert.Equal(7, existing.GoldHeld);
        Assert.Equal(8, overflow.GoldHeld);
        Assert.Equal(FloorGold.FloorGoldObjectId, overflow.ObjectTypeId);
        Assert.Equal(PlayerIds.Neutral, overflow.OwnerPlayerId);
        Assert.Equal(world.TileIndex(Origin), overflow.TileIndex);
        Assert.Equal(MiningSlots.AnyCell, overflow.Cell);
        Assert.False(FloorGoldLandingRules.HasPosition(overflow));
        Assert.Equal(0, overflow.PosZ);
        Assert.Equal(new[] { "message" }, trace.Order);
        Assert.Equal(PlayerMessageKind.RoomFull, Assert.Single(world.Messages.Entries).Kind);
    }

    [Theory]
    [InlineData(false, 10)]
    [InlineData(true, 0)]
    public void AHeartAcceptsGoldOnlyWhileItIsNotRuined(bool ruined, int expectedStored)
    {
        (GameDatabase db, WorldState world) = Setup();
        for (int y = 5; y < 10; y++)
        {
            for (int x = 5; x < 10; x++)
            {
                Store(db, world, new TilePos(x, y), 1, Dk2TerrainFixture.DungeonHeartTerrain);
                world.Tile(x, y).RoomRuined = ruined;
            }
        }
        int stored = -1;
        Run(db, world, context => stored = GoldStore.DepositRoomTransaction(context, Keeper, Origin, 10));
        Assert.Equal(expectedStored, stored);
        Assert.Equal(expectedStored, GoldStore.Total(world, Keeper));
        Assert.Equal(10 - expectedStored, FloorGold.OnTile(world, db, world.TileIndex(Origin)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(3, 2)]
    public void TreasuryCountByteOverflowSkipsAllStoresAndPreservesBothMessageRequests(int availability, int messages)
    {
        (GameDatabase db, WorldState world) = Setup(40);
        for (int i = 0; i < 255; i++)
        {
            Store(db, world, new TilePos(3 + i % 16 * 2, 3 + i / 16 * 2), i + 1);
        }
        for (int y = 35; y < 40; y++)
        {
            for (int x = 35; x < 40; x++)
            {
                Store(db, world, new TilePos(x, y), 256, Dk2TerrainFixture.DungeonHeartTerrain);
            }
        }
        world.SetAvailability(Keeper, AvailabilityKind.Room, (int)RoomTypeId.Treasury, availability);
        int stored = -1;
        Trace trace = Run(db, world, context => stored = GoldStore.DepositRoomTransaction(context, Keeper, Origin, 10));
        Assert.Equal(0, stored);
        Assert.Equal(0, GoldStore.Total(world, Keeper));
        Assert.Equal(10, Assert.Single(world.Objects).GoldHeld);
        Assert.Equal(messages, world.Messages.Entries.Count);
        Assert.Equal(messages, trace.Order.Count);
        if (availability == 3)
        {
            Assert.Equal(new[] { PlayerMessageKind.RoomNeeded, PlayerMessageKind.RoomFull },
                world.Messages.Entries.Select(message => message.Kind));
        }
    }

    [Fact]
    public void ZeroAmountDoesNothingEvenForAnUnsupportedOrigin()
    {
        (GameDatabase db, WorldState world) = Setup();
        Store(db, world, new TilePos(5, 5), 1);
        int stored = -1;
        Trace trace = Run(db, world, context => stored = GoldStore.DepositRoomTransaction(context, Keeper, default, 0));
        Assert.Equal(0, stored);
        Assert.Empty(world.Objects);
        Assert.Empty(trace.Order);
        Assert.Equal(0, GoldStore.Total(world, Keeper));
    }

    [Fact]
    public void ANegativeTransactionIsExplicitlyRejected()
    {
        (GameDatabase db, WorldState world) = Setup();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Run(db, world, context => GoldStore.DepositRoomTransaction(context, Keeper, new TilePos(2, 2), -1)));
        Assert.Empty(world.Objects);
    }

    /// <summary>DK2 credits a zero coordinate straight to the player's money and returns 0 (<c>0x004BA618</c>); ours, with
    /// money only in stores, stores it, drops nothing and returns 0 too.</summary>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    public void AZeroCoordinateIsACreditWithNoFloorPile_ReturningZeroAsDk2Does(int x, int y)
    {
        (GameDatabase db, WorldState world) = Setup();
        Store(db, world, new TilePos(5, 5), 1);
        int stored = -1;
        Run(db, world, context => stored = GoldStore.DepositRoomTransaction(context, Keeper, new TilePos(x, y), 10));
        Assert.Equal(0, stored);
        Assert.Equal(10, GoldStore.Total(world, Keeper));
        Assert.Empty(world.Objects);
    }

    private static void AssertStoreEffect(ViewEffectRequest effect, TilePos at)
    {
        Assert.Equal(60, effect.EffectId.Value);
        Assert.Equal(Keeper, effect.Owner);
        Assert.Equal(ViewEffectRequest.AtTileCentre(new EffectId(60), Keeper, at, new Fp32(0)), effect);
    }

    private static (GameDatabase Db, WorldState World) Setup(int size = 20)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(size, size),
            [PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Room, (int)RoomTypeId.Treasury, 0));
        return (db, world);
    }

    private static void Store(GameDatabase db, WorldState world, TilePos at, int order,
        byte terrain = Dk2TerrainFixture.TreasuryTerrain)
    {
        ref TileState tile = ref world.Tile(at);
        tile.TerrainId = terrain;
        tile.OwnerPlayerId = Keeper.Value;
        tile.Health = db.TerrainById(terrain).StartingHealth;
        tile.RoomListPosition = new RoomListPosition(order);
    }

    private static Trace Run(GameDatabase db, WorldState world, Action<SimulationContext> action)
    {
        var trace = new Trace();
        var simulation = new GameSimulation(db, world, new SimRandom(trace), [new Probe(action)]);
        simulation.ObserveWith(trace);
        simulation.Tick();
        return trace;
    }

    private sealed class Trace : IRandomAlgorithm, ISimulationEventSink
    {
        public List<string> Order { get; } = [];
        public List<ViewEffectRequest> Effects { get; } = [];
        public int NextInt(int exclusiveMax)
        {
            Order.Add($"rng:{exclusiveMax}");
            return 0;
        }
        public void HashInto(ref Hash64 hash) { }
        public void Emit(in SimEvent simEvent)
        {
            if (simEvent.EffectRequest is ViewEffectRequest effect)
            {
                Effects.Add(effect);
                Order.Add("effect");
            }
            else if (simEvent.Kind == "room_message")
            {
                Order.Add("message");
            }
        }
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _action;
        public Probe(Action<SimulationContext> action)
        {
            _action = action;
        }
        public string Name { get { return "gold-room-transaction-test"; } }
        public void Execute(SimulationContext context)
        {
            _action(context);
        }
    }
}
