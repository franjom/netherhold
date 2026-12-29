// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The dig entry's arrival (0x004654F0, Q1417): while the task stands the entry
/// accepts any tile within one of the target's on each axis, diagonals included, and turns
/// toward the tile's centre; a standing target outside that window ends in 10 in the same
/// turn, never the idle handoff. The claim is entry acceptance only: a diagonal arrival
/// selects the work state and then drops the task on its first work tick, because the work
/// state's stance check (14, Q1418) still wants a side neighbour and stays open.</summary>
public sealed class ImpWorkArrivalTests
{
    [Fact]
    public void AStandingWallDiagonalEntrySelectsWorkThenDropsTheTask()
    {
        (GameSimulation sim, CreatureState imp, TilePos wall, TilePos standing) =
            ApproachStandingWall(new TilePos(3, 3));

        sim.Tick();
        Assert.Equal(ImpStates.For(TileWorkKind.Dig).Entry, imp.Dk2StateId);
        imp.Heading = Facing(imp, wall);

        sim.Tick();

        Assert.Equal(ImpStates.For(TileWorkKind.Dig).Work, imp.Dk2StateId);
        Assert.Equal((standing.X, standing.Y), (imp.Tile.X, imp.Tile.Y));

        // Q1418's known residual, documented, not fixed: the work state's stance check still
        // wants a side neighbour, so a diagonal arrival drops the task on its first work tick.
        sim.Tick();
        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Equal(-1, imp.TargetTileIndex);
    }

    [Fact]
    public void AStandingWallIsDugFromTheSideAsBefore()
    {
        (GameSimulation sim, CreatureState imp, TilePos wall, TilePos standing) =
            ApproachStandingWall(new TilePos(3, 2));

        sim.Tick();
        Assert.Equal(ImpStates.For(TileWorkKind.Dig).Entry, imp.Dk2StateId);
        imp.Heading = Facing(imp, wall);

        sim.Tick();

        Assert.Equal(ImpStates.For(TileWorkKind.Dig).Work, imp.Dk2StateId);
        Assert.Equal((standing.X, standing.Y), (imp.Tile.X, imp.Tile.Y));
    }

    [Fact]
    public void AStandingWallOutOfTheWindowEndsInTaskSelection()
    {
        (GameSimulation sim, CreatureState imp, TilePos wall, TilePos standing) =
            ApproachStandingWall(new TilePos(2, 2));

        sim.Tick();
        Assert.Equal(ImpStates.For(TileWorkKind.Dig).Entry, imp.Dk2StateId);

        sim.Tick();

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Equal(-1, imp.TargetTileIndex);
        Assert.Equal((standing.X, standing.Y), (imp.Tile.X, imp.Tile.Y));
    }

    [Fact]
    public void AnUntaggedWallIsDroppedToTaskSelection()
    {
        (GameSimulation sim, CreatureState imp, TilePos wall, TilePos standing) =
            ApproachStandingWall(new TilePos(3, 2), tagged: false);

        sim.Tick();
        Assert.Equal(ImpStates.For(TileWorkKind.Dig).Entry, imp.Dk2StateId);

        sim.Tick();

        Assert.Equal(ImpStates.TaskSelection, imp.Dk2StateId);
        Assert.Equal(-1, imp.TargetTileIndex);
    }

    private static (GameSimulation, CreatureState, TilePos, TilePos) ApproachStandingWall(
        TilePos standing, bool tagged = true)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(),
            [PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var wall = new TilePos(4, 2);
        ref TileState tile = ref world.Tile(wall);
        tile.TerrainId = Dk2TerrainFixture.Rock;
        tile.OwnerPlayerId = PlayerIds.Neutral;
        tile.Health = db.TerrainById(tile.TerrainId).StartingHealth;
        if (tagged)
        {
            tile.SetTaggedBy(PlayerIds.FirstKeeper, true);
        }
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId,
            PlayerIds.FirstKeeper, new TilePos(standing.X - 1, standing.Y));
        imp.TargetWork = TileWorkKind.Dig;
        imp.TargetTileIndex = wall.Y * world.Width + wall.X;
        CreatureStateMachine.BeginTravel(new StateHookContext(world, db), imp, 6,
            ImpStates.For(TileWorkKind.Dig).Entry);
        var start = new Fixed16Vector(imp.PosX << 4, imp.PosY << 4);
        var end = new Fixed16Vector(start.X + Fixed16.One, start.Y);
        imp.Body.Pos = start;
        RouteWindow.Load(imp.Body, [end], end, 0);
        imp.Body.Pos = new Fixed16Vector(end.X - 0x800, end.Y);
        imp.PosX = imp.Body.Pos.X >> 4;
        imp.PosY = imp.Body.Pos.Y >> 4;
        imp.Body.Vel = new Fixed16Vector(1234, 5678);
        return (new GameSimulation(db, world, 99, [new ImpTaskSystem()]), imp, wall, standing);
    }

    private static int Facing(CreatureState imp, TilePos wall)
    {
        return Bearing.Of(CreatureState.CentreOf(wall.X) - imp.PosX,
            CreatureState.CentreOf(wall.Y) - imp.PosY);
    }
}
