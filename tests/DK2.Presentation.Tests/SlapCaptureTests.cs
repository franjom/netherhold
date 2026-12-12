// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation.Tests;

public class SlapCaptureTests
{
    private static readonly TilePos At = new TilePos(2, 2);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ObjectDefinitionSlapFlagSurvivesCaptureAndHover(bool permitted)
    {
        GameDatabase source = PressFixture.Database();
        var definition = new ObjectDef
        {
            Name = "slap fixture", ObjectId = 80, Flags = permitted ? ObjectFlags.CanBeSlapped : ObjectFlags.None,
            Hp = 100, ManaValue = 0, RoomCapacity = 0, StartState = 1, PickUpPriority = 0,
            Width = new Fp32(1), Height = new Fp32(1), Mass = new Fp32(1), Speed = new Fp32(0),
            NameStringId = 0, TooltipStringId = 0,
        };
        var database = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, objects: [definition]);
        WorldState world = PressFixture.World(database);
        ObjectState instance = world.SpawnObject(database, definition.ObjectId, PressFixture.Keeper, world.TileIndex(At));
        PlayerInputSnapshot snapshot = PlayerInputSnapshot.Capture(new WorldView(database, PressFixture.Keeper),
            world, PressFixture.Keeper, database, At).ForHover(new WorldHoverHit(WorldHoverKind.Object, At, instance.Id));
        Assert.Equal(permitted, Assert.Single(snapshot.Targets).CanSlap);
        IReadOnlyList<PlayerCommand> commands = SecondaryClick(snapshot);
        if (permitted)
        {
            Assert.Equal(new ObjectId(instance.Id), Assert.IsType<SlapObjectCommand>(Assert.Single(commands)).ObjectId);
        }
        else
        {
            Assert.Empty(commands);
        }
    }

    [Theory]
    [InlineData(36, false, true)]
    [InlineData(35, false, false)]
    [InlineData(36, true, false)]
    [InlineData(35, true, false)]
    public void OnlyBuiltTrapsWithCrate36SurviveCaptureAndHover(byte crate, bool construction, bool permitted)
    {
        TrapDef definition = PressFixture.Trap(1, 0) with { CrateObjectId = crate };
        GameDatabase database = PressFixture.Database([], [], [definition]);
        WorldState world = PressFixture.World(database);
        ThingProjection.Place(world, database, [new TrapThing(new byte[16])
        {
            X = At.X, Y = At.Y, TrapId = definition.TrapId, PlayerId = PressFixture.Keeper.Value, NumberOfShots = 1,
        }]);
        TrapState trap = Assert.Single(world.Traps);
        trap.UnderConstruction = construction;
        PlayerInputSnapshot snapshot = PlayerInputSnapshot.Capture(new WorldView(database, PressFixture.Keeper),
            world, PressFixture.Keeper, database, At).ForHover(new WorldHoverHit(WorldHoverKind.Trap, At, trap.Id));
        IReadOnlyList<PlayerCommand> commands = SecondaryClick(snapshot);
        if (permitted)
        {
            Assert.Equal(new TrapInstanceId(trap.Id), Assert.IsType<SlapTrapCommand>(Assert.Single(commands)).TrapId);
        }
        else
        {
            Assert.Empty(snapshot.Targets);
            Assert.Empty(commands);
        }
    }

    private static IReadOnlyList<PlayerCommand> SecondaryClick(PlayerInputSnapshot snapshot)
    {
        return new PlayerInputTranslator().Translate(new PlayerIntent(PressFixture.Keeper, PlayerToolMode.Hand,
            At, PointerButtonTransition.None, SecondaryButton: PointerButtonTransition.Pressed), snapshot).All;
    }
}
