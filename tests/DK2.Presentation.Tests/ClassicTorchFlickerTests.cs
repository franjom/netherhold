// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;

namespace DK2.Presentation.Tests;

/// <summary>Q2280: the wall torches flicker (<c>0x005723D0</c>).</summary>
public sealed class ClassicTorchFlickerTests
{
    private static readonly TilePos Floor = new TilePos(3, 2);
    private static readonly TilePos[] View = [new TilePos(3, 2), new TilePos(4, 2)];

    private static ClassicPointLight Torch(ClassicLightFlags flags)
    {
        return ClassicPointLight.FromTorch(new TorchView(0, Floor, (3 * Fp32.One) + 2048, (2 * Fp32.One) + 300, 3000, 0,
            200, 100, 50, 128, 8192, default), flags);
    }

    private static ClassicWorldLightCache Prepared(ClassicLightFlags flags)
    {
        var cache = new ClassicWorldLightCache(16, 16);
        cache.SetTorch(Floor, Torch(flags));
        cache.PrepareFrame(View);
        return cache;
    }

    /// <summary>The stream starts at 0 and draws <c>ror(x * 9377 + 0x24DF, 13)</c>; a draw over 2^32 gives a step a quarter
    /// wide about 0 (<c>0x0057246B</c>-<c>0x005724AA</c>).</summary>
    [Fact]
    public void ATorchStartsFullAndStepsByTheViewStreamBetweenAHalfAndOne()
    {
        ClassicWorldLightCache cache = Prepared(ClassicLightFlags.NormalTorch);
        ClassicPointLight torch = Torch(ClassicLightFlags.NormalTorch);
        Assert.Equal(1f, cache.Flicker.Of(torch));

        uint x = 0;
        float expected = 1;
        bool below = false;
        for (int i = 0; i < 400; i++)
        {
            cache.AdvanceFlicker(new EffectTime(i * ClassicTorchFlicker.StepMilliseconds));
            cache.PrepareFrame(View);
            x = BitOperations.RotateRight(unchecked(x * 9377 + 0x24DF), 13);
            expected = Math.Clamp(expected - 0.125f + (float)(x / 4294967296.0 * 0.25), 0.5f, 1f);
            Assert.Equal(expected, cache.Flicker.Of(torch), 4);
            below |= expected < 0.8f;
        }

        Assert.True(below);
        Assert.Equal(cache.Flicker.Of(torch), cache.Flicker.Factors[(2 * 16) + 3]);
    }

    [Fact]
    public void ItStepsAtMostOnceInAStepOfTheClock()
    {
        ClassicWorldLightCache cache = Prepared(ClassicLightFlags.NormalTorch);
        cache.AdvanceFlicker(new EffectTime(1000));
        uint revision = cache.Flicker.Revision;
        cache.AdvanceFlicker(new EffectTime(1049));
        Assert.Equal(revision, cache.Flicker.Revision);
        cache.AdvanceFlicker(new EffectTime(1050));
        Assert.NotEqual(revision, cache.Flicker.Revision);
    }

    /// <summary>With Cheap Lighting a torch has flags 0x14 without 2 (<c>0x00599A73</c>).</summary>
    [Fact]
    public void ACheapTorchIsSteady()
    {
        ClassicWorldLightCache cache = Prepared(ClassicLightFlags.CheapTorch);
        for (int i = 0; i < 20; i++)
        {
            cache.AdvanceFlicker(new EffectTime(i * 100));
        }

        Assert.Equal(1f, cache.Flicker.Factors[(2 * 16) + 3]);
    }

    /// <summary>The flicker leaves the light tables alone, so a still view publishes nothing for it.</summary>
    [Fact]
    public void AFlickerDoesNotChangeTheTables()
    {
        ClassicWorldLightCache cache = Prepared(ClassicLightFlags.NormalTorch);
        for (int i = 0; i < 6; i++)
        {
            cache.AdvanceFlicker(new EffectTime(i * 100));
            cache.PrepareFrame(View);
        }

        Assert.True(cache.TablesUnchanged);
        Assert.NotEqual(1f, cache.Flicker.Factors[(2 * 16) + 3]);
    }

    [Fact]
    public void ARebuiltCellStartsAtFullStrength()
    {
        ClassicWorldLightCache cache = Prepared(ClassicLightFlags.NormalTorch);
        for (int i = 0; i < 10; i++)
        {
            cache.AdvanceFlicker(new EffectTime(i * 100));
        }

        Assert.NotEqual(1f, cache.Flicker.Factors[(2 * 16) + 3]);
        cache.SetTerrain(new TilePos(4, 2), Torch(ClassicLightFlags.Terrain));
        cache.PrepareFrame(View);
        Assert.Equal(1f, cache.Flicker.Factors[(2 * 16) + 3]);
    }

    [Fact]
    public void ALitSpriteTakesTheFlickeredIntensity()
    {
        ClassicWorldLightCache cache = Prepared(ClassicLightFlags.NormalTorch);
        for (int i = 0; i < 10; i++)
        {
            cache.AdvanceFlicker(new EffectTime(i * 100));
        }

        ClassicPointLight torch = Torch(ClassicLightFlags.NormalTorch);
        ClassicPointLight[] lights = [torch];
        Vector3 at = torch.Position + new Vector3(0, 0, 1.9f);
        (byte red, byte _, byte _) = SpriteLighting.Lit(0, 0, 0, lights, at, cache.Flicker);
        (byte steady, byte _, byte _) = SpriteLighting.Lit(0, 0, 0, lights, at);
        Assert.True(red < steady, $"{red} is not below {steady}");
    }

    /// <summary>A lit flat sprite drawn through <see cref="EffectDrawList"/> takes the stepped factor too.</summary>
    [Fact]
    public void ALitEffectIsDrawnWithTheFlickeredIntensity()
    {
        ClassicWorldLightCache cache = Prepared(ClassicLightFlags.NormalTorch);
        for (int i = 0; i < 10; i++)
        {
            cache.AdvanceFlicker(new EffectTime(i * 100));
        }

        ConstructionParticle source = EffectDrawListTests.Particle(takesLight: true, red: 0, green: 0, blue: 0);
        source.XRaw = source.PreviousXRaw = (3 * Fp32.One) + 2048;
        source.YRaw = source.PreviousYRaw = (2 * Fp32.One) + 300;
        source.HeightRaw = source.PreviousHeightRaw = 3000 + 7782;   // 1.9 tiles over the torch, where its light is not yet full
        byte Red(ClassicTorchFlicker? flicker)
        {
            var list = new EffectDrawList(new GameDatabase([], [], [], new GlobalVariables()), 1)
            {
                TileLights = cache.TryGetVisibleTable, Flicker = flicker,
            };
            var quads = new EffectQuadBuffer();
            list.AddFlatQuad(quads, source, 1f, 1);
            return quads.Colours[0].Red;
        }

        byte steady = Red(null), flickered = Red(cache.Flicker);
        Assert.True(flickered < steady, $"{flickered} is not below {steady}");
    }
}
