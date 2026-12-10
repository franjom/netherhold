// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>The neutral player's branch of the dispatcher, <c>0x004790A0</c>: a neutral creature joins the
/// owner of the first creature it sees, newest first, past game turn 4.</summary>
public sealed class NeutralAdoptionTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte OtherKeeper = PlayerIds.FirstKeeper + 1;

    private static (GameDatabase Db, WorldState World) World()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 12),
            [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, OtherKeeper]);
        // An open corridor, x 2..17, y 5..7.
        for (int y = 5; y <= 7; y++)
        {
            for (int x = 2; x <= 17; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.DirtPath;
                tile.OwnerPlayerId = PlayerIds.Unowned;
            }
        }
        return (db, world);
    }

    private static CreatureState Spawn(GameDatabase db, WorldState world, byte owner, int x)
    {
        return world.SpawnCreature(db, Dk2TerrainFixture.Goblin().CreatureId, owner, new TilePos(x, 6));
    }

    private static void Run(GameDatabase db, WorldState world, int ticks)
    {
        Dk2TerrainFixture.SetKnownIdentities(world);
        var sim = new GameSimulation(db, world, 1, [new NeutralAdoptionSystem()]);
        for (int t = 0; t < ticks; t++)
        {
            sim.Tick();
        }
    }

    [Fact]
    public void ANeutralJoinsTheOwnerOfACreatureItSeesOnlyAfterTurnFour()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState neutral = Spawn(db, world, PlayerIds.Neutral, 6);
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), neutral, CreatureJobSystem.NeutralIdleState));
        Spawn(db, world, Keeper, 9);

        Run(db, world, NeutralAdoptionSystem.FirstTurn);   // DK2 turns 1..4
        Assert.Equal(CreatureJobSystem.NeutralIdleState, neutral.Dk2StateId);
        Assert.Equal(PlayerIds.Neutral, neutral.OwnerPlayerId);

        Run(db, world, 1);   // turn 5
        Assert.Equal(Keeper, neutral.OwnerPlayerId);
        Assert.Equal(CreatureStateMachine.Idle, neutral.Dk2StateId);
        Assert.Contains(neutral.CreatureTypeId, world.Player(Keeper).IntroducedCreatureTypes);
        Assert.Equal(neutral, world.OwnedCreatures(new PlayerId(Keeper)).First());
    }

    [Fact]
    public void TheNewestCreatureInReachIsTakenFirst()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState neutral = Spawn(db, world, PlayerIds.Neutral, 6);
        Spawn(db, world, OtherKeeper, 8);
        Spawn(db, world, Keeper, 4);   // spawned last, so newest

        Run(db, world, 5);
        Assert.Equal(Keeper, neutral.OwnerPlayerId);
    }

    /// <summary><c>0x0048D050</c> fires creature trigger event 10, Claimed, for a neutral old owner.</summary>
    [Fact]
    public void TheAdoptionFiresTheClaimedEvent()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState neutral = Spawn(db, world, PlayerIds.Neutral, 6);
        Spawn(db, world, Keeper, 9);
        neutral.TriggerId = 5;
        var triggers = new TriggerTree([
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 5, Type = (byte)CreatureTriggerEvent.Claimed,
                RepeatCount = 255, ChildTriggerId = 0xFFFF, NextTriggerId = 0,
                Parameters = new Dictionary<string, long>(),
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 0xFFFF, Type = 7, RepeatCount = 0,
                ChildTriggerId = 0, NextTriggerId = 0,
                Parameters = new Dictionary<string, long> { ["FlagId"] = 0, ["Flag"] = 0x12, ["Value"] = 1 },
            },
        ], 0);
        Dk2TerrainFixture.SetKnownIdentities(world);
        var sim = new GameSimulation(db, world, new SimRandom(1), [new NeutralAdoptionSystem()], triggers);
        for (int t = 0; t < 5; t++)
        {
            sim.Tick();
        }

        Assert.Equal(Keeper, neutral.OwnerPlayerId);
        Assert.Equal(1, world.Triggers.Read(0));
    }

    /// <summary>The neutral branch skips the needs routine (<c>0x00477125</c>): the creature that joins this
    /// turn runs its new keeper's hunger clock only from the next.</summary>
    [Fact]
    public void ACreatureThatJoinsThisTurnRunsItsNeedsFromTheNext()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState neutral = Spawn(db, world, PlayerIds.Neutral, 6);
        Dk2TerrainFixture.SetKnownIdentities(world);
        var sim = new GameSimulation(db, world, new SimRandom(1),
            [new CreatureUpdateSystem(new NeutralAdoptionSystem(), new CreatureEatSystem())]);
        for (int t = 0; t < NeutralAdoptionSystem.FirstTurn; t++)
        {
            sim.Tick();
        }

        Spawn(db, world, Keeper, 9);
        neutral.LastAteTick = -1_000_000;   // long overdue
        int need = neutral.HungerNeed;
        sim.Tick();
        Assert.Equal(Keeper, neutral.OwnerPlayerId);
        Assert.Equal(need, neutral.HungerNeed);
        Assert.Equal(-1_000_000, neutral.LastAteTick);

        sim.Tick();
        Assert.True(neutral.HungerNeed > need);
    }

    /// <summary>A neutral corpse is a dead body in DK2 and never reaches the dispatcher.</summary>
    [Fact]
    public void ANeutralCorpseIsNotAdopted()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState neutral = Spawn(db, world, PlayerIds.Neutral, 6);
        Spawn(db, world, Keeper, 9);
        neutral.Dk2StateId = CreatureStateMachine.NoState;   // a corpse holds no state (ActivityRules)

        Run(db, world, 5);
        Assert.Equal(PlayerIds.Neutral, neutral.OwnerPlayerId);
    }

    [Theory]
    [InlineData(PlayerIds.Good, 9, false, false)]    // the hero player never adopts it
    [InlineData(Keeper, 10, false, false)]           // |dx| 4 is not strictly inside a 4-tile range
    [InlineData(Keeper, 9, true, false)]             // a wall between them blocks sight
    [InlineData(Keeper, 9, false, true)]             // a neutral a keeper holds stays neutral
    public void NoAdoptionWithoutAForeignKeepersCreatureInSight(byte owner, int x, bool wall, bool held)
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState neutral = Spawn(db, world, PlayerIds.Neutral, 6);
        Spawn(db, world, owner, x);
        if (wall)
        {
            for (int y = 5; y <= 7; y++)
            {
                world.Tile(8, y).TerrainId = Dk2TerrainFixture.Rock;
            }
        }
        if (held)
        {
            neutral.PrisonOwnerPlayerId = Keeper;
        }

        Run(db, world, 5);
        Assert.Equal(PlayerIds.Neutral, neutral.OwnerPlayerId);
    }
}
