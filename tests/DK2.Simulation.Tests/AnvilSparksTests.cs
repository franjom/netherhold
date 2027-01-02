// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>State 65's Anvil arm (<c>0x00470A15</c>, KB 00470860): when the machine found at the target is an Anvil and the
/// state's age is a multiple of four game seconds, the first Anvil on the creature's OWN tile asks its definition's idle effect
/// (<c>+0x117</c>, Sparks for Forge) at its position, heading 0, owner the Anvil's own. No sound, no draw. The age is 1 on the
/// first update, so the first spark is at age 16, and it restarts at each entry of state 65. The Steel Bucket arm (<c>0x0047094E</c>) has the same
/// period and gate: the bucket found at the target itself asks its idle effect at mesh point 10002, no sound, nothing without the point.</summary>
public sealed class AnvilSparksTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Vampire = Dk2TerrainFixture.VampireCreatureId;
    private const ushort Sparks = 42;
    private const int Period = 4 * SimulationTiming.OriginalTicksPerGameSecond;

    private static GameDatabase Db(ushort anvilEffect = Sparks, bool wallAnvils = false, ushort bucketEffect = 0)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        TerrainDef rock = basis.TerrainById(Dk2TerrainFixture.Rock);
        IEnumerable<TerrainDef> terrain = wallAnvils
            ? basis.Terrain.Values.Select(t => t.TerrainId == rock.TerrainId ? rock with { Flags = rock.Flags | TerrainFlags.AllowRoomWalls } : t)
            : basis.Terrain.Values;
        IEnumerable<RoomDef> rooms = wallAnvils
            ? basis.Rooms.Values.Select(r => r.TypeId == RoomTypeId.Workshop
                ? r with { Flags = r.Flags | RoomFlags.SpecialWalls, ObjectIds = [.. r.ObjectIds.Concat(new byte[8]).Take(8).Select((id, i) => i == 3 ? WorkshopStep.Anvil : id)] } : r)
            : basis.Rooms.Values;
        var clip = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        foreach (int slot in new[] { 1, 20, WorkshopStep.WorkArtSlot })
        {
            slots[slot] = clip;
        }

        return new GameDatabase(terrain, rooms,
            basis.Creatures.Values.Select(c => c.CreatureId == Vampire ? c with { ArtSlots = slots, ManufacturePerSecond = 40 } : c),
            basis.Variables, basis.KeeperSpells.Values,
            objects: basis.Objects.Values.Select(o => o.ObjectId == WorkshopStep.Anvil ? o with { IdleEffectId = anvilEffect }
                : o.ObjectId == WorkshopStep.Machine16 ? o with { IdleEffectId = bucketEffect } : o),
            shots: basis.Shots.Values);
    }

    /// <summary>A maker at (3, 3) working a target machine of <paramref name="machineType"/>; <paramref name="ownTileAnvil"/> puts an
    /// Anvil (owner <paramref name="anvilOwner"/>) on the maker's own tile, else any Anvil on it is moved away.</summary>
    private static (WorldState World, CreatureState Maker, ObjectState? Own) Setup(
        GameDatabase db, byte machineType, bool ownTileAnvil, byte anvilOwner = Keeper, bool onAWallSlot = false)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Workshop), Keeper);
            }
        }

        Dk2TerrainFixture.FurnishRooms(db, world);
        ManufactureRules.Enqueue(ref world.Player(Keeper), new ManufactureOrder(ManufactureRules.DoorKind, 1, 60_000, default));
        var at = new TilePos(3, 3);
        if (onAWallSlot)
        {
            RoomInstance workshop = RoomIndex.RoomAt(world, db, (3 * world.Width) + 3)!;
            int slot = AutoFurnitureRules.WallSlotsOf(world, db, workshop)[0].Tile;
            at = new TilePos(slot % world.Width, slot / world.Width);
        }

        int ownTile = (at.Y * world.Width) + at.X;
        ObjectState machine = world.Objects.First(o => o.ObjectTypeId == machineType && o.TileIndex != ownTile);
        foreach (ObjectState stray in world.Objects.Where(o => o.ObjectTypeId == WorkshopStep.Anvil && o.TileIndex == ownTile).ToList())
        {
            world.RemoveObject(stray.Id);
        }

        ObjectState? own = null;
        if (ownTileAnvil)
        {
            own = world.SpawnObject(db, WorkshopStep.Anvil, anvilOwner, ownTile);
            own.AutoPlaced = onAWallSlot;
        }

        CreatureState it = world.SpawnCreature(db, Vampire, Keeper, at);
        it.CurrentJob = JobType.Manufacture;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, WorkshopStep.AtTheMachineState);
        it.HeldPlace = new RoomPlace(ownTile, RoomCapacityRules.Units);
        world.Player(Keeper).ManufacturingCreatures++;
        (it.StateTargetX, it.StateTargetY) = (CreatureState.CentreOf(machine.TileIndex % world.Width), CreatureState.CentreOf(machine.TileIndex / world.Width));
        it.MachineMode = WorkshopStep.AtIt;
        return (world, it, own);
    }

    /// <summary>Runs the first work action; returns the sparks with the tick each was asked, and the tick state 65 was entered.</summary>
    private static (List<(long Tick, ViewEffectRequest Request)> Sparks, long Entered, ListEventSink Events) Run(
        GameDatabase db, WorldState world, CreatureState it)
    {
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, seed: 42, [new CreatureMovementSystem(), new CreatureJobSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        long entered = -1;
        for (int i = 0; i < 600 && it.CurrentJob == JobType.Manufacture; i++)
        {
            sim.Tick();
            if (entered < 0 && it.Dk2StateId == WorkshopStep.WorkingState)
            {
                entered = it.StateEnteredTick;
            }
            else if (entered >= 0 && it.Dk2StateId != WorkshopStep.WorkingState)
            {
                break;
            }
        }

        var sparks = events.Events.Where(e => e.EffectRequest?.EffectId == new EffectId(Sparks))
            .Select(e => (e.Tick.Value, e.EffectRequest!.Value)).ToList();
        return (sparks, entered, events);
    }

    [Fact]
    public void TheFirstAnvilOnTheMakersOwnTileSparksEverySixteenTicksFromAgeSixteenAtItsPositionWithItsOwner()
    {
        GameDatabase db = Db();
        (WorldState world, CreatureState it, ObjectState? own) = Setup(db, WorkshopStep.Anvil, ownTileAnvil: true, anvilOwner: PlayerIds.Neutral);
        (List<(long Tick, ViewEffectRequest Request)> sparks, long entered, _) = Run(db, world, it);

        Assert.True(entered >= 0);
        Assert.True(sparks.Count >= 2, "the action runs long enough for two sparks");
        Assert.Equal(entered + Period, sparks[0].Tick);
        Assert.Equal(entered + (2 * Period), sparks[1].Tick);
        (int x, int y) = (CreatureState.CentreOf(own!.TileIndex % world.Width), CreatureState.CentreOf(own.TileIndex / world.Width));
        Assert.All(sparks, s =>
        {
            Assert.Equal(PlayerIds.Neutral, s.Request.Owner.Value);
            Assert.Equal((x, y), (s.Request.Position.X.Raw, s.Request.Position.Y.Raw));
            Assert.Equal(new Dk2Angle(0), s.Request.Heading);
            Assert.Equal(0, s.Request.AttachedCreatureId);
        });
    }

    /// <summary>The effect sits at the Anvil's own position (<c>0x00470A7F</c>), which for a wall Anvil is inset toward its wall.</summary>
    [Fact]
    public void AWallAnvilSparksAtItsInsetPositionNotItsTileCentre()
    {
        GameDatabase db = Db(wallAnvils: true);
        (WorldState world, CreatureState it, ObjectState? own) = Setup(db, WorkshopStep.Anvil, ownTileAnvil: true, onAWallSlot: true);
        RoomInstance room = RoomIndex.RoomAt(world, db, own!.TileIndex)!;
        (int x, int y) = AutoFurnitureRules.FurniturePosition(world, db, room, own);
        Assert.NotEqual((CreatureState.CentreOf(own.TileIndex % world.Width), CreatureState.CentreOf(own.TileIndex / world.Width)), (x, y));
        (List<(long Tick, ViewEffectRequest Request)> sparks, long entered, _) = Run(db, world, it);

        Assert.True(entered >= 0);
        Assert.NotEmpty(sparks);
        Assert.All(sparks, s => Assert.Equal((x, y), (s.Request.Position.X.Raw, s.Request.Position.Y.Raw)));
    }

    [Fact]
    public void NoSparksWithoutAnAnvilOnTheMakersOwnTileEvenWhenTheTargetIsAnAnvil()
    {
        GameDatabase db = Db();
        (WorldState world, CreatureState it, _) = Setup(db, WorkshopStep.Anvil, ownTileAnvil: false);
        (List<(long Tick, ViewEffectRequest Request)> sparks, long entered, _) = Run(db, world, it);

        Assert.True(entered >= 0);
        Assert.Empty(sparks);
    }

    [Fact]
    public void ABenchTargetHasNoSparksEvenWithAnAnvilUnderTheMaker()
    {
        GameDatabase db = Db();
        (WorldState world, CreatureState it, _) = Setup(db, WorkshopStep.Machine16, ownTileAnvil: true);
        (List<(long Tick, ViewEffectRequest Request)> sparks, long entered, _) = Run(db, world, it);

        Assert.True(entered >= 0);
        Assert.Empty(sparks);
    }

    [Fact]
    public void AnAnvilWhoseDefinitionHasNoIdleEffectAsksNothing()
    {
        GameDatabase db = Db(anvilEffect: 0);
        (WorldState world, CreatureState it, _) = Setup(db, WorkshopStep.Anvil, ownTileAnvil: true);
        (_, long entered, ListEventSink events) = Run(db, world, it);

        Assert.True(entered >= 0);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest is { EffectId.Value: Sparks });
    }

    private const ushort Spill = 69;

    private static List<(long Tick, ViewEffectRequest Request)> Spills(ListEventSink events)
    {
        return [.. events.Events.Where(e => e.EffectRequest?.EffectId == new EffectId(Spill)).Select(e => (e.Tick.Value, e.EffectRequest!.Value))];
    }

    private static ObjectState TargetOf(WorldState world, CreatureState it, byte type)
    {
        int tile = ((it.StateTargetY >> 12) * world.Width) + (it.StateTargetX >> 12);
        return world.Objects.First(o => o.ObjectTypeId == type && o.TileIndex == tile);
    }

    [Fact]
    public void ASteelBucketTargetAsksItsIdleEffectAtPoint10002OwnedByTheBucketEverySixteenTicksFromAgeSixteenWithNoSound()
    {
        GameDatabase db = Db(bucketEffect: Spill);
        (WorldState world, CreatureState it, _) = Setup(db, WorkshopStep.Machine16, ownTileAnvil: false);
        ObjectState bucket = TargetOf(world, it, WorkshopStep.Machine16);
        bucket.OwnerPlayerId = PlayerIds.Neutral;
        (_, long entered, ListEventSink events) = Run(db, world, it);

        List<(long Tick, ViewEffectRequest Request)> spills = Spills(events);
        Assert.True(entered >= 0);
        Assert.True(spills.Count >= 2, "the action runs long enough for two spills");
        Assert.Equal(entered + Period, spills[0].Tick);
        Assert.Equal(entered + (2 * Period), spills[1].Tick);
        Assert.All(spills, s =>
        {
            Assert.Equal(PlayerIds.Neutral, s.Request.Owner.Value);
            Assert.Equal(EffectPlacement.OnObject(bucket.Id, 10002, EffectPlacementFlags.HeadingFromPosition | EffectPlacementFlags.RequirePoint), s.Request.Placement);
            Assert.Equal(0, s.Request.AttachedCreatureId);
        });
        Assert.DoesNotContain(events.Events, e => e.ThingSound is { Event: ThingSoundEvent.WorkshopSteamOrSpill });
    }

    [Fact]
    public void TheSpillStartsFromTheBucketsOwnPositionSoTheViewCanHeadItToThePoint()
    {
        GameDatabase db = Db(bucketEffect: Spill);
        (WorldState world, CreatureState it, _) = Setup(db, WorkshopStep.Machine16, ownTileAnvil: false);
        ObjectState bucket = TargetOf(world, it, WorkshopStep.Machine16);
        RoomInstance room = RoomIndex.RoomAt(world, db, bucket.TileIndex)!;
        (int x, int y) = AutoFurnitureRules.FurniturePosition(world, db, room, bucket);
        (_, _, ListEventSink events) = Run(db, world, it);

        Assert.NotEmpty(Spills(events));
        Assert.All(Spills(events), s => Assert.Equal((x, y), (s.Request.Position.X.Raw, s.Request.Position.Y.Raw)));
    }

    [Fact]
    public void ABucketWhoseDefinitionHasNoIdleEffectAndAnAnvilTargetAskNoSpill()
    {
        GameDatabase none = Db(bucketEffect: 0);
        (WorldState world, CreatureState it, _) = Setup(none, WorkshopStep.Machine16, ownTileAnvil: false);
        (_, long entered, ListEventSink events) = Run(none, world, it);
        Assert.True(entered >= 0);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest is { EffectId.Value: Spill });

        GameDatabase db = Db(bucketEffect: Spill);
        (WorldState world2, CreatureState it2, _) = Setup(db, WorkshopStep.Anvil, ownTileAnvil: true);
        (_, _, ListEventSink events2) = Run(db, world2, it2);
        Assert.Empty(Spills(events2));
    }
}
