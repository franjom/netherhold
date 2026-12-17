// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The art the late chooser (0x0048BE50) installs that the view draws: the drunk, shuffle and enemy-floor walks
/// (Q994) and the Chicken and flight forms (Q995), read from worlds the simulation's turns produced. These assert which
/// art the view asks for, not how it looks.</summary>
public sealed class ChooserArtViewTests
{
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private const byte RogueId = 24, MistressId = 4, GoblinId = 7, VampireId = 8, ImpId = 1;
    private const int Size = 16;

    [InstallTheory]
    [InlineData(true, "preview_slot_40")]
    [InlineData(false, "moving_to_job")]
    public void ARogueWalkingAnotherPlayersFloorDrawsItsArtForty(bool enemyFloor, string role)
    {
        (GameDatabase database, WorldState world) = Open(enemyFloor ? Rival : PlayerIds.FirstKeeper);
        CreatureState rogue = world.SpawnCreature(database, RogueId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());

        TickUntilWalking(simulation, world, rogue);

        Assert.Equal(AssetRef.ForCreature("Rogue", AssetKind.Animation, role), new WorldView(database).AnimationFor(world, rogue, world.CurrentTick));
    }

    /// <summary>The drunk timer is stamped by hand (the Casino's drink, <see cref="CasinoStep"/>, is its writer); the turns
    /// that follow move the creature.</summary>
    [InstallTheory]
    [InlineData(MistressId, "Mistress", "preview_slot_34")]
    [InlineData(ImpId, "Imp", "moving_to_job")]
    public void ADrunkWalkerDrawsArtThirtyFourOrItsWalkWithoutIt(byte creatureId, string name, string role)
    {
        (GameDatabase database, WorldState world) = Open(PlayerIds.FirstKeeper);
        CreatureState creature = world.SpawnCreature(database, creatureId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        creature.DrunkTicks = 100000;
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());

        TickUntilWalking(simulation, world, creature);

        Assert.True(creature.DrunkTicks > 0);
        CreatureView drawn = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(AssetRef.ForCreature(name, AssetKind.Animation, role), drawn.Animation);
        Assert.True(drawn.PlaysAnimation);
        Assert.Equal(database.CreatureById(creatureId).FootstepMarksOf((int)MovementArtSlot.Drunken), drawn.FootstepMarks);
    }

    /// <summary>The shuffle mode is set by hand on a walking creature (a caster's step back, 0x0045FFC9, is its writer);
    /// the chooser asks slot 38 even when the body is still, since its standing arm excludes mode 2.</summary>
    [InstallTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void AShufflerDrawsArtThirtyEightMovingOrStill(bool still)
    {
        (GameDatabase database, WorldState world) = Open(PlayerIds.FirstKeeper);
        CreatureState goblin = world.SpawnCreature(database, GoblinId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        TickUntilWalking(simulation, world, goblin);

        goblin.SpeedMode = CreatureSpeedMode.Shuffle;
        if (still)
        {
            goblin.Body.Vel = default;
        }

        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Animation, "preview_slot_38"),
            new WorldView(database).AnimationFor(world, goblin, world.CurrentTick));
    }

