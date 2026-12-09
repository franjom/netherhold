// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The sink and rise of a dead body on a Prison or Combat Pit floor slot: the <c>+0x134</c> arms of <c>DeadBody_Update</c>
/// (<c>0x004B12D0</c>, <c>0x004B13CF</c>-<c>0x004B1527</c>). DK2's z is absolute with the floor at 0x1000; ours is relative, so DK2's z is
/// <c>PosZ + 0x1000</c>.</summary>
public sealed class CorpseSinkTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private static readonly TilePos Slot = new TilePos(3, 3);

    /// <summary>The fixture's database with the reinforced wall allowed to carry room walls, so a room ringed by it has wall slots.</summary>
    private static GameDatabase WalledDatabase()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        TerrainDef wall = basis.TerrainById(Dk2TerrainFixture.ReinforcedWall);
        wall = wall with { Flags = wall.Flags | TerrainFlags.AllowRoomWalls };
        return new GameDatabase(
            basis.Terrain.Values.Select(t => t.TerrainId == wall.TerrainId ? wall : t),
            basis.Rooms.Values,
            basis.Creatures.Values,
            basis.Variables,
            objects: basis.Objects.Values);
    }

    private static (GameSimulation Sim, ListEventSink Events, CreatureState Body) Open(RoomTypeId type, bool onSlot = true, bool walled = false)
    {
        GameDatabase db = walled ? WalledDatabase() : Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(new TilePos(x, y)).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        if (walled)
        {
            for (int y = 0; y <= 6; y++)
            {
                for (int x = 0; x <= 6; x++)
                {
                    world.Tile(x, y).TerrainId = Dk2TerrainFixture.ReinforcedWall;
                }
            }
        }

        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(type), Keeper);
            }
        }

        CreatureState body = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, onSlot ? Slot : new TilePos(10, 10));
        CreatureDeathRules.BecomeCorpse(world, db, body);
        body.PosZ = type == RoomTypeId.CombatPit && onSlot ? -0xC00 : 0;
        body.Heading = 0x123;
        var sim = new GameSimulation(db, world, new SimRandom(new Dk2Lcg(7)), [new DeadBodySystem(), new CreatureHealthSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, events, body);
    }

    private static List<(long Tick, ViewEffectRequest Request)> Effects(ListEventSink events, int id)
    {
        return [.. events.Events.Where(e => e.EffectRequest is { } r && r.EffectId.Value == id).Select(e => (e.Tick.Value, e.EffectRequest!.Value))];
    }

    private static uint SeedOf(GameSimulation sim)
    {
        return ((Dk2Lcg)sim.Rng.Algorithm).Seed;
    }

    /// <summary>State 0 on a floor slot asks 0x149 at the body's own point with its heading and owner word, and starts state 1
    /// without moving it (<c>0x004B14FB</c>-<c>0x004B1527</c>).</summary>
    [Theory]
    [InlineData(RoomTypeId.Prison, 0x1000)]
    [InlineData(RoomTypeId.CombatPit, 0x400)]
    public void ABodyOnAFloorSlotAsksTheEffectAndStartsSinking(RoomTypeId type, int absoluteZ)
    {
        (GameSimulation sim, ListEventSink events, CreatureState body) = Open(type);
        int x = body.PosX, y = body.PosY, z = body.PosZ;

        sim.Tick();

        Assert.Equal(1, body.BodySinkState);
        Assert.Equal((x, y, z), (body.PosX, body.PosY, body.PosZ));
        ViewEffectRequest asked = Assert.Single(Effects(events, 0x149)).Request;
        Assert.Equal(new FpPosition3(new Fp32(x), new Fp32(y), new Fp32(absoluteZ)), asked.Position);
        Assert.Equal(new Dk2Angle(0x123), asked.Heading);
        Assert.Equal(PlayerIds.Neutral, asked.Owner.Value);
    }

    /// <summary>A body on a rim tile, or on a room that is neither, never sinks.</summary>
    [Theory]
    [InlineData(RoomTypeId.Prison, 1, 1)]
    [InlineData(RoomTypeId.CombatPit, 1, 1)]
    [InlineData(RoomTypeId.Graveyard, 3, 3)]
    public void ABodyOffAFloorSlotDoesNotSink(RoomTypeId type, int tx, int ty)
    {
        (GameSimulation sim, ListEventSink events, CreatureState body) = Open(type);
        body.PosX = CreatureState.CentreOf(tx);
        body.PosY = CreatureState.CentreOf(ty);

        sim.Run(20);

        Assert.Equal(0, body.BodySinkState);
        Assert.Empty(Effects(events, 0x149));
    }

    /// <summary>A Prison body: the start turn, four turns down (z 0xC00, 0x800, 0x400, 0), the bottom turn (the next step would be
    /// negative: state 2, z 0, the move to the rim and the second ask), four turns up and the turn that caps at 0x1000 and clears the
    /// state (<c>0x004B13D8</c>-<c>0x004B1494</c>, <c>0x004B14A5</c>-<c>0x004B14DC</c>).</summary>
    [Fact]
    public void APrisonBodySinksFourTurnsMovesToTheRimAndRisesFiveTurns()
    {
        (GameSimulation sim, ListEventSink events, CreatureState body) = Open(RoomTypeId.Prison);
        uint seed = SeedOf(sim);
        int x = body.PosX, y = body.PosY;
        sim.Tick();

        foreach (int z in new[] { -0x400, -0x800, -0xC00, -0x1000 })
        {
            sim.Tick();
            Assert.Equal((1, z), ((int)body.BodySinkState, body.PosZ));
            Assert.Equal((x, y), (body.PosX, body.PosY));
        }

        Assert.Equal(seed, SeedOf(sim));
        sim.Tick();

        Assert.Equal((2, -0x1000), ((int)body.BodySinkState, body.PosZ));
        Assert.Equal(0x300, body.Heading);
        Assert.Equal((0x400, 0x400), (body.PosX & 0xFFF, body.PosY & 0xFFF));
        Assert.Equal(body.PosX, body.LastPosX);
        Assert.NotEqual(Slot, body.Tile);
        Assert.InRange(body.Tile.X, 1, 5);
        Assert.InRange(body.Tile.Y, 1, 5);
        Assert.True(body.Tile.X is 1 or 5 || body.Tile.Y is 1 or 5, "a rim tile, not a floor slot");
        List<(long Tick, ViewEffectRequest Request)> asked = Effects(events, 0x149);
        Assert.Equal(2, asked.Count);
        Assert.Equal(new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(0)), asked[1].Request.Position);
        Assert.Equal(new Dk2Angle(0x300), asked[1].Request.Heading);

        foreach (int z in new[] { -0xC00, -0x800, -0x400, 0 })
        {
            sim.Tick();
            Assert.Equal((2, z), ((int)body.BodySinkState, body.PosZ));
        }

        sim.Tick();
        Assert.Equal((0, 0), ((int)body.BodySinkState, body.PosZ));
        sim.Run(30);
        Assert.Equal(0, body.BodySinkState);
        Assert.Equal(2, Effects(events, 0x149).Count);
    }

    /// <summary>A Combat Pit floor slot is the sand, z 0x400: it reaches the bottom after one step and starts again from there.</summary>
    [Fact]
    public void ACombatPitBodyStartsFromTheSandAndRisesToTheRimsFloor()
    {
        (GameSimulation sim, ListEventSink events, CreatureState body) = Open(RoomTypeId.CombatPit);
        sim.Run(2);
        Assert.Equal((1, -0x1000), ((int)body.BodySinkState, body.PosZ));
        sim.Tick();
        Assert.Equal((2, -0x1000), ((int)body.BodySinkState, body.PosZ));
        Assert.NotEqual(Slot, body.Tile);
        sim.Run(4);
        Assert.Equal((2, 0), ((int)body.BodySinkState, body.PosZ));
        sim.Tick();
        Assert.Equal(0, body.BodySinkState);
        Assert.Equal(2, Effects(events, 0x149).Count);
    }

    /// <summary>The relocation is one draw of the simulation stream over the room's tiles that are neither a floor nor a wall slot
    /// (<c>0x004E8430</c>), made on the bottom turn only.</summary>
    [Fact]
    public void TheRelocationIsOneWorldStreamDrawMadeOnTheBottomTurn()
    {
        (GameSimulation sim, _, CreatureState body) = Open(RoomTypeId.Prison);
        RoomInstance room = RoomIndex.RoomAt(sim.World, sim.Database, sim.World.TileIndex(Slot))!;
        uint before = SeedOf(sim);
        var twin = new SimRandom(new Dk2Lcg(before));
        int expected = RoomWalkRules.RoomPoint(sim.World, sim.Database, room, twin)!.Value;

        sim.Run(5);
        Assert.Equal(before, SeedOf(sim));
        sim.Tick();

        Assert.Equal(sim.World.TilePosition(expected), body.Tile);
        Assert.Equal(((Dk2Lcg)twin.Algorithm).Seed, SeedOf(sim));
        sim.Run(20);
        Assert.Equal(((Dk2Lcg)twin.Algorithm).Seed, SeedOf(sim));
    }

    /// <summary>With the room's rim against solid wall the wall slots (<c>0x00454230</c>, straight wall run on a side, of one parity per
    /// axis) are out of the draw's candidates as well as the floor slots: the bound is the rim less its wall slots, and the body lands on
    /// the chosen one of the rest. The expected tile is rebuilt here from the slab chain, the floor slots and the wall slots.</summary>
    [Theory]
    [InlineData(RoomTypeId.Prison)]
    [InlineData(RoomTypeId.CombatPit)]
    public void TheRelocationExcludesTheWallSlotsOfARimAgainstAWall(RoomTypeId type)
    {
        (GameSimulation sim, _, CreatureState body) = Open(type, walled: true);
        RoomInstance room = RoomIndex.RoomAt(sim.World, sim.Database, sim.World.TileIndex(Slot))!;
        HashSet<int> wallSlots = [.. AutoFurnitureRules.WallSlotsInChainOrder(sim.World, sim.Database, room).Select(w => w.Tile)];
        Assert.NotEmpty(wallSlots);
        Assert.All(wallSlots, t => Assert.False(room.IsInterior(t)));
        int[] open = [.. SlabChain.Order(sim.World, room).Where(t => !room.IsInterior(t) && !wallSlots.Contains(t))];
        Assert.Equal(16 - wallSlots.Count, open.Length);
        var twin = new SimRandom(new Dk2Lcg(SeedOf(sim)));
        int expected = open[twin.NextInt(open.Length)];

        sim.Run(type == RoomTypeId.Prison ? 6 : 3);

        Assert.Equal(sim.World.TilePosition(expected), body.Tile);
        Assert.DoesNotContain(sim.World.TileIndex(body.Tile), wallSlots);
        Assert.Equal(((Dk2Lcg)twin.Algorithm).Seed, SeedOf(sim));
    }

    /// <summary>Two bodies reaching the bottom on the same turn draw in DK2's body-list order, newest body first (the linker
    /// <c>0x004B4A10</c> prepends, the thing pass walks head first). The body made second, whose creature id is the lower, draws first.</summary>
    [Fact]
    public void TwoBodiesReachingTheBottomTogetherDrawNewestBodyFirst()
    {
        (GameSimulation sim, _, CreatureState first) = Open(RoomTypeId.Prison, onSlot: false);
        CreatureState second = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(3, 4));
        // The higher id dies first, so the lower id's body is the newer one.
        CreatureDeathRules.BecomeCorpse(sim.World, sim.Database, second);
        first.PosX = CreatureState.CentreOf(3);
        first.PosY = CreatureState.CentreOf(3);
        CreatureDeathRules.BecomeCorpse(sim.World, sim.Database, first);
        first.PosZ = second.PosZ = 0;
        Assert.True(first.Id < second.Id);
        Assert.True(first.CorpseSequence > second.CorpseSequence);
        RoomInstance room = RoomIndex.RoomAt(sim.World, sim.Database, sim.World.TileIndex(Slot))!;
        var twin = new SimRandom(new Dk2Lcg(SeedOf(sim)));
        int forNewer = RoomWalkRules.RoomPoint(sim.World, sim.Database, room, twin)!.Value;
        int forOlder = RoomWalkRules.RoomPoint(sim.World, sim.Database, room, twin)!.Value;
        Assert.NotEqual(forNewer, forOlder);

        sim.Run(6);

        Assert.Equal(sim.World.TilePosition(forNewer), first.Tile);
        Assert.Equal(sim.World.TilePosition(forOlder), second.Tile);
        Assert.Equal(((Dk2Lcg)twin.Algorithm).Seed, SeedOf(sim));
    }

    /// <summary>The sequence is state: hashed, saved and copied, and a body made later has the higher one.</summary>
    [Fact]
    public void TheCorpseSequenceIsHashedSavedAndCopied()
    {
        (GameSimulation sim, _, CreatureState body) = Open(RoomTypeId.Prison);
        body.CorpseSequence = 5;
        ulong hash = sim.StateHash();
        body.CorpseSequence = 6;
        Assert.NotEqual(hash, sim.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new DeadBodySystem()]);
        Assert.Equal(6, restored.World.CreatureById(body.Id)!.CorpseSequence);
        var copy = new CreatureState();
        copy.CopyFrom(body);
        Assert.Equal(6, copy.CorpseSequence);
    }

    /// <summary>At the bottom a body that no longer stands on a floor slot is not moved and nothing is drawn: z 0, state 2, no second ask.</summary>
    [Fact]
    public void AtTheBottomOffTheFloorSlotThereIsNoMoveAndNoDraw()
    {
        (GameSimulation sim, ListEventSink events, CreatureState body) = Open(RoomTypeId.Prison);
        sim.Run(3);
        body.PosX = CreatureState.CentreOf(10);
        body.PosY = CreatureState.CentreOf(10);
        uint seed = SeedOf(sim);
        sim.Run(3);

        Assert.Equal((2, -0x1000), ((int)body.BodySinkState, body.PosZ));
        Assert.Equal(new TilePos(10, 10), body.Tile);
        Assert.Equal(0x123, body.Heading);
        Assert.Equal(seed, SeedOf(sim));
        Assert.Single(Effects(events, 0x149));
    }

    /// <summary>All three arms return before the lifetime count (<c>0x004B16C0</c>): the once-a-second count leaves out the turns the
    /// sink took. Eleven turns are taken (the start, five down, five up); of the twelve a plain body counts, this one counts the last
    /// second's remaining turn.</summary>
    [Fact]
    public void TheSinkTurnsAreLeftOutOfTheLifetimeCount()
    {
        (GameSimulation plainSim, _, CreatureState plain) = Open(RoomTypeId.Prison, onSlot: false);
        (GameSimulation sim, _, CreatureState body) = Open(RoomTypeId.Prison);

        plainSim.Run(12);
        sim.Run(12);

        Assert.Equal(12, plain.DyingTicks);
        Assert.Equal(1, body.DyingTicks);
        Assert.Equal(0, body.BodyLifetimeTurnsSkipped);
    }

    /// <summary>The flies' effect (<c>0x004B1540</c> on) is a different arm: it is skipped on the turns the sink takes, including the one
    /// that ends it, and asked again afterwards.</summary>
    [Fact]
    public void NoFliesAreAskedOnASinkTurn()
    {
        (GameSimulation sim, ListEventSink events, CreatureState body) = Open(RoomTypeId.Prison, onSlot: false);
        long phase = (6L * body.Id) & 0xF;
        long target = phase + 16;
        sim.Run((int)(target - 3));
        body.PosX = CreatureState.CentreOf(3);
        body.PosY = CreatureState.CentreOf(3);

        sim.Run(40);

        long[] ticks = [.. Effects(events, 52).Select(a => a.Tick)];
        Assert.Contains(phase, ticks);
        Assert.DoesNotContain(target, ticks);
        Assert.Contains(target + 16, ticks);
        Assert.Equal(2, Effects(events, 0x149).Count);
    }

    /// <summary>No gate on the carrier in DK2 (the arms test the cell and the state only), and a carried body's point is its carrier's, height
    /// included (<c>0x0048B5F0</c>): the lowered z is overwritten every turn, so a body carried across a floor slot stays in state 1.</summary>
    [Fact]
    public void ACarriedBodyReadsItsCarriersHeightSoItNeverReachesTheBottom()
    {
        (GameSimulation sim, ListEventSink events, CreatureState body) = Open(RoomTypeId.Prison);
        CreatureState carrier = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, Keeper, Slot);
        CarryRules.PickUp(carrier, body);
        uint seed = SeedOf(sim);

        sim.Run(12);

        Assert.Equal(1, body.BodySinkState);
        Assert.Equal(-0x400, body.PosZ);
        Assert.Equal(seed, SeedOf(sim));
        Assert.Single(Effects(events, 0x149));
    }

    /// <summary>A sinking body can be picked up: nothing in an imp's selection tests <c>+0x134</c>, so the pickup does not refuse it.</summary>
    [Fact]
    public void ASinkingBodyIsStillCarryable()
    {
        (GameSimulation sim, _, CreatureState body) = Open(RoomTypeId.Prison);
        sim.Run(3);
        CreatureState worker = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.ImpCreatureId, Keeper, Slot);

        Assert.Equal(1, body.BodySinkState);
        Assert.True(CarryRules.IsCarryable(body));
        Assert.True(CarryRules.CanCarry(sim.Database.CreatureById(worker.CreatureTypeId), worker, body));
    }

    /// <summary>The generic height rules do not lift a sunk body back to its floor, and the state is in the hash, the snapshot and the copy.</summary>
    [Fact]
    public void ThePhysicalPassLeavesASunkBodyBelowItsFloor()
    {
        (GameSimulation sim, _, CreatureState body) = Open(RoomTypeId.Prison);
        sim.Run(3);

        Assert.False(CreaturePhysicsRules.OwnsHeight(body));
        body.BodySinkState = 0;
        Assert.True(CreaturePhysicsRules.OwnsHeight(body));
    }

    [Fact]
    public void TheSinkStateIsHashedSavedAndCopied()
    {
        (GameSimulation sim, _, CreatureState body) = Open(RoomTypeId.Prison);
        sim.Run(3);
        body.BodyLifetimeTurnsSkipped = 3;
        ulong hash = sim.StateHash();

        body.BodySinkState = 0;
        Assert.NotEqual(hash, sim.StateHash());
        body.BodySinkState = 1;
        body.BodyLifetimeTurnsSkipped = 2;
        Assert.NotEqual(hash, sim.StateHash());
        body.BodyLifetimeTurnsSkipped = 3;

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new DeadBodySystem()]);
        CreatureState back = restored.World.CreatureById(body.Id)!;
        Assert.Equal((1, 3), ((int)back.BodySinkState, (int)back.BodyLifetimeTurnsSkipped));
        Assert.Equal(hash, restored.StateHash());

        var copy = new CreatureState();
        copy.CopyFrom(body);
        Assert.Equal((1, 3), ((int)copy.BodySinkState, (int)copy.BodyLifetimeTurnsSkipped));
    }
}
