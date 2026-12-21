// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class ObjectSlapTests
{
    [Theory]
    [InlineData(0, 0, -16384)]
    [InlineData(512, 16384, 0)]
    public void DefaultReactionRunsAtCommandTimeAndAddsImpulse(int heading, int dx, int dy)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3, 4]);
        ObjectState thing = world.SpawnObject(db, 3, 3, 65);
        thing.ProcessState = 0;
        thing.PhysicalVelocityX = 7;
        thing.PhysicalVelocityY = 9;
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(thing.Id), new Dk2Angle((ushort)heading))));
        Assert.Equal(2, thing.ProcessState);
        Assert.Equal(7 + dx, thing.PhysicalVelocityX);
        Assert.Equal(9 + dy, thing.PhysicalVelocityY);
        Assert.Equal(1, world.Player(3).SlapCount);
        sim.Tick();
        Assert.Equal(1, world.Player(3).SlapCount);
    }

    [Fact]
    public void FallingObjectCountsButDoesNotReactAndOtherOwnerDoesNotCount()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3, 4]);
        ObjectState thing = world.SpawnObject(db, 3, 3, 65);
        thing.ProcessState = 1;
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(4, new ObjectId(thing.Id))));
        Assert.Equal(0, world.Player(3).SlapCount);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(thing.Id))));
        Assert.Equal(1, thing.ProcessState);
        Assert.Equal(0, thing.PhysicalVelocityX);
        Assert.Equal(1, world.Player(3).SlapCount);
    }

    [Theory]
    [InlineData(true, 4000, 3600)]
    [InlineData(true, 100, -300)]
    [InlineData(false, 4000, 4000)]
    public void BoulderSlapRedirectsAndDamagesInItsOwnBranch(bool damageable, int health, int expected)
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        source.Variables.Misc[VariableTypeId.BoulderSlapDamage] = new MiscVariable(VariableTypeId.BoulderSlapDamage, 400, 0, 0);
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, objects: source.Objects.Values.Select(o => o.ObjectId == 74
                ? o with { Flags = damageable ? o.Flags | ObjectFlags.Damageable : o.Flags & ~ObjectFlags.Damageable } : o));
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3]);
        ObjectState thing = world.SpawnObject(db, 74, 3, 65);
        thing.ProcessState = 0;
        thing.Health = health;
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(thing.Id), new Dk2Angle(512))));
        Assert.Equal(Fp32.One, thing.RollX);
        Assert.Equal(0, thing.RollY);
        Assert.Equal(512, thing.Heading);
        Assert.Equal(expected, thing.Health);
        Assert.Equal(0, thing.PhysicalVelocityX);
        Assert.Equal(1, world.Player(3).SlapCount);
    }

    [Fact]
    public void GeneralSlapReleasesCallToArmsAndDeadSlotDoesNothing()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3]);
        ObjectState flag = world.SpawnObject(db, 10, 3, 65);
        flag.ProcessState = CallToArmsRules.Recalling;
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(flag.Id), new Dk2Angle(512))));
        Assert.Equal(CallToArmsRules.Releasing, flag.ProcessState);
        Assert.True(flag.ProcessEnding);
        Assert.Equal(1536, flag.Heading);
        Assert.Equal(16384, flag.PhysicalVelocityX);
        world.RemoveObject(flag.Id);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(flag.Id))));
        Assert.Equal(1, world.Player(3).SlapCount);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(15)]
    [InlineData(19)]
    [InlineData(20)]
    public void RefusedFlagReactionStillCountsTheSlap(byte process)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3]);
        ObjectState flag = world.SpawnObject(db, 10, 3, 65);
        flag.ProcessState = process;
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(flag.Id), new Dk2Angle(512))));
        Assert.Equal(process, flag.ProcessState);
        Assert.Equal(0, flag.PhysicalVelocityX);
        Assert.Equal(1, world.Player(3).SlapCount);
    }

    [Fact]
    public void DieWhenSlappedRemovesTheObjectAfterTheGeneralReaction()
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, objects: source.Objects.Values.Select(o => o.ObjectId == 3
                ? o with { Flags = o.Flags | ObjectFlags.DieWhenSlapped, ReaperEncounterEffectId = 297 } : o));
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3]);
        ObjectState thing = world.SpawnObject(db, 3, 3, 65);
        thing.ProcessState = 0;
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(thing.Id))));
        Assert.Null(world.ObjectById(thing.Id));
        Assert.Equal(2, thing.ProcessState);
        Assert.Equal(1, world.Player(3).SlapCount);
        SimEvent effect = Assert.Single(sink.Events, e => e.EffectRequest.HasValue);
        Assert.Equal(new EffectId(297), effect.EffectRequest!.Value.EffectId);
    }

    [Fact]
    public void HeroSelectorEntersItsSlappedStateWithoutTheDefaultImpulse()
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        ObjectDef selector = source.Objects.Values.First() with { ObjectId = 130 };
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, objects: source.Objects.Values.Where(o => o.ObjectId != 130).Append(selector));
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3]);
        ObjectState thing = world.SpawnObject(db, 130, 3, 65);
        thing.ProcessState = 0;
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(thing.Id), new Dk2Angle(512))));
        Assert.Equal(55, thing.ProcessState);
        Assert.Equal(0, thing.PhysicalVelocityX);
        Assert.Equal(0, thing.PhysicalVelocityY);
        Assert.Equal(1, world.Player(3).SlapCount);
    }
    /// <summary>Q949: the physical pass runs for every object after its process (<c>0x0049BD67</c>), so a slapped object
    /// slides: a sixteenth of the vector a turn in <c>(length &gt;&gt; 14) + 1</c> sub-steps, the vector losing the
    /// definition's air friction on each move, until |x| + |y| falls under <c>0x80</c> and is dropped (<c>0x004B2617</c>).</summary>
    [Fact]
    public void ASlappedObjectSlidesAndComesToRest()
    {
        (GameDatabase db, WorldState world) = Floor(wallColumn: 11);
        ObjectState thing = world.SpawnObject(db, 3, 3, Tile65);
        thing.ProcessState = 0;
        var sim = new GameSimulation(db, world, 1, [new HandSystem(), new ObjectMovementSystem()]);
        int kept = Fp32.One - (ushort)db.ObjectById(3)!.AirFriction.Raw;

        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(thing.Id), new Dk2Angle(512))));

        Assert.Equal(CreatureState.CentreOf(5) + (16384 / 16), thing.PosX);
        Assert.Equal(CreatureState.CentreOf(5), thing.PosY);
        Assert.Equal(16384 * kept / Fp32.One, thing.PhysicalVelocityX);
        for (int t = 0; t < 200 && thing.PhysicalVelocityX != 0; t++)
        {
            sim.Tick();
        }

        Assert.Equal((0, 0), (thing.PhysicalVelocityX, thing.PhysicalVelocityY));
        Assert.Equal(world.TileIndex(CreatureState.TileOf(thing.PosX, thing.PosY)), thing.TileIndex);
        Assert.True(thing.TileIndex > Tile65, $"tile {thing.TileIndex}");
    }

    /// <summary>A slapped object meeting a wall is reflected at half strength (<c>0x004B2404</c>-<c>0x004B2450</c>, its
    /// <c>+0x60</c> answering 1) and never enters the wall's tile.</summary>
    [Fact]
    public void ASlappedObjectGlancesOffAWall()
    {
        (GameDatabase db, WorldState world) = Floor(wallColumn: 6);
        ObjectState thing = world.SpawnObject(db, 3, 3, Tile65);
        thing.ProcessState = 0;
        var sim = new GameSimulation(db, world, 1, [new HandSystem(), new ObjectMovementSystem()]);
        sim.Tick(InputFrame.Of(new SlapObjectCommand(3, new ObjectId(thing.Id), new Dk2Angle(512))));
        bool turned = false;
        for (int t = 0; t < 200 && (thing.PhysicalVelocityX | thing.PhysicalVelocityY) != 0; t++)
        {
            sim.Tick();
            turned |= thing.PhysicalVelocityX < 0;
            Assert.True(thing.PosX < 6 * Fp32.One, $"x {thing.PosX} in the wall");
        }

        Assert.True(turned);
        Assert.Equal(0, thing.PhysicalVelocityX);
    }

    private const int Tile65 = 65;   // (5, 5) on a 12-wide map

    /// <summary>A 12 by 12 map whose row 5 is floor from column 1 up to a rock column; object 3 has the shipped
    /// objects' air friction, 327.</summary>
    private static (GameDatabase, WorldState) Floor(int wallColumn)
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, objects: source.Objects.Values.Select(o => o.ObjectId == 3 ? o with { AirFriction = new Fp32(327) } : o));
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, 1, 3, 4]);
        for (int x = 1; x < wallColumn; x++)
        {
            world.Tile(x, 5).TerrainId = Dk2TerrainFixture.DirtPath;
        }

        return (db, world);
    }
}
