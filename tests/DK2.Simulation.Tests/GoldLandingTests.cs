// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text.Json;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class GoldLandingTests
{
    private static readonly PlayerId Keeper = PlayerIds.FirstKeeper;
    private static readonly TilePos Destination = new TilePos(2, 2);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APointerDropMergesIntoAnOffCentreMiningPileAndSurvivesRestoration(bool restore)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, Keeper.Value]);
        int index = Destination.Y * world.Width + Destination.X;
        ObjectState target = Dk2TerrainFixture.PutDown(world, database, index, 2, 1800)!;
        ObjectState incoming = FloorGold.Drop(world, database, index + 1, 500)!;
        var simulation = new GameSimulation(database, world, 42, [new HandSystem(), new ObjectMovementSystem()]);
        var sink = new ListEventSink();
        simulation.ObserveWith(sink);
        simulation.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, incoming.Id)));
        // Lifting loose gold floats its amount where it lay (0x004C0DDA).
        ViewEffectRequest shown = Assert.Single(sink.Events, e => e.EffectRequest?.Amount.HasValue == true).EffectRequest!.Value;
        Assert.Equal((500, new TilePos(Destination.X + 1, Destination.Y)), ((int)shown.Amount!, shown.Tile));
        if (restore)
        {
            simulation = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, [new HandSystem(), new ObjectMovementSystem()]);
        }

        var point = new FpPosition2(new Fp32(Destination.X * Fp32.One + 0xD54),
            new Fp32(Destination.Y * Fp32.One + 0x2AA));
        var command = new DropCommand(Keeper, Destination, Position: point);
        command = JsonSerializer.Deserialize<DropCommand>(JsonSerializer.Serialize(command))!;

        simulation.Tick(InputFrame.Of(command));
        Assert.Equal(2, simulation.World.Objects.Count);
        simulation.Run(2);

        ObjectState merged = Assert.Single(simulation.World.Objects);
        Assert.Equal(target.Id, merged.Id);
        Assert.Equal(2300, merged.GoldHeld);
    }

    [Theory]
    [InlineData(0x2AA, 0x2AA, true)]
    [InlineData(0x800, 0x800, true)]
    [InlineData(0xD54, 0xD54, true)]
    [InlineData(0x2AA, 0x800, false)]
    public void FloorLandingMergesOnlyWithinItsCellAndMakesTheGoldNeutral(int offsetX, int offsetY, bool merges)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, Keeper.Value]);
        int tile = world.TileIndex(Destination);
        ObjectState existing = FloorGold.Drop(world, database, tile, 1800)!;
        existing.OwnerPlayerId = Keeper.Value;
        existing.ProcessState = 16;
        existing.PosX = Destination.X * Fp32.One + offsetX;
        existing.PosY = Destination.Y * Fp32.One + offsetX;
        ObjectState incoming = world.SpawnObject(database, 2, Keeper, tile);
        incoming.GoldHeld = 500;
        incoming.PosX = Destination.X * Fp32.One + offsetX;
        incoming.PosY = Destination.Y * Fp32.One + offsetY;
        var simulation = new GameSimulation(database, world, 42, [new LandPile(incoming)]);

        simulation.Tick();

        Assert.Equal(merges ? 1 : 2, world.Objects.Count);
        Assert.Same(existing, world.ObjectById(existing.Id));
        Assert.Equal(merges ? 2300 : 1800, existing.GoldHeld);
        Assert.Equal(merges ? PlayerIds.Neutral : Keeper.Value, existing.OwnerPlayerId);
        if (merges)
        {
            Assert.Null(world.ObjectById(incoming.Id));
        }
        else
        {
            Assert.Same(incoming, world.ObjectById(incoming.Id));
            Assert.Equal(500, incoming.GoldHeld);
            Assert.Equal(PlayerIds.Neutral, incoming.OwnerPlayerId);
        }
    }

    private sealed class LandPile : ISimulationSystem
    {
        private readonly ObjectState _pile;

        public LandPile(ObjectState pile)
        {
            _pile = pile;
        }

        public string Name
        {
            get
            {
                return "gold landing probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            FloorGoldLandingRules.Land(context, _pile);
        }
    }

    [Fact]
    public void APointOutsideTheCommandTileCannotReleaseTheHeldPile()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, Keeper.Value]);
        ObjectState pile = FloorGold.Drop(world, database, 0, 500)!;
        var simulation = new GameSimulation(database, world, 42, [new HandSystem(), new ObjectMovementSystem()]);
        simulation.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, pile.Id)));
        simulation.Tick(InputFrame.Of(new DropCommand(Keeper, Destination,
            Position: new FpPosition2(new Fp32(0), new Fp32(0)))));
        Assert.True(pile.InHand);
        Assert.Single(world.Player(Keeper).Hand);
    }

    [Fact]
    public void OptionalDropCoordinatesRoundTripAndContributeToTheCommandHash()
    {
        var first = new DropCommand(Keeper, Destination,
            Position: new FpPosition2(new Fp32(9000), new Fp32(9500)));
        DropCommand second = first with { Position = new FpPosition2(new Fp32(9500), new Fp32(9000)) };
        DropCommand absent = first with { Position = null };
        foreach (DropCommand command in new[] { first, second, absent })
        {
            Assert.Equal(command, JsonSerializer.Deserialize<DropCommand>(JsonSerializer.Serialize(command)));
        }

        var a = Hash64.Start(); first.HashInto(ref a);
        var b = Hash64.Start(); second.HashInto(ref b);
        var c = Hash64.Start(); absent.HashInto(ref c);
        Assert.NotEqual(a.Value, b.Value);
        Assert.NotEqual(a.Value, c.Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void LegacyGoldFromTheHandMergesIntoTheFloorPile_StronglyInferredFromBinary(byte kind)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, Keeper.Value]);
        int destination = Destination.Y * world.Width + Destination.X;
        ObjectState existing = FloorGold.Drop(world, database, destination, 1800)!;
        var simulation = new GameSimulation(database, world, 42, [new HandSystem(), new ObjectMovementSystem()]);

        foreach (int amount in new[] { 100, 300, 700 })
        {
            ObjectState incoming = world.SpawnObject(database, kind, PlayerIds.Neutral, destination + 1);
            incoming.GoldHeld = amount;
            Assert.Equal(0, incoming.ProcessState);
            simulation.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, incoming.Id)));
            Assert.True(incoming.InHand);
            simulation.Tick(InputFrame.Of(new DropCommand(Keeper, Destination)));
        }

        simulation.Run(2);
        Assert.Same(existing, Assert.Single(world.Objects));
        Assert.Equal(2900, existing.GoldHeld);
        Assert.Empty(world.Player(Keeper).Hand);
    }

    [Fact]
    public void AFirstHandDroppedPileReceivesLaterDrops_StronglyInferredFromBinary()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, Keeper.Value]);
        int destination = Destination.Y * world.Width + Destination.X;
        ObjectState first = FloorGold.Drop(world, database, destination + 1, 100)!;
        ObjectState second = FloorGold.Drop(world, database, destination + 1, 200)!;
        var simulation = new GameSimulation(database, world, 42, [new HandSystem(), new ObjectMovementSystem()]);
        foreach (ObjectState pile in new[] { first, second })
        {
            simulation.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, pile.Id)));
            simulation.Tick(InputFrame.Of(new DropCommand(Keeper, Destination)));
            simulation.Run(2);
        }

        Assert.Same(first, Assert.Single(world.Objects));
        Assert.Equal(300, first.GoldHeld);
        Assert.Equal(CreatureState.CentreOf(Destination.X), first.PosX);
        Assert.Equal(CreatureState.CentreOf(Destination.Y), first.PosY);
    }

    /// <summary>The merge walks the tile's chain and asks neither height nor state (<c>0x0049F269</c>-<c>0x0049F2E3</c>):
    /// a pile that lands joins the one still falling over it, the newest link before an older pile on the floor.</summary>
    [Fact]
    public void APileThatLandsJoinsTheNewestOfItsTile_OneStillFallingToo()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Unowned, PlayerIds.Neutral, Keeper.Value]);
        int destination = world.TileIndex(Destination);
        ObjectState later = FloorGold.Drop(world, database, destination + 1, 200)!;
        ObjectState floor = FloorGold.Drop(world, database, destination, 50)!;
        ObjectState first = FloorGold.Drop(world, database, destination + 1, 100)!;
        var simulation = new GameSimulation(database, world, 42, [new HandSystem(), new ObjectMovementSystem()]);
        foreach (ObjectState pile in new[] { first, later })
        {
            simulation.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, pile.Id)));
            simulation.Tick(InputFrame.Of(new DropCommand(Keeper, Destination)));
        }

        Assert.Null(world.ObjectById(first.Id));
        Assert.Equal((300, 50), (later.GoldHeld, floor.GoldHeld));
        Assert.Equal(ObjectLandingRules.FallingState, later.ProcessState);
    }
}
