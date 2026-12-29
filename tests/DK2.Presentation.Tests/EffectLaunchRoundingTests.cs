// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>The launch quotient of 0x00435F20 (0x0043610E-0x00436143): DK2 floors the signed
/// speed-times-trig-table product toward minus infinity and negates the vertical component only
/// after that flooring (Q2118). The fixtures keep every draw range fixed, so the launch headings
/// follow the wave's probability draw; seed 7's origin angle 1749 and velocity heading 1634
/// are also pinned in ShotEffectEngineTests.</summary>
public class EffectLaunchRoundingTests
{
    [Fact]
    public void SignedLaunchQuotientsFloorTowardMinusInfinity()
    {
        // After the wave's probability draw, element 2 emits first (GenerateIds runs in reverse).
        // Its heading is draw 3 (1634); element 1's is draw 5 (1292). At speed 3 all four
        // quotients are non-integral; negative ones floor away from zero rather than truncate.
        RoomConstructionParticles model = Model(seed: 7, speed: 3);
        model.Request(new ViewEffectRequest(new EffectId(17), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(0))));
        model.AdvanceTo(new EffectTime(51));

        ConstructionParticle first = model.Particles.Single(p => p.Definition.EffectElementId == 1);
        ConstructionParticle second = model.Particles.Single(p => p.Definition.EffectElementId == 2);
        Assert.Equal(-3, second.VelocityX); // floor(-2.865); truncation would give -2
        Assert.Equal(0, second.VelocityY); // -floor(0.888)
        Assert.Equal(-3, first.VelocityX); // floor(-2.198); truncation would give -2
        Assert.Equal(3, first.VelocityY); // -floor(-2.042); truncation would give +2
    }

    [Fact]
    public void AZeroSpeedElementLaunchesStill()
    {
        RoomConstructionParticles model = Model(seed: 7, speed: 0);
        model.Request(new ViewEffectRequest(new EffectId(17), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(0))));
        model.AdvanceTo(new EffectTime(51));
        Assert.All(model.Particles, p => Assert.Equal((0, 0, 0), (p.VelocityX, p.VelocityY, p.VelocityZ)));
    }

    private static RoomConstructionParticles Model(uint seed, int speed)
    {
        // Equal ranges skip their draws; the probability gate still draws at randomness zero.
        // Each element then consumes its origin angle and velocity heading, in reverse id order.
        var drawn = new Dk2Lcg(seed);
        Assert.Equal(0, drawn.NextInt(1));
        Assert.Equal(1749, drawn.NextInt(2048));
        Assert.Equal(1634, drawn.NextInt(2048));
        Assert.Equal(629, drawn.NextInt(2048));
        Assert.Equal(1292, drawn.NextInt(2048));
        return new RoomConstructionParticles(Database(speed), seed, () => new EffectTime(0));
    }

    /// <summary>The fixed-range fixture of ViewEffectParticleTests, with one launch speed range and
    /// the two elements in reverse emission order.</summary>
    private static GameDatabase Database(int speed)
    {
        EffectElementDef Element(int id)
        {
            return new EffectElementDef([])
            {
                Name = "element",
                EffectElementId = (ushort)id,
                ArtResource = new KwdArtResource("sprite", 0, new byte[12], 3, 0, 0, 0),
                MinHp = 20,
                MaxHp = 20,
                MinScale = 1024,
                MaxScale = 1024,
                MinSpeedXy = speed,
                MaxSpeedXy = speed
            };
        }

        var effect = new EffectDef([])
        {
            EffectId = 17, Name = "launch", ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
            GenerationType = 4, ElementsPerTurn = 1, GenerateIds = [1, 2],
            MinHp = 1, MaxHp = 1,
        };
        return new GameDatabase([], [], [], new GlobalVariables(), effects: [effect],
            effectElements: [Element(1), Element(2)]);
    }
}
