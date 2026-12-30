// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Simulation.Tests;

/// <summary>Trigger action 42 over the six world slots, in a creature's tree (<c>0x0049AC80</c> arm <c>0x2A</c>) and in a
/// player's (<c>0x004C89E4</c>), and the flag that says a marked creature was seen (<c>0x0048A17D</c>).</summary>
public class HeroSlotRulesTests
{
    private const byte Keeper = 3, Rival = 4;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static WorldState World()
    {
        return WorldState.FromMap(Db, Dk2TerrainFixture.Map(), [Keeper, Rival]);
    }

    private static CreatureState Creature(int id, bool seen = false)
    {
        return new CreatureState { Id = id, SeenOnExploredGround = seen };
    }

    [Fact]
    public void ANonZeroValueTakesTheFirstFreeSlotEvenForACreatureAlreadyMarked()
    {
        WorldState world = World();
        HeroSlotRules.Mark(world, Creature(7), 1);
        HeroSlotRules.Mark(world, Creature(9), 2);
        HeroSlotRules.Mark(world, Creature(7), 3);
        Assert.Equal(HeroSlot.OfCreature(7, 1), world.HeroSlots[0]);
        Assert.Equal(HeroSlot.OfCreature(9, 2), world.HeroSlots[1]);
        Assert.Equal(HeroSlot.OfCreature(7, 3), world.HeroSlots[2]);
    }

    [Fact]
    public void AFullListTakesNothing()
    {
        WorldState world = World();
        for (int id = 1; id <= 6; id++)
        {
            HeroSlotRules.Mark(world, Creature(id), 1);
        }

        HeroSlotRules.Mark(world, Creature(99), 1);
        HeroSlotRules.MarkKeeper(world, new PlayerId(Keeper));
        Assert.DoesNotContain(world.HeroSlots, s => s.CreatureId == 99 || s.Kind == HeroSlotKind.Keeper);
    }

    [Fact]
    public void ZeroFreesOnlyTheFirstSlotHoldingTheCreature()
    {
        WorldState world = World();
        HeroSlotRules.Mark(world, Creature(7), 1);
        HeroSlotRules.Mark(world, Creature(8), 1);
        HeroSlotRules.Mark(world, Creature(7), 2);
        HeroSlotRules.Mark(world, Creature(7), 0);
        Assert.True(world.HeroSlots[0].IsFree);
        Assert.Equal(8, world.HeroSlots[1].CreatureId);
        Assert.Equal(HeroSlot.OfCreature(7, 2), world.HeroSlots[2]);
        HeroSlotRules.Mark(world, Creature(42), 0);
        Assert.Equal(8, world.HeroSlots[1].CreatureId);
    }

    /// <summary>Q1055: 0x0049B056 clears the flag only past a slot found, and does not look for a second one.</summary>
    [Fact]
    public void UnmarkingForgetsTheCreatureWasSeenOnlyWhenItHeldASlot()
    {
        WorldState world = World();
        CreatureState twice = Creature(7, seen: true), never = Creature(8, seen: true);
        HeroSlotRules.Mark(world, twice, 1);
        HeroSlotRules.Mark(world, twice, 1);
        Assert.True(twice.SeenOnExploredGround);

        HeroSlotRules.Mark(world, twice, 0);
        Assert.False(twice.SeenOnExploredGround);
        Assert.Equal(HeroSlot.OfCreature(7, 1), world.HeroSlots[1]);

        HeroSlotRules.Mark(world, never, 0);
        Assert.True(never.SeenOnExploredGround);
    }

    /// <summary>A keeper's id and a creature's are different names: neither frees the other's slot.</summary>
    [Fact]
    public void AKeepersSlotIsNotACreaturesOfTheSameNumber()
    {
        WorldState world = World();
        HeroSlotRules.MarkKeeper(world, new PlayerId(Keeper));
        HeroSlotRules.Mark(world, Creature(Keeper), 1);

        HeroSlotRules.FreeCreature(world, Keeper);
        Assert.Equal(HeroSlot.OfKeeper(new PlayerId(Keeper)), world.HeroSlots[0]);
        Assert.True(world.HeroSlots[1].IsFree);

        HeroSlotRules.Mark(world, Creature(Keeper), 1);
        HeroSlotRules.FreeKeeper(world, new PlayerId(Keeper));
        Assert.True(world.HeroSlots[0].IsFree);
        Assert.Equal(HeroSlot.OfCreature(Keeper, 1), world.HeroSlots[1]);
    }

