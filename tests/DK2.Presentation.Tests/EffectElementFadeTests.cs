// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public sealed class EffectElementFadeTests
{
    [Fact]
    public void BloodPoolAlphaStaysOpaqueUntilItsLastThirtyPercentThenReachesTheDrawStream()
    {
        EffectDrawList list = Create(artType: 2, fadePercentage: 70);
        list.Model.UpdateNow();
        ConstructionParticle pool = Assert.Single(list.Model.Particles);
        Assert.Equal(new EffectColour(10, 10, 10), EffectDrawList.Tint(pool));

        Advance(list, 89);
        Assert.Equal(39, pool.Health);
        Assert.Equal(new EffectColour(10, 10, 10), EffectDrawList.Tint(pool));
        Advance(list, 1);
        Assert.Equal(38, pool.Health);
        Assert.NotEqual(new EffectColour(10, 10, 10), EffectDrawList.Tint(pool));
        Assert.Equal(new EffectColour(10, 10, 10, 248), EffectDrawList.Tint(pool));
        Advance(list, 37);
        Assert.Equal(new EffectColour(0, 0, 0, 6), EffectDrawList.Tint(pool));

        pool.TakesLight = true;
        Assert.Equal((byte)6, list.SpriteColour(pool, Vector3.Zero).Alpha);
        list.TileLights = EmptyLights;
        Assert.Equal((byte)6, list.SpriteColour(pool, Vector3.Zero).Alpha);
        var quad = new EffectQuadBuffer();
        list.AddFlatQuad(quad, pool, 0, 1);
        Assert.All(quad.Colours.ToArray(), colour => Assert.Equal((byte)6, colour.Alpha));
    }

    [Theory]
    [InlineData(0, 8, 177)]
    [InlineData(70, 0, 255)]
    [InlineData(100, 8, 255)]
    public void AlphaRespectsTheFadeFlagAndPercentage(byte percentage, uint flags, byte expected)
    {
        EffectDrawList list = Create(artType: 2, percentage, flags);
        list.Model.UpdateNow();
        Advance(list, 39);
        Assert.Equal(expected, Assert.Single(list.Model.Particles).Alpha);
    }

    [Fact]
    public void ADelayedUpdateUsesRemainingLifetimeForAlpha()
    {
        EffectDrawList list = Create(artType: 2, fadePercentage: 70);
        list.Model.AdvanceTo(new EffectTime(51));
        list.Model.AdvanceTo(new EffectTime(4551));
        Assert.Equal((byte)248, Assert.Single(list.Model.Particles).Alpha);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void OnlyTheNativeArtTypesOverrideTheirMaterialBlend(byte artType, bool overridesBlend)
    {
        EffectDrawList list = Create(artType, fadePercentage: 70);
        list.Model.UpdateNow();
        ConstructionParticle particle = Assert.Single(list.Model.Particles);
        Assert.Equal(EffectSpriteBlend.Additive, EffectDrawList.SpriteBlend(particle, EffectSpriteBlend.Additive));
        Advance(list, 90);
        Assert.Equal(overridesBlend, particle.AlphaBlendOverride);
        Assert.Equal(overridesBlend ? EffectSpriteBlend.Alpha : EffectSpriteBlend.Additive,
            EffectDrawList.SpriteBlend(particle, EffectSpriteBlend.Additive));
        ModelInstanceLook look = EffectDrawList.ModelLook(particle);
        Assert.Equal(248 / 255f, look.Alpha);
        Assert.Equal(overridesBlend, look.Faded);
    }

    /// <summary>Q2246: the falling sway squares its sine in 32 bits (<c>0x004478BD</c>), which wraps, so a feather loses
    /// height; the totals over one turn of the phase are the shipped trig table's (<c>0x006C1488</c>).</summary>
    [Theory]
    [InlineData(0, -898)]
    [InlineData(16, -1024)]
    [InlineData(256, -898)]
    public void AFeatherSinksOverOneTurnOfItsFallPhase(int phase, int expected)
    {
        EffectDrawList list = Create(artType: 2, fadePercentage: 70, flags: 8 | 16);
        list.Model.UpdateNow();
        ConstructionParticle feather = Assert.Single(list.Model.Particles);
        feather.HeightRaw = feather.PreviousHeightRaw = 20000;
        feather.FallPhaseRaw = phase;
        Advance(list, 32);
        Assert.Equal(20000 + expected, feather.HeightRaw);
    }

    private static bool EmptyLights(TilePos tile, out ClassicLightTable table)
    {
        table = new ClassicLightTable(tile);
        return true;
    }

    [Theory]
    [InlineData(KmfBlend.Opaque)]
    [InlineData(KmfBlend.Additive)]
    public void FadedEffectMeshesUseAlphaBlendingWithoutDepthWrites(KmfBlend authored)
    {
        EffectDrawList list = Create(artType: 5, fadePercentage: 70);
        list.Model.UpdateNow();
        Advance(list, 90);
        ModelInstanceLook look = EffectDrawList.ModelLook(Assert.Single(list.Model.Particles));
        var material = new ObjectMaterialLook("mesh", authored, WritesDepth: true, FullLight: false,
            Colour: Vector4.One, AddedLight: Vector3.Zero);
        Assert.Equal(KmfBlend.AlphaBlend, look.Shape(material).Blend);
        Assert.False(look.Shape(material).WritesDepth);
        Assert.True(new ModelInstanceLook(Vector3.Zero, 0.5f).Shape(material).WritesDepth);
        ObjectMaterialLook environment = material with { EnvironmentMapped = true };
        Assert.Equal(environment, look.Shape(environment));
    }

    private static void Advance(EffectDrawList list, int updates)
    {
        for (int i = 0; i < updates; i++)
        {
            list.Model.UpdateNow();
        }
    }

    private static EffectDrawList Create(byte artType, byte fadePercentage, uint flags = 8)
    {
        var art = new KwdArtResource("pool", 0, new byte[12], artType, 0, 0, 0);
        var element = new EffectElementDef([])
        {
            Name = "pool", EffectElementId = 294, ArtResource = art,
            MinHp = 128, MaxHp = 128, Red = 10, Green = 10, Blue = 10,
            MinScale = Fp32.One, MaxScale = Fp32.One, Flags = flags,
            FadePercentage = fadePercentage,
        };
        var effect = new EffectDef([])
        {
            Name = "pool", EffectId = 140, ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
            GenerateIds = [294], GenerationType = 4, ElementsPerTurn = 1,
            MinHp = 1, MaxHp = 1, Flags = 128,
        };
        var database = new GameDatabase([], [], [], new GlobalVariables(), effects: [effect], effectElements: [element]);
        var list = new EffectDrawList(database, 1, () => new EffectTime(0));
        list.Model.Request(new ViewEffectRequest(new EffectId(140), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(Fp32.One), new Fp32(Fp32.One), new Fp32(Fp32.One))));
        return list;
    }
}