    [InstallFact]
    public void AChickenedCreatureDrawsTheChickenWhateverItsStateUntilTheTimerEnds()
    {
        (GameDatabase database, WorldState world) = Open(PlayerIds.FirstKeeper);
        world.Player(PlayerIds.FirstKeeper).Mana = 1000000;
        world.SetAvailability(PlayerIds.FirstKeeper, AvailabilityKind.Spell, KeeperSpellRules.Chicken, 3);
        CreatureState enemy = world.SpawnCreature(database, GoblinId, Rival, new TilePos(8, 8));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        var view = new WorldView(database);
        var chicken = AssetRef.ForObject(database.Objects[9].Name, AssetKind.Mesh);

        simulation.Tick(InputFrame.Of(new CastSpellOnCreatureCommand(PlayerIds.FirstKeeper, KeeperSpellRules.Chicken, enemy.Id)));
        Assert.True(enemy.ChickenTicks > 0);
        AssertDrawn(chicken);

        // Out of state 96 with the timer still running: DK2 keys the art on the timer (0x0048C0B0), not the state.
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), enemy, TremorRules.KnockdownState));
        simulation.Tick();
        Assert.NotEqual(ChickenRules.ChickenState, enemy.Dk2StateId);
        Assert.True(enemy.ChickenTicks > 0);
        AssertDrawn(chicken);

        for (int i = 0; i < 1000 && enemy.ChickenTicks > 0; i++)
        {
            simulation.Tick();
        }
        Assert.NotEqual(chicken, view.AnimationFor(world, enemy, world.CurrentTick));

        void AssertDrawn(AssetRef expected)
        {
            CreatureView drawn = view.Creatures(world).Single(c => c.Id == enemy.Id);
            Assert.Equal(expected, drawn.Animation);
            Assert.Equal(expected, drawn.Mesh);
            Assert.True(drawn.PlaysAnimation);
            Assert.True(drawn.AnimationLoops);
            Assert.Null(drawn.AnimationPose);
        }
    }

    [InstallFact]
    public void APossessedVampireInFlightFormDrawsTheBat()
    {
        (GameDatabase database, WorldState world) = Open(PlayerIds.FirstKeeper);
        CreatureState vampire = world.SpawnCreature(database, VampireId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        vampire.Possessed = true;
        world.Player(PlayerIds.FirstKeeper).PossessedCreatureId = vampire.Id;
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        var view = new WorldView(database);
        var bat = AssetRef.ForObject(database.Objects[12].Name, AssetKind.Mesh);

        simulation.Tick(InputFrame.Of(new TogglePossessionFormCommand(PlayerIds.FirstKeeper)));
        Assert.True(vampire.PossessionFlightForm);
        Assert.Equal(bat, view.Creatures(world).Single(c => c.Id == vampire.Id).Mesh);

        simulation.Tick(InputFrame.Of(new TogglePossessionFormCommand(PlayerIds.FirstKeeper)));
        Assert.NotEqual(bat, view.AnimationFor(world, vampire, world.CurrentTick));
    }

    /// <summary>Q974: placing the bar (0x004E357E-0x004E35AF) writes its phase words once, 0xFFF while the room's Activation
    /// (+0x59) is off. A Prison built here starts locked, so its bar is placed on its last frame; one toggled open before
    /// the view first draws it is placed on its first. Keeping the placed pose across later toggles is the declared
    /// hypothesis (the bar's states 46/47 are unbuilt). Toggles enter as the keeper's command through the turn.</summary>
    [InstallTheory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void APrisonBarKeepsThePoseOfItsPlacementAcrossToggles_DeclaredHypothesis(int togglesBeforeFirstDraw, bool placedOnLastFrame)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var tiles = new MapTile[Size * Size];
        Array.Fill(tiles, new MapTile(database.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(Size, Size, tiles),
            [PlayerIds.Neutral, PlayerIds.Good, PlayerIds.FirstKeeper, Rival], fogOfWarEnabled: false);
        byte wall = database.Terrain.Values.Single(t => t.Name == "Reinforced Wall").TerrainId;
        byte floor = database.Room(RoomTypeId.Prison).TerrainId;
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 4; x <= 8; x++)
            {
                world.Tile(x, y).TerrainId = x is 4 or 8 || y is 4 or 8 ? wall : floor;
            }
        }
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        simulation.Tick();
        TilePos barTile = new WorldView(database).Decorations(world).Single(o => o.ObjectTypeId == WorldView.PrisonDoorBarObjectId).Tile;
        for (int i = 0; i < togglesBeforeFirstDraw; i++)
        {
            simulation.Tick(InputFrame.Of(new TogglePrisonCommand(PlayerIds.FirstKeeper, barTile)));
        }
        var view = new WorldView(database);

        for (int toggle = 0; toggle < 3; toggle++)
        {
            ObjectView bar = view.Decorations(world).Single(o => o.ObjectTypeId == WorldView.PrisonDoorBarObjectId);
            Assert.Equal(placedOnLastFrame, bar.HoldsLastFrame);
            Assert.False(bar.PlaysAnimation);
            simulation.Tick(InputFrame.Of(new TogglePrisonCommand(PlayerIds.FirstKeeper, bar.Tile)));
        }
    }

    /// <summary>With an action running the chooser's override takes the action's art, not a movement arm (0x0048C448); the
    /// action is stamped by hand (its timer) on a Rogue the turns set walking on another player's floor.</summary>
    [InstallFact]
    public void ARunningActionKeepsItsClipOverTheEnemyFloorWalk()
    {
        (GameDatabase database, WorldState world) = Open(Rival);
        CreatureState rogue = world.SpawnCreature(database, RogueId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        TickUntilWalking(simulation, world, rogue);

        rogue.ActionUntilTick = world.CurrentTick.Value + 100;

        Assert.Equal(AssetRef.ForCreature("Rogue", AssetKind.Animation, "moving_to_job"),
            new WorldView(database).AnimationFor(world, rogue, world.CurrentTick));
    }

    /// <summary>Mode 0's enemy-floor test follows the drunk choice and replaces it (0x0048C46E-0x0048C4E2).</summary>
    [InstallFact]
    public void EnemyFloorBeatsDrunkOnAWalk()
    {
        (GameDatabase database, WorldState world) = Open(Rival);
        CreatureState rogue = world.SpawnCreature(database, RogueId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        rogue.DrunkTicks = 100000;
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        TickUntilWalking(simulation, world, rogue);
        rogue.SpeedMode = CreatureSpeedMode.Walk;

        Assert.Equal(AssetRef.ForCreature("Rogue", AssetKind.Animation, "preview_slot_40"),
            new WorldView(database).Creatures(world).Single(c => c.Id == rogue.Id).Animation);
    }

    /// <summary>The dying arm precedes the forms (0x0048C005), a body is another thing, and the worker's jump in state 214
    /// precedes them too (0x0048C03F): none draws the Chicken. The dying creature takes the timer through the cast.</summary>
    [InstallTheory]
    [InlineData("dying")]
    [InlineData("corpse")]
    [InlineData("jump")]
    public void TheChickenFormDoesNotReplaceTheDyingTheCorpseOrTheCreationJump(string kind)
    {
        (GameDatabase database, WorldState world) = Open(PlayerIds.FirstKeeper);
        world.Player(PlayerIds.FirstKeeper).Mana = 1000000;
        world.SetAvailability(PlayerIds.FirstKeeper, AvailabilityKind.Spell, KeeperSpellRules.Chicken, 3);
        CreatureState target = kind == "jump"
            ? world.SpawnCreature(database, ImpId, Rival, new TilePos(8, 8))
            : world.SpawnCreature(database, GoblinId, Rival, new TilePos(8, 8));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        var chicken = AssetRef.ForObject(database.Objects[9].Name, AssetKind.Mesh);
        switch (kind)
        {
            case "dying":
                Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), target, CreatureDeathRules.DyingState));
                simulation.Tick(InputFrame.Of(new CastSpellOnCreatureCommand(PlayerIds.FirstKeeper, KeeperSpellRules.Chicken, target.Id)));
                Assert.Equal(CreatureActivity.Dying, target.Activity);
                break;
            case "corpse":
                simulation.Tick();
                target.Dk2StateId = CreatureStateMachine.NoState;
                target.ChickenTicks = 100;
                Assert.Equal(CreatureActivity.Dead, target.Activity);
                break;
            default:
                target.Dk2StateId = ImpCreationRules.FallingState;
                target.StateEnteredTick = world.CurrentTick.Value;
                target.ChickenTicks = 100;
                new GameSimulation(database, world, 1, Array.Empty<ISimulationSystem>()).Tick();
                break;
        }
        Assert.True(target.ChickenTicks > 0);

        CreatureView drawn = new WorldView(database).Creatures(world).Single(c => c.Id == target.Id);
        Assert.NotEqual(chicken, drawn.Animation);
        Assert.NotEqual(chicken, drawn.Mesh);
        if (kind == "jump")
        {
            Assert.Equal(AssetRef.ForCreature("Imp", AssetKind.Animation, "creation_jump"), drawn.Animation);
        }
    }

    /// <summary>A shuffler with no route and no action: the chooser still asks 38 (0x0048C32B), and the view plays it. The
    /// shuffle mode is set by hand on a creature the turns left standing.</summary>
    [InstallFact]
    public void AStandingShufflerPlaysArtThirtyEight()
    {
        (GameDatabase database, WorldState world) = Open(PlayerIds.FirstKeeper);
        CreatureState goblin = world.SpawnCreature(database, GoblinId, PlayerIds.FirstKeeper, new TilePos(8, 8));
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        TickUntil(simulation, goblin, () => !goblin.HasRoute && !CreatureCurrentAction.IsRunning(goblin, world.CurrentTick)
            && goblin.Activity != CreatureActivity.Dying);

        goblin.SpeedMode = CreatureSpeedMode.Shuffle;

        CreatureView drawn = new WorldView(database).Creatures(world).Single(c => c.Id == goblin.Id);
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Animation, "preview_slot_38"), drawn.Animation);
        Assert.True(drawn.PlaysAnimation);
    }

    private static (GameDatabase, WorldState) Open(byte floorOwner)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var tiles = new MapTile[Size * Size];
        Array.Fill(tiles, new MapTile(8, floorOwner, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(Size, Size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper, Rival]);
        return (database, world);
    }

    /// <summary>Turns until the creature walks a route with a moving body and no action running.</summary>
    private static void TickUntilWalking(GameSimulation simulation, WorldState world, CreatureState creature)
    {
        TickUntil(simulation, creature, () => creature.HasRoute && ((creature.Body.Vel.X >> 4) != 0 || (creature.Body.Vel.Y >> 4) != 0)
            && !CreatureCurrentAction.IsRunning(creature, world.CurrentTick) && creature.Activity != CreatureActivity.Dying);
    }

    private static void TickUntil(GameSimulation simulation, CreatureState creature, Func<bool> done)
    {
        for (int i = 0; i < 2000; i++)
        {
            simulation.Tick();
            if (done())
            {
                return;
            }
        }
        Assert.Fail($"creature {creature.Id} never reached the case (state {creature.Dk2StateId}, activity {creature.Activity})");
    }
}
