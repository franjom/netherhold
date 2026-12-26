// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class CombatPitExperienceTests
{
    private const byte Keeper = 4;
    private const byte Rival = 5;
    private const byte FighterId = 61;
    private const int AwardAtLevelOne = 40;
    private const int FightingState = 199;
    private static readonly TilePos FirstFloor = new TilePos(6, 4);
    private static readonly TilePos SecondFloor = new TilePos(5, 4);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void BothDroppedPitFightersEarnTheOrdinaryFightsAwardEachOriginalTurn(int level)
    {
        (GameSimulation pit, CreatureState first, CreatureState second) = FightingPair(inPit: true);
        (GameSimulation ordinary, CreatureState fighter, CreatureState opponent) = FightingPair(inPit: false);
        foreach (CreatureState creature in new[] { first, second, fighter, opponent })
        {
            creature.Level = level;
            creature.ExperiencePoints = 0;
        }

        int perTurn = level == 1 ? AwardAtLevelOne
            : AwardAtLevelOne * CreatureLevelRules.Percent(pit.Database, CreatureStatId.ExpPerSecond, level) / 100;
        for (int turn = 1; turn <= 3; turn++)
        {
            Assert.Equal(FightingState, first.Dk2StateId);
            Assert.Equal(FightingState, second.Dk2StateId);
            Assert.Equal(FightingState, fighter.Dk2StateId);
            Assert.Equal(FightingState, opponent.Dk2StateId);
            pit.Tick();
            ordinary.Tick();
            Assert.Equal(turn * perTurn, fighter.ExperiencePoints);
            Assert.Equal(fighter.ExperiencePoints, first.ExperiencePoints);
            Assert.Equal(fighter.ExperiencePoints, second.ExperiencePoints);
            Assert.Equal(fighter.ExperiencePoints, opponent.ExperiencePoints);
        }
    }

    [Fact]
    public void BothDroppedPitFightersLevelUpOnTheSameAwardAsAnOrdinaryFighter()
    {
        (GameSimulation pit, CreatureState first, CreatureState second) = FightingPair(inPit: true);
        (GameSimulation ordinary, CreatureState fighter, CreatureState opponent) = FightingPair(inPit: false);
        int needed = CreatureLevelRules.ExperienceForNextLevel(pit.Database, pit.Database.CreatureById(FighterId), 1);
        foreach (CreatureState creature in new[] { first, second, fighter, opponent })
        {
            creature.ExperiencePoints = needed - AwardAtLevelOne;
        }

        pit.Tick();
        ordinary.Tick();
        foreach (CreatureState creature in new[] { first, second, fighter, opponent })
        {
            Assert.Equal(2, creature.Level);
            Assert.Equal(0, creature.ExperiencePoints);
        }
    }

    [Theory]
    [InlineData(PrisonRules.InTheCellState)]
    [InlineData(TortureRules.TorturedState)]
    public void CaptivesInTheirOwnStatesEarnNothing(int state)
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState captive = world.SpawnCreature(database, FighterId, Rival, new TilePos(2, 2));
        CreatureState target = world.SpawnCreature(database, FighterId, Keeper, new TilePos(3, 2));
        captive.PrisonOwnerPlayerId = Keeper;
        StatePlacement.Place(captive, state);
        captive.FightTargetKind = FightTargetKind.Creature;
        captive.FightTargetId = target.Id;
        Assert.False(captive.CombatPitFighter);
        Assert.True(PrisonRules.HasKeeperBinding(captive));

        new GameSimulation(database, world, 42, [new CreatureExperienceSystem()]).Tick();

        Assert.Equal(0, captive.ExperiencePoints);
        Assert.Equal(1, captive.Level);
    }

    [Theory]
    [InlineData(FightingState)]
    [InlineData(200)]
    public void AKeeperBindingWithoutAPitMarkDoesNotRefuseACombatAward(int state)
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState fighter = world.SpawnCreature(database, FighterId, Rival, new TilePos(2, 2));
        CreatureState target = world.SpawnCreature(database, FighterId, Keeper, new TilePos(3, 2));
        fighter.PrisonOwnerPlayerId = Keeper;
        StatePlacement.Place(fighter, state);
        fighter.FightTargetKind = FightTargetKind.Creature;
        fighter.FightTargetId = target.Id;
        Assert.False(fighter.CombatPitFighter);

        new GameSimulation(database, world, 42, [new CreatureExperienceSystem()]).Tick();

        Assert.Equal(AwardAtLevelOne, fighter.ExperiencePoints);
        Assert.Equal(1, fighter.Level);
    }

    [Fact]
    public void AnEnemyCaptiveDroppedInItsRivalsPitEarnsTheNormalCombatAward()
    {
        var sink = new ListEventSink();
        (GameSimulation simulation, CreatureState first, CreatureState captive) =
            FightingPair(inPit: true, enemyCaptive: true, sink: sink);
        Assert.Equal(Rival, captive.OwnerPlayerId);
        Assert.Equal(Keeper, captive.PrisonOwnerPlayerId);
        Assert.Contains(sink.Events, e => e.Kind == "dropped_in_pit"
            && e.Detail.Contains($"creature={captive.Id} ", StringComparison.Ordinal));
        first.ExperiencePoints = captive.ExperiencePoints = 0;

        simulation.Tick();

        Assert.Equal(AwardAtLevelOne, first.ExperiencePoints);
        Assert.Equal(AwardAtLevelOne, captive.ExperiencePoints);
    }

    [Fact]
    public void ACombatAwardAddsNothingAtThePitLevelCap()
    {
        (GameSimulation simulation, CreatureState first, CreatureState second) = FightingPair(inPit: true);
        int cap = simulation.Database[VariableTypeId.CombatPitMaxExperienceLevel];
        foreach (CreatureState fighter in new[] { first, second })
        {
            fighter.Level = cap;
            fighter.ExperiencePoints = 100;
            Assert.True(CreatureExperienceSystem.CombatExperiencePerOriginalTick(simulation.World,
                simulation.Database, simulation.Database.CreatureById(FighterId), fighter) > 0);
        }

        new GameSimulation(simulation.Database, simulation.World, 42, [new CreatureExperienceSystem()]).Tick();

        foreach (CreatureState fighter in new[] { first, second })
        {
            Assert.Equal(100, fighter.ExperiencePoints);
            Assert.Equal(cap, fighter.Level);
        }
    }

    [Theory]
    [InlineData("held")]
    [InlineData("down")]
    [InlineData("leaving")]
    [InlineData("possessed")]
    public void APitMarkDoesNotBypassTheOtherExperienceGuards(string guard)
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState fighter = world.SpawnCreature(database, FighterId, Keeper, FirstFloor);
        CreatureState target = world.SpawnCreature(database, FighterId, Rival, SecondFloor);
        fighter.CombatPitFighter = true;
        fighter.PrisonOwnerPlayerId = Keeper;
        StatePlacement.Place(fighter, FightingState);
        fighter.FightTargetKind = FightTargetKind.Creature;
        fighter.FightTargetId = target.Id;
        switch (guard)
        {
            case "held": fighter.InHand = true; break;
            case "down": fighter.Health = 0; break;
            case "leaving": StatePlacement.As(fighter, CreatureActivity.Leaving); break;
            case "possessed": fighter.Possessed = true; break;
        }

        new GameSimulation(database, world, 42, [new CreatureExperienceSystem()]).Tick();

        Assert.Equal(0, fighter.ExperiencePoints);
    }

    private static (GameSimulation, CreatureState, CreatureState) FightingPair(
        bool inPit, bool enemyCaptive = false, ListEventSink? sink = null)
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState first = world.SpawnCreature(database, FighterId, Keeper, new TilePos(10, 4));
        CreatureState second = world.SpawnCreature(database, FighterId,
            inPit && !enemyCaptive ? Keeper : Rival, new TilePos(11, 4));
        var simulation = new GameSimulation(database, world, 42, SimulationSystems.Default());
        if (sink is not null)
        {
            simulation.ObserveWith(sink);
        }
        if (inPit)
        {
            Drop(simulation, first, FirstFloor);
            for (int turn = 0; turn < 30 && first.PrisonOwnerPlayerId != Keeper; turn++)
            {
                simulation.Tick();
            }
            Assert.Equal(Keeper, first.PrisonOwnerPlayerId);
            if (enemyCaptive)
            {
                second.PrisonOwnerPlayerId = Keeper;
                StatePlacement.Place(second, PrisonRules.InTheCellState);
            }
            Drop(simulation, second, SecondFloor);
        }

        for (int turn = 0; turn < 100
            && (first.Dk2StateId != FightingState || second.Dk2StateId != FightingState); turn++)
        {
            simulation.Tick();
        }

        Assert.Equal(FightingState, first.Dk2StateId);
        Assert.Equal(FightingState, second.Dk2StateId);
        if (inPit)
        {
            Assert.True(first.CombatPitFighter && second.CombatPitFighter);
            Assert.Equal(Keeper, first.PrisonOwnerPlayerId);
        }

        return (simulation, first, second);
    }

    private static void Drop(GameSimulation simulation, CreatureState creature, TilePos floor)
    {
        simulation.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, creature.Id)));
        Assert.True(creature.InHand, $"state={creature.Dk2StateId} owner={creature.OwnerPlayerId} health={creature.Health}");
        simulation.Tick(InputFrame.Of(new DropCommand(Keeper, floor)));
        simulation.Tick();
        Assert.False(creature.InHand);
    }

    private static (GameDatabase, WorldState) Setup()
    {
        CreatureDef fighter = Dk2TerrainFixture.Goblin() with
        {
            CreatureId = FighterId, Name = "Pit experience fixture", ExpPerSecond = 160,
            Flags = Dk2TerrainFixture.Goblin().Flags | CreatureFlags.IsFearless,
        };
        GameDatabase database = Dk2TerrainFixture.Database(fighter);
        WorldState world = Dk2TerrainFixture.Sellable(WorldState.FromMap(database,
            Dk2TerrainFixture.Map(), [PlayerIds.Neutral, (byte)1, Keeper, Rival]));
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = Keeper;
            }
        }

        for (int y = 2; y <= 6; y++)
        {
            for (int x = 4; x <= 8; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.CombatPit), Keeper);
            }
        }

        return (database, world);
    }
}
