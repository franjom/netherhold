// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Q1702's sight arm: DK2 refreshes a creature's sight inside its own update
/// (<c>0x0048A817</c>, after the terrain step <c>0x0048A674</c> and before the last countdown
/// <c>0x0048AAAF</c>), not after the whole creature list. The default pipeline therefore runs
/// <see cref="FogOfWarSystem"/> as a creature update step. These fixtures enter through the
/// existing public turn APIs — the default pipeline and the standalone system — and distinguish
/// the in-pass order from the old end-of-list sweep through the explored layer that the in-pass
/// torture reveal reads (reward 11, <c>0x004F2370</c>).</summary>
public sealed class FogRefreshOrderTests
{
    private const byte ChamberKeeper = PlayerIds.FirstKeeper;
    private const byte VictimKeeper = 1;
    private const byte GoblinId = 7;

    private static readonly TilePos Cell = new TilePos(3, 3);
    private static readonly TilePos Wheel = new TilePos(8, 3);
    private static readonly TilePos WatcherTile = new TilePos(10, 10);
    private static readonly TilePos BystanderTile = new TilePos(13, 10);

    /// <summary>The distinguishing arm: a captive dies in the chamber keeper's wheel while an
    /// earlier creature in the pass has already refreshed its sight. The in-pass reveal reads the
    /// explored layer: inside the pass the refresh has landed, after the whole list it has not.</summary>
    [Fact]
    public void TheInPassRevealSeesTheRefreshFromAnEarlierCreatureInTheDefaultPipeline()
    {
        GameDatabase db = Db;
        WorldState world = TortureWorld(db);
        CreatureState captive = world.SpawnCreature(db, GoblinId, VictimKeeper, Cell);
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), captive));
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, ChamberKeeper, Index(world, Cell)));
        Assert.True(TortureTestSetup.Strap(new StateHookContext(world, db), captive, ChamberKeeper, Wheel));
        captive.Health = 10; // one act of 10 kills it
        captive.HookCountdown = 0; // the act lands this turn

        // Spawned after the captive, before the watcher: the pass visits watcher, bystander, captive.
        CreatureState bystander = world.SpawnCreature(db, GoblinId, VictimKeeper, BystanderTile);
        CreatureDef imp = Dk2TerrainFixture.Imp();
        CreatureState watcher = world.SpawnCreature(db, imp.CreatureId, ChamberKeeper, WatcherTile);
        StatePlacement.As(watcher, CreatureActivity.Sleeping); // holds its tile for the turn

        world.Tile(Wheel).SetExploredBy(ChamberKeeper); // the captive's tile is already known
        Assert.False(world.Tile(BystanderTile).IsExploredBy(ChamberKeeper));

        var sim = new GameSimulation(db, world, 1, SimulationSystems.Default());
        sim.Tick();

        Assert.Equal(0, captive.Health); // the act landed
        // The old end-of-list sweep had not refreshed the watcher's sight when the reveal ran, so it
        // would have granted the bystander 16 passes; inside the pass the refresh lands first.
        Assert.Equal(0, bystander.TortureSightPasses);
        Assert.True(world.Tile(BystanderTile).IsExploredBy(ChamberKeeper)); // the final state is unchanged
    }

    /// <summary>Control: the standalone system's sweep is unchanged and still explores and scans
    /// from the creature, in the standalone order.</summary>
    [Fact]
    public void TheStandaloneFogSweepIsUnchanged()
    {
        GameDatabase db = Db;
        WorldState world = OpenWorld(db);
        CreatureDef imp = Dk2TerrainFixture.Imp();
        world.SpawnCreature(db, imp.CreatureId, ChamberKeeper, WatcherTile);

        new GameSimulation(db, world, 1, [new FogOfWarSystem()]).Tick();

        Assert.True(world.Tile(WatcherTile).IsExploredBy(ChamberKeeper));
        Assert.True(world.Tile(BystanderTile).IsExploredBy(ChamberKeeper));
        Assert.True(world.Tile(15, 10).IsDiscoveredBy(ChamberKeeper));
        Assert.False(world.Tile(16, 10).IsDiscoveredBy(ChamberKeeper));
    }

    /// <summary>Control: one default-pipeline turn reaches the same final fog state whether the
    /// refresh ran inside the pass or after it.</summary>
    [Fact]
    public void TheDefaultPipelineReachesTheSameFinalFogState()
    {
        GameDatabase db = Db;
        WorldState world = OpenWorld(db);
        CreatureDef imp = Dk2TerrainFixture.Imp();
        CreatureState watcher = world.SpawnCreature(db, imp.CreatureId, ChamberKeeper, WatcherTile);
        StatePlacement.As(watcher, CreatureActivity.Sleeping); // holds its tile for the turn

        new GameSimulation(db, world, 1, SimulationSystems.Default()).Tick();

        Assert.True(world.Tile(WatcherTile).IsExploredBy(ChamberKeeper));
        Assert.True(world.Tile(BystanderTile).IsExploredBy(ChamberKeeper));
        Assert.True(world.Tile(15, 10).IsDiscoveredBy(ChamberKeeper));
        Assert.False(world.Tile(16, 10).IsDiscoveredBy(ChamberKeeper));
    }

    [Fact]
    public void ACreatureSeesThroughTheWallItDigsInItsOwnUpdate()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = OpenWorld(db);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.Rock;
            }
        }

        for (int x = WatcherTile.X - 2; x <= BystanderTile.X + 1; x++)
        {
            world.Tile(x, WatcherTile.Y).TerrainId = Dk2TerrainFixture.DirtPath;
        }

        var wall = new TilePos(WatcherTile.X + 1, WatcherTile.Y);
        ref TileState rock = ref world.Tile(wall);
        rock.TerrainId = Dk2TerrainFixture.Rock;
        rock.Health = 1;
        rock.SetTaggedBy(ChamberKeeper, true);
        rock.SetExploredBy(ChamberKeeper);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId,
            ChamberKeeper, WatcherTile);
        imp.Dk2StateId = ImpStates.For(TileWorkKind.Dig).Work;
        imp.TargetTileIndex = Index(world, wall);
        imp.TargetWork = TileWorkKind.Dig;
        imp.TimerTicks = 1;
        imp.StateEnteredTick = -1;
        Assert.False(world.Tile(BystanderTile).IsExploredBy(ChamberKeeper));

        new GameSimulation(db, world, 1, SimulationSystems.Default()).Tick();

        Assert.Equal(Dk2TerrainFixture.DirtPath, world.Tile(wall).TerrainId);
        Assert.True(world.Tile(BystanderTile).IsExploredBy(ChamberKeeper));
    }

    private static GameDatabase Db
    {
        get
        {
            GameDatabase source = Dk2TerrainFixture.Database();
            return new GameDatabase(source.Terrain.Values, source.Rooms.Values,
                source.Creatures.Values.Select(c => c with
                {
                    ArtSlots = Enumerable.Range(0, CreatureDef.ArtSlotCount).Select(slot => slot == 17
                        ? new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 }
                        : c.ArtSlot(slot)).ToArray(),
                }), source.Variables, objects: source.Objects.Values.Select(o => o.ObjectId is TortureRules.WheelObjectId or TortureRules.ElectricChairObjectId
                    or TortureRules.CoalsTroughObjectId or TortureRules.WaterTroughObjectId ? o with { SoundCategory = "OBJECT_TORTURE" } : o),
                keeperSpells: source.KeeperSpells.Values, shots: source.Shots.Values,
                doors: source.Doors.Values, traps: source.Traps.Values, creatureSpells: source.CreatureSpells.Values,
                effects: source.Effects.Values, effectElements: source.EffectElements.Values);
        }
    }

    /// <summary>A 24x24 open world, a 3x3 prison at (2..4, 2..4) and a 3x3 Torture Chamber at
    /// (7..9, 2..4) with a wheel in its middle, both owned by the chamber keeper.</summary>
    private static WorldState TortureWorld(GameDatabase db)
    {
        WorldState world = OpenWorld(db);
        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 9; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = ChamberKeeper;
            }
        }

        for (int y = 2; y <= 4; y++)
        {
            for (int x = 2; x <= 4; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), ChamberKeeper);
            }

            for (int x = 7; x <= 9; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.TortureChamber), ChamberKeeper);
            }
        }

        world.SpawnObject(db, TortureRules.WheelObjectId, ChamberKeeper, Index(world, Wheel)).AutoPlaced = true;
        return world;
    }

    /// <summary>A 24x24 open world: paved interior, nothing explored, no rooms.</summary>
    private static WorldState OpenWorld(GameDatabase db)
    {
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(24, 24), [(byte)0, VictimKeeper, PlayerIds.Neutral, ChamberKeeper], fogOfWarEnabled: true);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.DirtPath;
                tile.ExploredBy = PlayerMask.None;
            }
        }

        return world;
    }

    private static int Index(WorldState world, TilePos at)
    {
        return (at.Y * world.Width) + at.X;
    }
}