    /// <summary>The player arm takes the tree's own player and ignores the record's byte, zero included
    /// (0x004C89E4-0x004C8A1E); the slot is saved and hashed.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ActionFortyTwoInAPlayersTreeMarksThatPlayer(byte value)
    {
        WorldState world = World();
        var action = new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8],
            TriggerId = 1,
            Type = 42,
            Parameters = new Dictionary<string, long> { ["TargetId"] = value },
        };
        // The walker wants a condition in the level, reached or not.
        var idle = new GenericTriggerRecord(new byte[16])
        {
            Body = new byte[8], TriggerId = 5, Type = 72, RepeatCount = 1, ChildTriggerId = 0xFFFF,
            Parameters = new Dictionary<string, long>(),
        };
        var tree = new TriggerTree([idle, action], 0, playerRoots: [new TriggerPlayerRoot(Rival, 1)]);
        var sim = new GameSimulation(Db, world, 1, [], tree);
        ulong before = sim.StateHash();

        sim.Tick();

        Assert.Equal(HeroSlot.OfKeeper(new PlayerId(Rival)), world.HeroSlots[0]);
        Assert.DoesNotContain(sim.LastTriggerRun!.Partial, b => b.Type == 42);
        ulong marked = sim.StateHash();
        Assert.NotEqual(before, marked);
        HeroSlotRules.FreeKeeper(world, new PlayerId(Rival));
        HeroSlotRules.MarkKeeper(world, new PlayerId(Keeper));
        Assert.NotEqual(marked, sim.StateHash());
        Assert.Equal(world.HeroSlots, WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), Db, []).World.HeroSlots);
    }

    /// <summary>The fallen keeper's frame frees the first slot naming it (0x004BB2CB), and leaves other keepers'.</summary>
    [Fact]
    public void ABeatenKeeperLosesItsMark()
    {
        WorldState world = World();
        HeroSlotRules.MarkKeeper(world, new PlayerId(Rival));
        HeroSlotRules.MarkKeeper(world, new PlayerId(Keeper));
        var sim = new GameSimulation(Db, world, 1, [new DungeonHeartSystem(frames: false)]);
        sim.Tick();
        Assert.Equal(HeroSlotKind.Keeper, world.HeroSlots[0].Kind);

        world.Player(Rival).KilledByPlayerId = Keeper;
        sim.Tick();

        Assert.True(world.HeroSlots[0].IsFree);
        Assert.Equal(HeroSlot.OfKeeper(new PlayerId(Keeper)), world.HeroSlots[1]);
    }

    /// <summary>The flag is set on a crossing onto ground the local player has explored, not by standing there, nor by
    /// another keeper's explored ground, and stays when the creature leaves (0x0048A17D-0x0048A19A).</summary>
    [Fact]
    public void ACreatureIsSeenWhenItEntersATileTheLocalPlayerHasExplored()
    {
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(24, 24), [PlayerIds.Good, Keeper, Rival], fogOfWarEnabled: true);
        world.LocalPlayerId = new PlayerId(Keeper);
        CreatureState hero = world.SpawnCreature(Db, 7, PlayerIds.Good, new TilePos(5, 5));
        world.Tile(5, 5).SetExploredBy(Keeper);
        world.Tile(6, 5).SetExploredBy(Rival);
        world.Tile(7, 5).SetExploredBy(Keeper);
        var sim = new GameSimulation(Db, world, 1, [new CreatureUpdateSystem(new PreviousPositionStep(), new SeenOnExploredGroundStep())]);

        sim.Run(2);
        Assert.False(hero.SeenOnExploredGround);

        Step(6);
        Assert.False(hero.SeenOnExploredGround);

        Step(7);
        Assert.True(hero.SeenOnExploredGround);
        Assert.True(Assert.Single(WorldState.CopyOf(world).Creatures).SeenOnExploredGround);
        Assert.True(Assert.Single(WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), Db, []).World.Creatures).SeenOnExploredGround);

        Step(8);
        Assert.True(hero.SeenOnExploredGround);

        void Step(int x)
        {
            hero.PosX = CreatureState.CentreOf(x);
            sim.Tick();
        }
    }
}
