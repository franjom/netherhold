// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class RepairActionClockTests
{
    private static readonly TilePos Target = new TilePos(3, 3);

    [Theory]
    [InlineData(3)]
    [InlineData(21)]
    public void ARepairActionStrikesOnceWhileItsClipRuns(int frames)
    {
        GameSimulation sim = Start(frames);
        CreatureState imp = sim.World.Creatures[0];
        sim.Tick();
        Assert.Equal(8, CreatureCurrentAction.IndexOf(imp, sim.Database.CreatureById(1), sim.CurrentTick));
        Assert.Equal(500, sim.World.Tile(Target).Health);
        sim.Tick();
        Assert.Equal(503, sim.World.Tile(Target).Health);
        Assert.True(imp.ActionHandlerDone);
        sim.Tick();
        Assert.Equal(503, sim.World.Tile(Target).Health);
    }

    [Fact]
    public void TheActionKeepsItsPointWhenTheJobChanges()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        imp.ClearJob();
        imp.Dk2StateId = 203;
        sim.Tick();
        Assert.Equal(503, sim.World.Tile(Target).Health);
        sim.Tick();
        Assert.Equal(503, sim.World.Tile(Target).Health);
    }

    [Fact]
    public void State24BeginsOnItsFirstHandlerCallWithoutAnAgeOrStanceGate()
    {
        GameSimulation sim = Start(21);
        CreatureState imp = sim.World.Creatures[0];
        imp.StateEnteredTick = sim.CurrentTick.Value;
        imp.PosX = CreatureState.CentreOf(1);
        imp.PosY = CreatureState.CentreOf(1);
        sim.Tick();
        Assert.Equal(ClaimActionKind.RepairWall, imp.ClaimAction.Kind);
        Assert.Equal(500, sim.World.Tile(Target).Health);
    }

    [Fact]
    public void ABusyRepairIgnoresALostJobAndChangedStanceUntilItsClipEnds()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        imp.TargetTileIndex = -1;
        imp.PosX = CreatureState.CentreOf(1);
        imp.PosY = CreatureState.CentreOf(1);
        sim.Run(2);
        Assert.Equal(24, imp.Dk2StateId);
        Assert.Equal(ClaimActionKind.RepairWall, imp.ClaimAction.Kind);
        Assert.Equal(503, sim.World.Tile(Target).Health);
    }

    [Theory]
    [InlineData(4, 500)]
    [InlineData(3, 0)]
    [InlineData(3, 1)]
    public void AnInvalidPointStopsWithoutExperienceAndWaitsForACycle(byte owner, int health)
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        sim.World.Tile(Target).OwnerPlayerId = owner;
        sim.World.Tile(Target).Health = health <= 1
            ? sim.Database.TerrainById(Dk2TerrainFixture.ReinforcedWall).MaxHealth + health : health;
        sim.Tick();
        Assert.Equal(0, imp.ExperiencePoints);
        Assert.False(imp.ActionHandlerDone);
        Assert.True((imp.ActionAnimationFlags & ActionAnimationFlags.Stop) != 0);
        imp.TargetTileIndex = -1;
        imp.ActionAnimationFlags |= ActionAnimationFlags.Complete;
        sim.Tick();
        Assert.Equal(ClaimActionKind.None, imp.ClaimAction.Kind);
    }

    [Fact]
    public void AChangedOwnedFloorStillReceivesTheActionsRepair()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        sim.World.Tile(Target).TerrainId = Dk2TerrainFixture.ClaimedPath;
        sim.Tick();
        Assert.Equal(503, sim.World.Tile(Target).Health);
        Assert.Equal(20, sim.World.Creatures[0].ExperiencePoints);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingArtStillBeginsAndCompletesTheFirstLaterPoll(bool invalidate)
    {
        GameSimulation sim = Start(0);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        Assert.Equal(ClaimActionKind.RepairWall, imp.ClaimAction.Kind);
        imp.TargetTileIndex = -1;
        if (invalidate)
        {
            sim.World.Tile(Target).OwnerPlayerId = 4;
        }
        sim.Tick();
        Assert.Equal(invalidate ? 500 : 503, sim.World.Tile(Target).Health);
        Assert.Equal(ClaimActionKind.None, imp.ClaimAction.Kind);
    }

    [Fact]
    public void FreezingTheClipStillAllowsOneHandlerStrike()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        imp.FrozenTicks = 20;
        int phase = imp.ActionAnimationPhase;
        sim.Run(3);
        Assert.Equal(503, sim.World.Tile(Target).Health);
        Assert.Equal(phase, imp.ActionAnimationPhase);
    }

    [Fact]
    public void ReplacingTheActionCancelsRepairBeforeTheNextPoll()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        ActionAnimationClock.BeginCounted(imp, sim.Database.CreatureById(1), 6, 1, sim.Rng);
        imp.ActionUntilTick = 100;
        sim.Tick();
        Assert.Equal(500, sim.World.Tile(Target).Health);
        Assert.Equal(0, imp.ExperiencePoints);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(8192, 10)]
    public void RepairArithmeticDoesNotClampTheWorkRate(int efficiency, int delta)
    {
        GameSimulation sim = Start(21);
        ref TileState tile = ref sim.World.Tile(Target);
        TileWorkRules.Apply(sim.World, sim.Database, ref tile, TileWorkKind.RepairWall, (byte)3,
            efficiency, strike: TileWorkStrike.RepairAction);
        Assert.Equal(500 + delta, tile.Health);
    }

    [Fact]
    public void RunningRepairResumesIdenticallyAfterCopyAndSave()
    {
        GameSimulation sim = Start(21);
        sim.Run(2);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new ImpTaskSystem()]);
        var copied = GameSimulation.Resume(sim.Database, WorldState.CopyOf(sim.World),
            SimRandom.Restore(sim.Rng.SaveState()), [new ImpTaskSystem()]);
        for (int i = 0; i < 25; i++)
        {
            Assert.Equal(sim.StateHash(), restored.StateHash());
            Assert.Equal(sim.StateHash(), copied.StateHash());
            sim.Tick(); restored.Tick(); copied.Tick();
        }
    }

    [Fact]
    public void ACompletingStrikeAwardsExperienceButWaitsForTheClip()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        int full = sim.Database.TerrainById(Dk2TerrainFixture.ReinforcedWall).MaxHealth;
        sim.World.Tile(Target).Health = full - 3;
        sim.Tick();
        Assert.Equal(full, sim.World.Tile(Target).Health);
        Assert.Equal(20, imp.ExperiencePoints);
        Assert.False(imp.ActionHandlerDone);
        Assert.True((imp.ActionAnimationFlags & ActionAnimationFlags.Stop) != 0);
        sim.Tick();
        Assert.Equal(20, imp.ExperiencePoints);
    }

    [Fact]
    public void ExperiencePrecedesAnImpenetrableTilesRefusedWork()
    {
        GameSimulation sim = Start(21, impassableMaximum: 1000);
        sim.Tick();
        sim.World.Tile(Target).TerrainId = Dk2TerrainFixture.ImpenetrableRock;
        sim.World.Tile(Target).Health = 1;
        sim.Tick();
        Assert.Equal(1, sim.World.Tile(Target).Health);
        Assert.Equal(20, sim.World.Creatures[0].ExperiencePoints);
        Assert.True(sim.World.Creatures[0].ActionHandlerDone);
    }

    [Fact]
    public void AClipWithARetainedWrapAllowsTheNextActionToCompleteAtItsFirstPoll()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        imp.ActionAnimationFlags |= ActionAnimationFlags.Wrapped;
        sim.Tick();
        Assert.Equal(503, sim.World.Tile(Target).Health);
        Assert.Equal(ClaimActionKind.RepairWall, imp.ClaimAction.Kind);
        Assert.False(imp.ActionHandlerDone);
        sim.Tick();
        Assert.Equal(506, sim.World.Tile(Target).Health);
        Assert.False(imp.ActionHandlerDone);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(21, 5)]
    public void TheFirstActionsCompletionFollowsItsClipLength(int frames, int expected)
    {
        GameSimulation sim = Start(frames);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        imp.TargetTileIndex = -1;
        int complete = 0;
        while (imp.ClaimAction.Kind != ClaimActionKind.None && complete < 30)
        {
            sim.Tick();
            complete++;
        }
        Assert.Equal(expected, complete);
        Assert.Equal(503, sim.World.Tile(Target).Health);
        Assert.Equal(20, imp.ExperiencePoints);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void TheExistingActionFieldsKeepRepairStateHashSensitive(int field)
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        ulong before = sim.StateHash();
        switch (field)
        {
            case 0: imp.ClaimAction.Kind = ClaimActionKind.None; break;
            case 1: imp.ClaimAction.Target = new TilePos(2, 3); break;
            case 2: imp.ClaimAction.Target = new TilePos(3, 2); break;
            case 3: imp.ClaimAction.AnimationComplete = true; break;
            case 4: imp.ClaimAction.OwnsClip = false; break;
        }
        Assert.NotEqual(before, sim.StateHash());
    }

    [Fact]
    public void TheStrikePrecedesCombatAndIsNotRetimedAfterCombatChangesTheJob()
    {
        GameSimulation sim = Start(21);
        var worker = new ImpTaskSystem();
        var combat = new CombatSystem();
        var observation = new LeaveAfterCombat();
        ((List<ISimulationSystem>)sim.Systems)[0] = new CreatureUpdateSystem(
            worker.Prelude, combat, observation, combat.States, worker);
        sim.Tick();
        observation.Armed = true;
        sim.Tick();
        Assert.Equal(503, observation.Health);
        Assert.Equal(20, observation.Experience);
        sim.Run(3);
        Assert.Equal(503, sim.World.Tile(Target).Health);
    }

    [Fact]
    public void ASlapChangesTheAmountWithoutAddingAnotherStrikeToTheAction()
    {
        GameSimulation sim = Start(21);
        sim.Tick();
        CreatureState imp = sim.World.Creatures[0];
        imp.WorkFasterTicks = 20;
        imp.DroppedTask = ImpTaskKind.Fix;
        sim.Run(3);
        Assert.Equal(504, sim.World.Tile(Target).Health);
        Assert.Equal(20, imp.ExperiencePoints);
    }

    private sealed class LeaveAfterCombat : ICreatureUpdateStep
    {
        public bool Armed;
        public int Health;
        public int Experience;
        public string Name
        {
            get { return "LeaveRepairAfterCombat"; }
        }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            if (!Armed)
            {
                return;
            }
            Armed = false;
            Health = context.World.Tile(Target).Health;
            Experience = creature.ExperiencePoints;
            creature.ClearJob();
            creature.Dk2StateId = 203;
        }
    }

    private static GameSimulation Start(int frames, ushort impassableMaximum = 0)
    {
        GameDatabase fixture = Dk2TerrainFixture.Database();
        var art = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        art[12] = new CreatureAnimationTiming
        {
            ResourceType = frames == 0 ? (byte)0 : (byte)6, Flags = CreatureAnimationFlags.Present,
            FrameCount = (ushort)frames, FramesPerSecond = 20,
        };
        var db = new GameDatabase(fixture.Terrain.Values.Select(t =>
            t.TerrainId == Dk2TerrainFixture.ImpenetrableRock && impassableMaximum != 0
                ? t with { MaxHealth = impassableMaximum } : t), fixture.Rooms.Values,
            fixture.Creatures.Values.Select(c => c.CreatureId == 1 ? c with { ArtSlots = art } : c),
            fixture.Variables, objects: fixture.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, (byte)3, (byte)4]);
        ref TileState tile = ref world.Tile(Target);
        tile.TerrainId = Dk2TerrainFixture.ReinforcedWall;
        tile.OwnerPlayerId = 3;
        tile.Health = 500;
        CreatureState imp = world.SpawnCreature(db, 1, 3, new TilePos(3, 2));
        imp.TargetWork = TileWorkKind.RepairWall;
        imp.TargetTileIndex = world.TileIndex(Target);
        imp.Dk2StateId = ImpStates.For(TileWorkKind.RepairWall).Work;
        imp.StateEnteredTick = -1;
        imp.TimerTicks = 2;
        return new GameSimulation(db, world, 99, [new ImpTaskSystem()]);
    }
}
