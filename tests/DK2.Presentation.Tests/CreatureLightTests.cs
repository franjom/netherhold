// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Q2077: the lights creatures carry (<c>0x0048740F</c>, <c>0x0048A4BA</c>-<c>0x0048A561</c>).</summary>
public sealed class CreatureLightTests
{
    private const byte Path = 3;
    /// <summary>The shipped Imp's: white under the owner's colour, half a tile up.</summary>
    private static readonly KwdLight Glow = new KwdLight(0, 0, 2048, 8192, 0x80, 255, 255, 255, 0);
    private static readonly PlayerId Keeper = new PlayerId(3), Rival = new PlayerId(4);
    private static readonly TilePos Start = new TilePos(5, 5);

    [InstallFact]
    public void EightShippedCreaturesCarryALight()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var lit = database.Creatures.Values.Where(c => c.Light is { Radius: not 0 })
            .ToDictionary(c => c.Name, c => c.Light!);
        Assert.Equal(["Dwarf", "Firefly", "Horny", "Imp", "Jack", "Lord Of The Land", "Prince Felix", "Prince Tristran"],
            lit.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Glow, lit["Imp"] with { Alpha = 0 });
        Assert.Equal((2457, 8192, 0x1802u, 255, 144, 100), (lit["Horny"].Z, lit["Horny"].Radius, lit["Horny"].Flags,
            lit["Horny"].Red, lit["Horny"].Green, lit["Horny"].Blue));
    }

    [Fact]
    public void ACreatureLightsTheGroundItWalksOn()
    {
        (WorldState world, WorldView view, CreatureState imp) = Open();
        imp.PosX += Fp32.One;
        CreatureLightView light = Assert.Single(view.CreatureLights(world));
        ClassicPointLight drawn = ClassicPointLight.FromCreature(light, fraction: .5f)!.Value;
        // Floor level is one tile up; the descriptor lifts it by half a tile.
        Assert.Equal(new Vector3(6f, 1.5f, -5.5f), drawn.Position);
        Assert.Equal(5461f / Fp32.One, drawn.Radius);
        Assert.Equal(1f, drawn.Intensity);
        Assert.Equal(ColourOf(Keeper), drawn.Colour);

        var cache = new ClassicWorldLightCache(world.Width, world.Height);
        cache.UpdateCreatures(view.CreatureLights(world), .5f);
        cache.PrepareFrame([new TilePos(6, 5)]);
        Assert.Equal(drawn, Assert.Single(cache.GetCell(new TilePos(6, 5)).DynamicSources.ToArray()));
    }

    /// <summary>The hold zeroes the radius (<c>0x0048A545</c>) and the update after it writes the authored one back
    /// without the factory's two thirds (<c>0x0048A555</c>).</summary>
    [Fact]
    public void AHeldCreatureIsDarkAndShinesFurtherOncePutDown()
    {
        (WorldState world, WorldView view, CreatureState imp) = Open();
        imp.PickupTick = 7;
        imp.InHand = true;
        Assert.Empty(view.CreatureLights(world));

        imp.InHand = false;
        ClassicPointLight light = ClassicPointLight.FromCreature(Assert.Single(new WorldView(Database).CreatureLights(world)))!.Value;
        Assert.Equal(2f, light.Radius);
    }

    /// <summary>State 247 clears the draw bit alone (<c>0x00483351</c>); only the hand's hold zeroes a light (<c>0x0048A532</c>).</summary>
    [Fact]
    public void AWorkerInAPossessedCreaturesArmsIsUnseenButStillGivesLight()
    {
        (WorldState world, WorldView view, CreatureState imp) = Open();
        imp.Dk2StateId = PossessionCarryRules.CarriedState;
        imp.PosZ = 1500;
        Assert.Equal(Fp32.One + 1500, Assert.Single(view.CreatureLights(world)).Height);
    }

    [Fact]
    public void AConvertedCreatureKeepsTheColourItWasMadeWith()
    {
        (WorldState world, WorldView view, CreatureState imp) = Open();
        _ = view.CreatureLights(world);
        world.ChangeCreatureOwner(imp, Rival);
        Tick(world);
        Assert.Equal(ColourOf(Keeper), ClassicPointLight.FromCreature(Assert.Single(view.CreatureLights(world)))!.Value.Colour);
        Assert.NotEqual(ColourOf(Keeper), ColourOf(Rival));
    }

    [Fact]
    public void ABodyGivesNoLight()
    {
        (WorldState world, WorldView view, CreatureState imp) = Open();
        imp.Dk2StateId = CreatureDeathRules.DyingState;
        Assert.Single(view.CreatureLights(world));
        Tick(world);
        imp.Dk2StateId = -1;
        Assert.Equal(CreatureActivity.Dead, imp.Activity);
        Assert.Empty(view.CreatureLights(world));
    }

    private static Vector3 ColourOf(PlayerId player)
    {
        (byte red, byte green, byte blue) = ClassicKeeperPalette.Colour(player);
        return new Vector3(Math.Max(32, (int)red) / 255f, Math.Max(32, (int)green) / 255f, Math.Max(32, (int)blue) / 255f);
    }

    private static void Tick(WorldState world)
    {
        new GameSimulation(Database, world, 1, systems: []).Tick();
    }

    private static readonly GameDatabase Database = new GameDatabase([Floor()], [], [PressFixture.Worker with { Light = Glow }], Variables());

    private static GlobalVariables Variables()
    {
        var variables = new GlobalVariables();
        variables.Misc[VariableTypeId.DungeonHeartObjectHealth] = new MiscVariable(VariableTypeId.DungeonHeartObjectHealth, 100, 0, 0);
        return variables;
    }

    private static TerrainDef Floor()
    {
        return new TerrainDef()
        {
            Name = "Path", TerrainId = Path, Flags = default, StartingHealth = 1, MaxHealth = 1, GoldValue = 0, ManaGain = 0,
            MaxManaGain = 0, Damage = 0, MaxHealthTypeTerrainId = Path, DestroyedTypeTerrainId = Path, Depth = new Fp32(0),
            NameStringId = 0, TooltipStringId = 0,
        };
    }

    private static (WorldState World, WorldView View, CreatureState Imp) Open()
    {
        var world = WorldState.FromMap(Database, new LevelMap(16, 16,
            [.. Enumerable.Repeat(new MapTile(Path, 0, 0, 0), 256)]), [PlayerIds.Neutral, Keeper.Value, Rival.Value]);
        CreatureState imp = world.SpawnCreature(Database, PressFixture.Worker.CreatureId, Keeper, Start);
        return (world, new WorldView(Database), imp);
    }
}
