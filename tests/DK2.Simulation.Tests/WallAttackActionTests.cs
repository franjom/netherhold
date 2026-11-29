// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class WallAttackActionTests
{
    private static readonly TilePos Target = new TilePos(4, 3);

    [Fact]
    public void ImpenetrableWallPassesTheActionGuardButTheTileApplierRefusesDamage()
    {
        (GameSimulation sim, CreatureState creature) = Setup();
        sim.World.Tile(Target).TerrainId = Dk2TerrainFixture.ImpenetrableRock;

        sim.Tick();

        Assert.Equal(900, sim.World.Tile(Target).Health);
        Assert.True(creature.ActionHandlerDone);
        Assert.Equal(ActionAnimationFlags.None, creature.ActionAnimationFlags & ActionAnimationFlags.Stop);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(100, false)]
    [InlineData(0, true)]
    [InlineData(100, true)]
    public void StrikeUsesRawStoredRateAndItsIndependentPointWithoutExperience(int fasterTicks, bool possessed)
    {
        (GameSimulation sim, CreatureState creature) = Setup();
        sim.Database.Variables.Misc[VariableTypeId.DigEnemyWallHealth] =
            sim.Database.Variables.Misc[VariableTypeId.DigEnemyWallHealth] with { Value = -132 };
        creature.TargetTileIndex = 0;
        creature.WorkFasterTicks = fasterTicks;
        creature.Possessed = possessed;
        int before = sim.World.Tile(Target).Health;

        sim.Tick();

        Assert.Equal(before - 33, sim.World.Tile(Target).Health);
        Assert.Equal(0, creature.ExperiencePoints);
        Assert.True(creature.ActionHandlerDone);
    }

    [Theory]
    [InlineData(ActionAnimationFlags.Loop, false)]
    [InlineData(ActionAnimationFlags.Wrapped, true)]
    [InlineData(ActionAnimationFlags.Complete, true)]
    public void InvalidTargetUsesTheOriginalCycleFlagsForHandlerCompletion(ActionAnimationFlags flags, bool done)
    {
        (GameSimulation sim, CreatureState creature) = Setup();
        sim.World.Tile(Target).OwnerPlayerId = PlayerIds.Neutral;
        creature.ActionAnimationFlags = flags;

        sim.Tick();

        Assert.Equal(done ? ClaimActionKind.None : ClaimActionKind.AttackWall, creature.ClaimAction.Kind);
        if (!done)
        {
            Assert.False(creature.ActionHandlerDone);
            Assert.True((creature.ActionAnimationFlags & ActionAnimationFlags.Stop) != 0);
        }
    }

    [Fact]
    public void ACompletedAnimationDoesNotSuppressThePendingStrike()
    {
        (GameSimulation sim, CreatureState creature) = Setup();
        creature.ActionAnimationFlags = ActionAnimationFlags.Complete;

        sim.Run(3);

        Assert.Equal(898, sim.World.Tile(Target).Health);
        Assert.Equal(ClaimActionKind.None, creature.ClaimAction.Kind);
    }

    [Fact]
    public void ADisappearedTargetStopsWorkAndLetsTheClipFinish()
    {
        (GameSimulation sim, CreatureState creature) = Setup();
        sim.World.Tile(Target).TerrainId = Dk2TerrainFixture.ClaimedPath;
        creature.ActionAnimationRate = 4096;

        sim.Tick();
        Assert.False(creature.ActionHandlerDone);
        Assert.True((creature.ActionAnimationFlags & ActionAnimationFlags.Complete) != 0,
            $"flags={creature.ActionAnimationFlags}, rate={creature.ActionAnimationRate}, phase={creature.ActionAnimationPhase}");
        sim.Tick();

        Assert.Equal(ClaimActionKind.None, creature.ClaimAction.Kind);
        Assert.Equal(900, sim.World.Tile(Target).Health);
    }

    [Fact]
    public void OneActionStrikesOnlyOnceWhileItsAnimationContinues()
    {
        (GameSimulation sim, CreatureState creature) = Setup();

        sim.Run(3);

        Assert.Equal(898, sim.World.Tile(Target).Health);
        Assert.True(creature.ActionHandlerDone);
        Assert.Equal(ClaimActionKind.AttackWall, creature.ClaimAction.Kind);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void BreachCallbackMessagesTheOwnerAfterConversion(byte owner)
    {
        (GameSimulation sim, CreatureState creature) = Setup();
        sim.World.Tile(Target).OwnerPlayerId = owner;
        sim.World.Tile(Target).Health = 1;

        sim.Tick();

        Assert.Equal(PlayerIds.Neutral, sim.World.Tile(Target).OwnerPlayerId);
        Assert.Contains(sim.World.Messages.Entries,
            message => message.Kind == PlayerMessageKind.WallBreached && message.PlayerId == PlayerIds.Neutral);
        Assert.Equal(0, creature.ExperiencePoints);
    }

    [Fact]
    public void BreachEventsReachActorAndPostConversionOwnerRatherThanPreviousOwner()
    {
        (GameSimulation original, _) = Setup();
        original.World.Tile(Target).Health = 1;
        TriggerRecord[] records =
        [
            BreachEvent(5, PlayerTriggerEvent.DungeonBreached, ushort.MaxValue),
            BreachEvent(6, PlayerTriggerEvent.EnemyBreached, ushort.MaxValue - 1),
            BreachEvent(7, PlayerTriggerEvent.EnemyBreached, ushort.MaxValue - 2),
            WriteFlag(ushort.MaxValue, 1), WriteFlag(ushort.MaxValue - 1, 2), WriteFlag(ushort.MaxValue - 2, 3),
        ];
        var tree = new TriggerTree(records, 0, playerRoots:
            [new TriggerPlayerRoot(3, 5), new TriggerPlayerRoot(PlayerIds.Neutral, 6), new TriggerPlayerRoot(4, 7)]);
        var sim = new GameSimulation(original.Database, original.World, 1, [new CreatureUpdateSystem()], tree);

        sim.Tick();

        Assert.Equal(1, sim.World.Triggers.Read(1));
        Assert.Equal(1, sim.World.Triggers.Read(2));
        Assert.Equal(0, sim.World.Triggers.Read(3));
    }

    private static GenericTriggerRecord BreachEvent(ushort id, PlayerTriggerEvent kind, ushort child)
    {
        return new GenericTriggerRecord(new byte[16])
        {
            Body = new byte[8], TriggerId = id, Type = (byte)kind, RepeatCount = byte.MaxValue,
            ChildTriggerId = child, Parameters = new Dictionary<string, long>(),
        };
    }

    private static ActionTriggerRecord WriteFlag(ushort id, byte flag)
    {
        return new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8], TriggerId = id, Type = 7,
            Parameters = new Dictionary<string, long> { ["FlagId"] = flag, ["Flag"] = 10, ["Value"] = 1 },
        };
    }

    [Fact]
    public void IndependentPointAndClockSurviveSaveAndCopy()
    {
        (GameSimulation sim, CreatureState creature) = Setup();
        sim.Tick();
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new CreatureUpdateSystem()]);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        Assert.Equal(ClaimActionKind.AttackWall, restored.World.Creatures[0].ClaimAction.Kind);
        Assert.Equal(Target, restored.World.Creatures[0].ClaimAction.Target);
        for (int i = 0; i < 5; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
        Assert.Equal(creature.ClaimAction.Kind, WorldState.CopyOf(sim.World).Creatures[0].ClaimAction.Kind);
    }

    private static (GameSimulation Simulation, CreatureState Creature) Setup()
    {
        GameDatabase fixture = Dk2TerrainFixture.Database();
        var art = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        art[5] = new CreatureAnimationTiming
        {
            ResourceType = 6, Flags = CreatureAnimationFlags.Present,
            FrameCount = 11, FramesPerSecond = 20,
        };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values,
            fixture.Creatures.Values.Select(definition => definition.CreatureId == 1 ? definition with { ArtSlots = art } : definition),
            fixture.Variables, objects: fixture.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, (byte)3, (byte)4]);
        ref TileState tile = ref world.Tile(Target);
        tile.TerrainId = Dk2TerrainFixture.ReinforcedWall;
        tile.OwnerPlayerId = 4;
        tile.Health = 900;
        CreatureState creature = world.SpawnCreature(db, 1, 3, new TilePos(3, 3));
        creature.ClaimAction = new ClaimActionState { Kind = ClaimActionKind.AttackWall, Target = Target, OwnsClip = true };
        creature.ActionArtSlot = 5;
        creature.ActionAnimationRate = 100;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop;
        return (new GameSimulation(db, world, 1, [new CreatureUpdateSystem()]), creature);
    }
}
