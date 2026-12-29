// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>The view stream's per-wave draw order (0x004386F0, 0x00435660): the wave's randomness
/// test draws <c>value + 1</c> every update even when the value is zero (0x00438856), and the origin
/// draws the angle before the radius (0x0043567B), with the radius and height draws consumed only
/// when their bounds differ. The draw order is STRONGLY INFERRED from the binary; the exact native
/// coordinates are not reproduced: the expected positions are the model's existing double-sine
/// geometry (HYPOTHESIS), and the native Q16 trig table products with NEG and SAR16 at
/// 0x004356AD-0x004356D2 remain the residual Q2121 origin geometry. The mirror is the plain
/// <see cref="Dk2Lcg"/> in that draw order, checked against the seed-7 oracle 261, 1749, 1634, 629,
/// 1292, 165 (six draws read as <c>NextInt(2048)</c>). The model is driven only through the public
/// Emit/Request and AdvanceTo and read back through the particles' public positions, health and
/// count.</summary>
public class EffectGenerationRandomOrderTests
{
    [Fact]
    public void AZeroRandomnessWaveStillConsumesItsDraw_AndTheOriginDrawsAngleBeforeRadius_InHypothesisGeometry()
    {
        var model = new RoomConstructionParticles(Database(0), 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0));
        var effect = new RoomConstructionEffect(PlayerIds.FirstKeeper, new TilePos(2, 3));
        model.Emit(new SimEvent(new GameTick(0), "room", "construction_effect", "")
        { ConstructionEffect = effect });
        ConstructionParticle particle = Assert.Single(model.Particles);

        // Draw order (0x00438856, 0x0043567B): the zero randomness test consumes a draw, then the
        // angle, then the radius, then the height. Seed 7's second draw is 1749, which the angle
        // takes; the pre-fix stream skipped the test and handed that draw to the radius, so the
        // origin moved. The coordinates are the model's double-sine geometry (HYPOTHESIS), not the
        // native Q16 table products.
        var mirror = new Dk2Lcg(7);
        Assert.Equal(0, mirror.NextInt(1));
        int angleDraw = mirror.NextInt(2048);
        Assert.Equal(1749, angleDraw);
        int radius = mirror.NextInt(16 * 23);
        int height = 40 * 16 + mirror.NextInt((80 - 40) * 16);
        double angle = angleDraw * Math.PI / 1024;
        int baseX = CreatureState.CentreOf(effect.Tile.X);
        int baseY = CreatureState.CentreOf(effect.Tile.Y) - 128;
        int baseZ = effect.Height.Raw;
        Assert.Equal(baseX + (int)(Math.Sin(angle) * radius), particle.XRaw);
        Assert.Equal(baseY - (int)(Math.Cos(angle) * radius), particle.YRaw);
        Assert.Equal(baseZ + height, particle.HeightRaw);

        // Ordinary controls: one element per pass, the origin ring and height range, and the
        // authored lifetime.
        Assert.InRange(particle.XRaw, baseX - 16 * 23, baseX + 16 * 23);
        Assert.InRange(particle.YRaw, baseY - 16 * 23, baseY + 16 * 23);
        Assert.InRange(particle.HeightRaw, baseZ + 40 * 16, baseZ + 80 * 16 - 1);
        int health = particle.Health;
        Assert.InRange(health, 12, 16);
        for (int update = 1; update <= health; update++)
        {
            model.AdvanceTo(new EffectTime(update * 50 + 1));
        }

