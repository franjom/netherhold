// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Art.Kmf;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The owner's Level 6b drop (2026-12-03): a Wizard on an Electric Chair drew the wheel's clip.</summary>
public sealed class ElectricChairRenderingTests
{
    private const byte RockTerrainId = 1;
    private const byte ClaimedPathTerrainId = 8;
    private const int PulseTicks = 3 * SimulationTiming.OriginalTicksPerGameSecond;
    private const int ChamberFirst = 3, ChamberLast = 7;

    /// <summary>The chooser's chair arm (<c>0x0048C124</c>): art 25 while the victim's variant byte is 0xFF, one of
    /// the electrocute arts while a pulse holds it, and art 25 again when the pulse's three seconds end.</summary>
    [InstallFact]
    public void AWizardOnTheChairShowsItsChairArtAndTheFlashWhileAPulseHolds()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef wizard = database.Creatures.Values.Single(c => c.Name == "Wizard");
        (GameSimulation simulation, CreatureState victim, TilePos chairTile) = Seat(database, wizard);
        var view = new WorldView(database);

        simulation.Tick();

        Assert.Equal(IdleActionId.TortureChair, victim.IdleAction);
        CreatureView seated = view.Creatures(simulation.World).Single(c => c.Id == victim.Id);
        Assert.Equal(AssetRef.ForCreature("Wizard", AssetKind.Animation, "electrocuted"), seated.Animation);
        Assert.True(seated.PlaysAnimation);
        // Art 25 is a seated static mesh, so it is the model drawn too (owner, 2026-12-16: the standing model came up through
        // the chair between pulses).
        Assert.Equal(seated.Animation, seated.Mesh);
        Assert.Equal(1024, seated.MeshYaw);
        Assert.Equal((CreatureState.CentreOf(chairTile.X), CreatureState.CentreOf(chairTile.Y)), (seated.PosX, seated.PosY));

        simulation.Tick();

        Assert.NotEqual(CreatureState.NoTortureVisualVariant, victim.TortureVisualVariant);
        Assert.Equal(AssetRef.ForCreature("Wizard", AssetKind.Animation, $"electrocute_flash_{victim.TortureVisualVariant}"),
            view.Creatures(simulation.World).Single(c => c.Id == victim.Id).Animation);

        simulation.Run(PulseTicks);

        Assert.Equal(CreatureState.NoTortureVisualVariant, victim.TortureVisualVariant);
        CreatureView reseated = view.Creatures(simulation.World).Single(c => c.Id == victim.Id);
        Assert.Equal(AssetRef.ForCreature("Wizard", AssetKind.Animation, "electrocuted"), reseated.Animation);
        Assert.Equal(reseated.Animation, reseated.Mesh);
    }

    /// <summary>What the install ships for the two looks: art 25 is a still model (type 5), seated, lower than the standing
    /// one; a pulse's art is a clip (type 6), which plays by itself, so only art 25 must also be the model.</summary>
    [InstallFact]
    public void TheChairArtIsAStillSeatedModelAndThePulseArtAClip()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, database);

        (byte Type, float Top) Look(AssetRef look)
        {
            Assert.True(art.TryResolve(look, out ResolvedAsset asset));
            Assert.True(art.TryGetResource(asset, out Dk2ArtResource resource));
            Assert.True(art.TryLoadModel(asset, out KmfModel? model));
            return ((byte)resource.Type, RenderMesh.FromModel(model).Positions.Max(p => p.Y));
        }

        (byte chair, float seatedTop) = Look(AssetRef.ForCreature("Wizard", AssetKind.Animation, "electrocuted"));
        Assert.Equal(5, chair);
        Assert.True(seatedTop < Look(AssetRef.ForCreature("Wizard", AssetKind.Mesh)).Top);
        Assert.Equal(6, Look(AssetRef.ForCreature("Wizard", AssetKind.Animation, "electrocute_flash_1")).Type);
    }

    /// <summary>A five by five chamber furnishes itself on the first turn; the victim is strapped onto one of the
    /// chairs its floor slots were given.</summary>
    internal static (GameSimulation Simulation, CreatureState Victim, TilePos ChairTile) Seat(GameDatabase database, CreatureDef definition)
    {
        const int width = 16;
        const int height = 12;
        const byte keeper = PlayerIds.FirstKeeper;
        var tiles = new MapTile[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool border = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                tiles[(y * width) + x] = new MapTile(border ? RockTerrainId : ClaimedPathTerrainId, keeper, 0, 0);
            }
        }
        var world = WorldState.FromMap(database, new LevelMap(width, height, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, keeper]);
        for (int y = ChamberFirst; y <= ChamberLast; y++)
        {
            for (int x = ChamberFirst; x <= ChamberLast; x++)
            {
                RoomRules.Place(database, ref world.Tile(x, y), database.Room(RoomTypeId.TortureChamber), keeper);
            }
        }
        var simulation = new GameSimulation(database, world, seed: 42, SimulationSystems.Default());
        simulation.Tick();
        ObjectState chair = world.Objects.First(o => o.ObjectTypeId == TortureRules.ElectricChairObjectId);
        var chairTile = new TilePos(chair.TileIndex % width, chair.TileIndex / width);
        CreatureState victim = world.SpawnCreature(database, definition.CreatureId, PlayerIds.Good, chairTile);
        victim.Heading = 700;
        Assert.True(TortureRules.TryStrap(new StateHookContext(world, database), victim, keeper, chair.TileIndex));
        Assert.True(TortureRules.TryStrapAtCurrentDevice(new StateHookContext(world, database), victim));
        victim.StateEnteredTick = -1;
        return (simulation, victim, chairTile);
    }
}
