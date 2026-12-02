// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

public sealed class CryptRestActionTests
{
    [Theory]
    [InlineData(ActionAnimationFlags.Complete)]
    [InlineData(ActionAnimationFlags.Wrapped)]
    [InlineData(ActionAnimationFlags.None)]
    public void CallbackRetainsActionEvenWithAnEndedOrZeroRateClip(ActionAnimationFlags flags)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId,
            PlayerIds.FirstKeeper, new TilePos(3, 3));
        creature.IdleAction = IdleActionId.CryptRest;
        creature.ActionArtSlot = 5;
        creature.ActionAnimationFlags = flags;
        creature.ActionAnimationRate = 0;
        var simulation = new GameSimulation(database, world, 42, [new CreatureExperienceSystem()]);

        simulation.Tick();

        Assert.Equal(IdleActionId.CryptRest, creature.IdleAction);
        Assert.False(creature.ActionHandlerDone);
    }

    [Fact]
    public void BeginUsesAnUncountedLoopAndASeparateStampThenCancellationClearsTheStamp()
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup();
        var simulation = new GameSimulation(database, world, 42,
            [new BeginOnce(actor), new HandSystem(), new CreatureExperienceSystem()]);
        simulation.Tick();
        Assert.Equal(IdleActionId.CryptRest, actor.IdleAction);
        Assert.Equal(0, actor.ActionCount);
        Assert.False(actor.ActionHandlerDone);
        Assert.Equal(new GameTick(simulation.CurrentTick.Value - 1), actor.CryptRestActionTick);
        Assert.True(actor.ActionAnimationFlags.HasFlag(ActionAnimationFlags.Loop));
        Assert.False(actor.LateChooserOwnsArt);
        simulation.Tick(InputFrame.Of(new PickUpCreatureCommand(PlayerIds.FirstKeeper, actor.Id)));
        Assert.Equal(IdleActionId.None, actor.IdleAction);
        Assert.Equal(GameTick.Zero, actor.CryptRestActionTick);
    }

    [Theory]
    [InlineData(0, 4, false)]
    [InlineData(0, 5, true)]
    [InlineData(4294967292, 4294967293, true)]
    public void AbsoluteUnsignedDeadlineIsStrictAndRetainsDk2CounterWrap(long stamp, long now, bool due)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(creatureType: 5);
        actor.IdleAction = IdleActionId.CryptRest;
        actor.CryptRestActionTick = new GameTick(stamp);
        actor.Health = 1;
        var simulation = new GameSimulation(database, world, 42, [new CreatureExperienceSystem()]);
        typeof(WorldState).GetProperty(nameof(WorldState.CurrentTick))!.SetValue(world, new GameTick(now));
        simulation.Tick();
        Assert.Equal(due ? 6 : 1, actor.Health);
        Assert.Equal(new GameTick(due ? now : stamp), actor.CryptRestActionTick);
    }

    [Fact]
    public void PeriodStampChangesTheHashAndSurvivesSnapshotAndIndependentCopy()
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup();
        var simulation = new GameSimulation(database, world, 42);
        ulong before = simulation.StateHash();
        actor.CryptRestActionTick = new GameTick(123);
        Assert.NotEqual(before, simulation.StateHash());
        var copy = WorldState.CopyOf(world);
        Assert.Equal(actor.CryptRestActionTick, copy.Creatures[0].CryptRestActionTick);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
        actor.CryptRestActionTick = new GameTick(456);
        Assert.Equal(new GameTick(123), copy.Creatures[0].CryptRestActionTick);
        Assert.Equal(new GameTick(123), restored.World.Creatures[0].CryptRestActionTick);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void BeginRetainsMatchingArtFlagsAndPhaseForResolvedAndStaticDefinitions(bool fallback, bool staticArt)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(fallback: fallback, staticArt: staticArt);
        actor.ActionArtSlot = CryptRestActionRules.ArtSlot;
        actor.ActionAnimationPhase = 321;
        actor.ActionAnimationFlags = ActionAnimationFlags.Stop;
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor)]);
        simulation.Tick();
        Assert.Equal(321, actor.ActionAnimationPhase);
        Assert.Equal(ActionAnimationFlags.Stop, actor.ActionAnimationFlags);
        Assert.Equal(0, actor.ActionCount);
        Assert.Equal(IdleActionId.CryptRest, actor.IdleAction);
    }

    [Theory]
    [InlineData(3, 7, 21)]
    [InlineData(41, 7, 35)]
    [InlineData(41, 20000, 34464)]
    public void TremorUsesTheVariablesRateOverTheLevelRateAndNarrowsToAWord(byte species, int rate, ushort expectedTicks)
    {
        (GameDatabase source, WorldState world, CreatureState actor) = Setup(creatureType: species);
        source.Variables.Misc[VariableTypeId.TicksPerSecond] = new MiscVariable(VariableTypeId.TicksPerSecond, rate, 0, 0);
        var level = new LevelDef([])
        {
            Name = "", Description = "", Author = "", Email = "", Information = "", Unknown_1184 = default,
            Messages = [], SoundCategory = "", TicksPerSecond = 13, PreviousRewards = default, NextRewards = default,
            IntroductionOverrideObjects = default, IntroductionOverrideTextIds = [], TerrainPath = "", Unknown_6403 = default,
            Paths = [], UnknownPathTail = [],
        };
        var database = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, level: level);
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.Run(14);
        TremorState tremor = Assert.Single(world.Tremors, slot => slot.Radius != 0);
        Assert.Equal(expectedTicks, tremor.DurationTicks);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void FreshMissingFallbackAndStaticClipsNeverEndTheCallback(bool fallback, bool staticArt)
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(
            fallback: fallback, staticArt: staticArt, missingArt: !fallback && !staticArt);
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.Run(8);
        Assert.Equal(IdleActionId.CryptRest, actor.IdleAction);
        Assert.Equal(CryptRestActionRules.ArtSlot, actor.ActionArtSlot);
        Assert.Equal(0, actor.ActionCount);
        Assert.False(actor.ActionHandlerDone);
        if (!fallback) { Assert.Equal(0, actor.ActionAnimationRate); }
        else { Assert.Equal(1024, actor.ActionAnimationRate); }
    }

    [Fact]
    public void MissingOrdinaryResourcePreventsActiveArtAdvancementWithoutEndingTheCallback()
    {
        (GameDatabase database, WorldState world, CreatureState actor) = Setup(ordinaryArt: false);
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        for (int tick = 0; tick < 8; tick++)
        {
            simulation.Tick();
            Assert.Equal(IdleActionId.CryptRest, actor.IdleAction);
            Assert.True(actor.ActionAnimationRate > 0);
            Assert.Equal(0, actor.ActionAnimationPhase);
        }
    }

    [Fact]
    public void MissingAnimalMetadataConsumesThePeriodWithoutDrawingHeadingRandom()
    {
        (GameDatabase source, WorldState world, CreatureState actor) = Setup();
        var database = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values, source.Variables);
        var simulation = new GameSimulation(database, world, 42, [new BeginOnce(actor), new CreatureExperienceSystem()]);
        simulation.Run(3);
        (ulong S0, ulong S1, ulong S2, ulong S3) expectedRandom = simulation.Rng.SaveState();
        simulation.Tick();
        Assert.Equal(new GameTick(3), actor.CryptRestActionTick);
        Assert.Empty(world.Objects);
        Assert.Equal(expectedRandom, simulation.Rng.SaveState());
        simulation.Tick();
        Assert.Equal(new GameTick(3), actor.CryptRestActionTick);
    }

    private static (GameDatabase Database, WorldState World, CreatureState Actor) Setup(
        byte creatureType = 7, bool fallback = false, bool staticArt = false, bool missingArt = false, bool ordinaryArt = true)
    {
        var art = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        art[1] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        art[39] = ordinaryArt ? art[1] : default;
        art[0] = fallback ? art[1] : default;
        art[5] = staticArt ? new CreatureAnimationTiming { ResourceType = 5 } : fallback || missingArt ? default : art[1];
        if (!ordinaryArt || missingArt) { art[1] = default; }
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { CreatureId = creatureType, ArtSlots = art };
        GameDatabase source = Dk2TerrainFixture.Database();
        var database = new GameDatabase(source.Terrain.Values, source.Rooms.Values,
            source.Creatures.Values.Where(c => c.CreatureId != creatureType).Append(definition),
            source.Variables, objects: source.Objects.Values);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.FirstKeeper]);
        CreatureState actor = world.SpawnCreature(database, creatureType, PlayerIds.FirstKeeper, new TilePos(3, 3));
        return (database, world, actor);
    }

    private sealed class BeginOnce : ISimulationSystem
    {
        private readonly CreatureState _actor;
        private bool _began;

        public BeginOnce(CreatureState actor)
        {
            _actor = actor;
        }

        public string Name
        {
            get { return nameof(BeginOnce); }
        }

        public void Execute(SimulationContext context)
        {
            if (!_began)
            {
                CryptRestActionRules.Begin(context, _actor);
                _began = true;
            }
        }
    }
}
