// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Players;
using static DK2.Behavior.Tests.PlayerObservationTests;

namespace DK2.Behavior.Tests;

public class PlayerObservationCorpseTests
{
    [Fact]
    public void OnlyVisibleCorpsesCarryTheCorpseFlag()
    {
        (GameDatabase original, WorldState world) = World();
        const byte horned = 3;
        var database = new GameDatabase(original.Terrain.Values, original.Rooms.Values,
            [.. original.Creatures.Values, original.CreatureById(Fighter) with { CreatureId = horned, Flags = CreatureFlags.IsHorny }],
            original.Variables, original.KeeperSpells.Values, original.Objects.Values);
        CreatureState body = world.SpawnCreature(database, Fighter, Rival, OwnFloor);
        CreatureDeathRules.BecomeCorpse(world, database, body);
        CreatureState joining = world.SpawnCreature(database, Fighter, Rival, new TilePos(2, 1));
        joining.Dk2StateId = PortalRules.JoiningState;
        CreatureState hiddenFlower = world.SpawnCreature(database, horned, Viewer, new TilePos(1, 2));
        CreatureState dying = world.SpawnCreature(database, Fighter, Rival, new TilePos(2, 2));
        dying.Dk2StateId = CreatureDeathRules.DyingState;
        Assert.Equal(CreatureActivity.Dying, dying.Activity);
        CreatureState knockedOut = world.SpawnCreature(database, Fighter, Rival, new TilePos(3, 1));
        knockedOut.Health = 0;
        knockedOut.Dk2StateId = CreatureDeathRules.FallingState;
        Assert.Equal(CreatureActivity.Dying, knockedOut.Activity);
        CreatureState unseen = world.SpawnCreature(database, Fighter, Rival, HiddenFloor);
        CreatureDeathRules.BecomeCorpse(world, database, unseen);
        world.SpawnObject(database, Pot, Viewer, 0);
        PlayerObservationCapture capture = new PlayerObservationBuilder(database, Viewer).Capture(world, Stamp(world), []);
        Assert.True(capture.Observation.Things.Single(t => t.Tile == body.Tile).IsCorpse);
        Assert.False(capture.Observation.Things.Single(t => t.Tile == joining.Tile).IsCorpse);
        Assert.False(capture.Observation.Things.Single(t => t.Tile == hiddenFlower.Tile).IsCorpse);
        Assert.False(capture.Observation.Things.Single(t => t.Tile == dying.Tile).IsCorpse);
        Assert.False(capture.Observation.Things.Single(t => t.Tile == knockedOut.Tile).IsCorpse);
        Assert.DoesNotContain(capture.Observation.Things, t => t.Tile == unseen.Tile);
        Assert.False(Assert.Single(capture.Observation.Things, t => t.Kind == PlayerThingKind.Object).IsCorpse);
    }
}