        Assert.Empty(model.Particles);
    }

    [Fact]
    public void ANonzeroRandomnessTestDrawsEveryUpdate_AndTheOriginKeepsAngleBeforeRadius_InHypothesisGeometry()
    {
        ushort randomness = 7;
        var mirror = new Dk2Lcg(7);
        int update = 0;
        while (true)
        {
            update++;
            if (mirror.NextInt(randomness + 1) == 0)
            {
                break;
            }

            if (update >= 1024)
            {
                Assert.Fail("seed 7's wave test did not pass within 1024 updates");
            }
        }

        int angleDraw = mirror.NextInt(2048);
        int radius = mirror.NextInt(16 * 23);
        int height = 40 * 16 + mirror.NextInt((80 - 40) * 16);

        var model = new RoomConstructionParticles(Database(randomness), 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0));
        model.Request(new ViewEffectRequest(new EffectId(RoomConstructionEffect.DefinitionId), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(8192))));
        for (int u = 1; u <= update; u++)
        {
            model.AdvanceTo(new EffectTime(u * 50 + 1));
            if (u < update)
            {
                Assert.Empty(model.Particles);
            }
        }

        // The expected coordinates are the model's double-sine geometry (HYPOTHESIS), not the
        // native Q16 table products.
        ConstructionParticle particle = Assert.Single(model.Particles);
        double angle = angleDraw * Math.PI / 1024;
        Assert.Equal(10240 + (int)(Math.Sin(angle) * radius), particle.XRaw);
        Assert.Equal(14336 - (int)(Math.Cos(angle) * radius), particle.YRaw);
        Assert.Equal(8192 + height, particle.HeightRaw);
        Assert.InRange(particle.XRaw, 10240 - 16 * 23, 10240 + 16 * 23);
        Assert.InRange(particle.YRaw, 14336 - 16 * 23, 14336 + 16 * 23);
        Assert.InRange(particle.HeightRaw, 8192 + 40 * 16, 8192 + 80 * 16 - 1);
        int health = particle.Health;
        Assert.InRange(health, 12, 16);
        model.AdvanceTo(new EffectTime(update * 50 + 51));
        Assert.Equal(health - 1, particle.Health);
    }

    [Fact]
    public void AGeneratedChildTakesTheOriginDrawnAngleBeforeRadius_InHypothesisGeometry()
    {
        // Flag 0x40: the generated id is created as a top-level child at the parent's origin draw
        // (DrawOrigin); the child's degenerate-range element lands exactly where DrawOrigin put it,
        // so the origin is observable through the public particle output. The expected coordinates
        // are the model's double-sine geometry (HYPOTHESIS), not the native Q16 table products.
        var model = new RoomConstructionParticles(GeneratedDatabase(), 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0));
        model.Request(new ViewEffectRequest(new EffectId(17), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(8192))));
        // Update 1: the parent's wave draws the gate (zero, still consumed), then the origin's
        // angle, radius and height; the child instance is created there and is not a particle yet.
        model.AdvanceTo(new EffectTime(51));
        Assert.Empty(model.Particles);
        // Update 2: the child's degenerate-range element emits exactly at the origin point.
        model.AdvanceTo(new EffectTime(101));
        ConstructionParticle child = Assert.Single(model.Particles);

        var mirror = new Dk2Lcg(7);
        Assert.Equal(0, mirror.NextInt(1));
        int angleDraw = mirror.NextInt(2048);
        Assert.Equal(1749, angleDraw);
        int radius = mirror.NextInt(16 * 23);
        int height = 40 * 16 + mirror.NextInt((80 - 40) * 16);
        double angle = angleDraw * Math.PI / 1024;
        Assert.Equal(10240 + (int)(Math.Sin(angle) * radius), child.XRaw);
        Assert.Equal(14336 - (int)(Math.Cos(angle) * radius), child.YRaw);
        Assert.Equal(8192 + height, child.HeightRaw);
        Assert.InRange(child.XRaw, 10240 - 16 * 23, 10240 + 16 * 23);
        Assert.InRange(child.YRaw, 14336 - 16 * 23, 14336 + 16 * 23);
        Assert.InRange(child.HeightRaw, 8192 + 40 * 16, 8192 + 80 * 16 - 1);
        Assert.Equal(14, child.Health);
    }

    [Fact]
    public void EqualRadiusAndHeightBoundsSkipTheirDraws_WhileTheAngleAlwaysDraws_InHypothesisGeometry()
    {
        // Emitters run newest first: the zero-radius wave consumes angle draw 2 (1749), but
        // stays at the base point. The fixed-radius wave exposes angle draw 5 (1292), so an
        // omitted gate/zero-radius angle or an extra equal-bounds draw moves its particle.
        // Each element draws its angle and velocity heading; equal radius/height bounds skip
        // those draws, and zero speed hides the heading. Expected offsets use the model's
        // double-sine geometry (HYPOTHESIS), not the native Q16 table products.
        var model = new RoomConstructionParticles(EqualBoundsDatabase(), 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0));
        model.Request(new ViewEffectRequest(new EffectId(20), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(8192))));
        model.Request(new ViewEffectRequest(new EffectId(19), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(8192))));
        model.AdvanceTo(new EffectTime(51));

        var mirror = new Dk2Lcg(7);
        Assert.Equal(0, mirror.NextInt(1));
        Assert.Equal(1749, mirror.NextInt(2048));
        Assert.Equal(1634, mirror.NextInt(2048));
        Assert.Equal(0, mirror.NextInt(1));
        int wideAngle = mirror.NextInt(2048);
        Assert.Equal(1292, wideAngle);
        mirror.NextInt(2048);

        ConstructionParticle zeroPart = model.Particles.Single(p => p.Definition.EffectElementId == 30);
        Assert.Equal(10240, zeroPart.XRaw);
        Assert.Equal(14336, zeroPart.YRaw);
        Assert.Equal(8192 + 40 * 16, zeroPart.HeightRaw);
        Assert.Equal(14, zeroPart.Health);

        int radius = 8 * 23;
        double wide = wideAngle * Math.PI / 1024;
        ConstructionParticle widePart = model.Particles.Single(p => p.Definition.EffectElementId == 31);
        Assert.Equal(10240 + (int)(Math.Sin(wide) * radius), widePart.XRaw);
        Assert.Equal(14336 - (int)(Math.Cos(wide) * radius), widePart.YRaw);
        Assert.Equal(8192 + 40 * 16, widePart.HeightRaw);
        Assert.InRange(widePart.XRaw, 10240 - radius, 10240 + radius);
        Assert.InRange(widePart.YRaw, 14336 - radius, 14336 + radius);
        Assert.Equal(2, model.Particles.Count);
    }

    private static GameDatabase Database(ushort randomness)
    {
        var art = new KwdArtResource("sprite", 0, new byte[12], 3, 0, 0, 0);
        var element = new EffectElementDef([])
        {
            Name = "chip",
            EffectElementId = 20,
            ArtResource = art,
            MinHp = 12,
            MaxHp = 16,
            MinScale = 1228,
            MaxScale = 2047,
        };
        var effect = new EffectDef([])
        {
            Name = "burst",
            EffectId = RoomConstructionEffect.DefinitionId,
            ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
            GenerateIds = [20],
            GenerationType = 4,
            ElementsPerTurn = 1,
            Flags = 0x80,
            MinHp = 2000,
            MaxHp = 2000,
            InnerOriginRange = 0,
            OuterOriginRange = 16,
            LowerHeightLimit = 40,
            UpperHeightLimit = 80,
            GenerateRandomness = randomness,
        };
        return new GameDatabase([], [], [], new GlobalVariables(), effects: [effect],
            effectElements: [element]);
    }

    private static GameDatabase GeneratedDatabase()
    {
        var art = new KwdArtResource("sprite", 0, new byte[12], 3, 0, 0, 0);
        var element = new EffectElementDef([])
        {
            Name = "chip",
            EffectElementId = 30,
            ArtResource = art,
            MinHp = 14,
            MaxHp = 14,
            MinScale = 1433,
            MaxScale = 1433,
        };
        var child = new EffectDef([])
        {
            Name = "child",
            EffectId = 18,
            ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
            GenerateIds = [30],
            GenerationType = 4,
            ElementsPerTurn = 1,
            Flags = 0x80,
            MinHp = 2000,
            MaxHp = 2000,
        };
        var parent = new EffectDef([])
        {
            Name = "parent",
            EffectId = 17,
            ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
            GenerateIds = [18],
            GenerationType = 4,
            ElementsPerTurn = 1,
            Flags = 0x80 | 0x40,
            MinHp = 2000,
            MaxHp = 2000,
            InnerOriginRange = 0,
            OuterOriginRange = 16,
            LowerHeightLimit = 40,
            UpperHeightLimit = 80,
        };
        return new GameDatabase([], [], [], new GlobalVariables(), effects: [parent, child],
            effectElements: [element]);
    }

    private static GameDatabase EqualBoundsDatabase()
    {
        var art = new KwdArtResource("sprite", 0, new byte[12], 3, 0, 0, 0);
        EffectElementDef Element(ushort id)
        {
            return new EffectElementDef([])
            {
                Name = $"element {id}",
                EffectElementId = id,
                ArtResource = art,
                MinHp = 14,
                MaxHp = 14,
                MinScale = 1433,
                MaxScale = 1433,
            };
        }

        EffectDef Effect(ushort id, ushort elementId, ushort inner, ushort outer)
        {
            return new EffectDef([])
            {
                Name = $"effect {id}",
                EffectId = id,
                ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
                Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
                GenerateIds = [elementId],
                GenerationType = 4,
                ElementsPerTurn = 1,
                Flags = 0x80,
                MinHp = 2000,
                MaxHp = 2000,
                InnerOriginRange = inner,
                OuterOriginRange = outer,
                LowerHeightLimit = 40,
                UpperHeightLimit = 40,
            };
        }

        return new GameDatabase([], [], [], new GlobalVariables(),
            effects: [Effect(19, 30, 0, 0), Effect(20, 31, 8, 8)],
            effectElements: [Element(30), Element(31)]);
    }
}
