// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The flies over a corpse, the first ask of <c>DeadBody_Update</c> (<c>0x004B12D0</c>, <c>0x004B1373</c>): while the local
/// player's <c>+0x134</c> (the possessed creature) is non-zero, every corpse asks <c>0x152</c> in <c>OBJECT_FLIES</c> at its
/// position, with no carried, room or fog test.</summary>
public sealed class CorpseFliesTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;

    private static (GameSimulation Simulation, ListEventSink Events, CreatureState Body, CreatureState Living) Open()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(new TilePos(x, y)).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        CreatureState body = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(3, 3));
        CreatureDeathRules.BecomeCorpse(world, db, body);
        CreatureState living = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 8));
        var sim = new GameSimulation(db, world, 1, [new CreatureHealthSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, events, body, living);
    }

    private static ThingSoundRequest[] Flies(ListEventSink events)
    {
        return [.. events.Events.Where(e => e.ThingSound is { Event: ThingSoundEvent.CorpseFlies }).Select(e => e.ThingSound!.Value)];
    }

    [Fact]
    public void NothingIsAskedUntilTheLocalKeeperPossesses()
    {
        (GameSimulation sim, ListEventSink events, _, _) = Open();

        sim.Run(5);

        Assert.Empty(Flies(events));
    }

    /// <summary>Every update asks, at the body's position, with the body's own voice and the group's category.</summary>
    [Fact]
    public void WhilePossessingEveryTurnAsksForTheBodyAtItsPositionWithItsOwnVoice()
    {
        (GameSimulation sim, ListEventSink events, CreatureState body, CreatureState living) = Open();
        sim.World.Player(new PlayerId(Keeper)).PossessedCreatureId = living.Id;

        sim.Run(3);

        ThingSoundRequest[] asked = Flies(events);
        Assert.Equal(3, asked.Length);
        Assert.All(asked, a =>
        {
            Assert.Equal("OBJECT_FLIES", a.Category);
            Assert.Equal((ushort)0x152, (ushort)a.Event);
            Assert.Equal(new SoundSourceId(SoundSourceKind.Corpse, body.Id), a.Source);
            Assert.Equal(new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(body.PosZ)), a.Position);
            Assert.True(a.Voiced);
            Assert.False(a.Nonpositional);
        });
    }

    /// <summary>The test is the local player's own possession: a rival's does not ask.</summary>
    [Fact]
    public void ARivalPossessingDoesNotAsk()
    {
        (GameSimulation sim, ListEventSink events, _, CreatureState living) = Open();
        sim.World.Player(new PlayerId(Rival)).PossessedCreatureId = living.Id;

        sim.Run(3);

        Assert.Empty(Flies(events));
    }

    /// <summary>No gate on the carrier: a body in an imp's arms keeps buzzing at its moving position.</summary>
    [Fact]
    public void ACarriedBodyStillAsks()
    {
        (GameSimulation sim, ListEventSink events, CreatureState body, CreatureState living) = Open();
        sim.World.Player(new PlayerId(Keeper)).PossessedCreatureId = living.Id;
        body.CarriedByCreatureId = living.Id;

        sim.Tick();

        Assert.Single(Flies(events));
    }

    /// <summary>Living and dying creatures have no body yet.</summary>
    [Fact]
    public void OnlyCorpsesAsk()
    {
        (GameSimulation sim, ListEventSink events, _, CreatureState living) = Open();
        sim.World.Player(new PlayerId(Keeper)).PossessedCreatureId = living.Id;

        sim.Tick();

        Assert.DoesNotContain(Flies(events), a => a.Source.Value == living.Id);
    }

    /// <summary>Possession ending stops the asks; nothing stops the voice (it ends with its sample).</summary>
    [Fact]
    public void EndingPossessionStopsTheAsksWithoutAStop()
    {
        (GameSimulation sim, ListEventSink events, _, CreatureState living) = Open();
        sim.World.Player(new PlayerId(Keeper)).PossessedCreatureId = living.Id;
        sim.Tick();
        sim.World.Player(new PlayerId(Keeper)).PossessedCreatureId = 0;
        int before = events.Events.Count;

        sim.Run(3);

        Assert.Single(Flies(events));
        Assert.DoesNotContain(events.Events.Skip(before), e => e.ThingSound is { Stop: true });
    }
}
