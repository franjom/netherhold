// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>How one effect instance begets others (docs/research/heart-intro.md §3): a Next effect
/// is created with its parent (<c>0x00440350</c>), a death effect when the parent is removed after
/// its last element dies (<c>0x0043C041</c>, <c>0x004354F0</c>), flag 0x40 generates effects instead
/// of elements (<c>0x004386F0</c>), GenerateRandomness gates a wave, and a group art's members are
/// flung as elements at the instance's birth (<c>0x004347E0</c>).</summary>
public class EffectChainTests
{
    private const ushort First = 10, Next = 11, Death = 12, Generator = 13, Grouped = 14;
    private const ushort Sparkle = 20, Flake = 21, Part = 22;
    private const ushort GateParent = 50, GateChild = 51, GateBypassChild = 52;
    private const ushort GateContact = 53, GateHitSolid = 54, GateHitWater = 55, GateHitLava = 56;
    private const ushort GateWave = 57, GateNext = 58;
    private const ushort GateSparkle = 60, SolidSparkle = 61, WaterSparkle = 62, LavaSparkle = 63;
    private const ushort GateNextElement = 64, NextSparkle = 65;

    [Fact]
    public void TheNextEffectIsCreatedWithItsParent_AndTheDeathEffectOnlyAfterTheLastElementDies()
    {
        RoomConstructionParticles model = Model(out _);
        model.Request(new ViewEffectRequest(new EffectId(First), PlayerIds.FirstKeeper, Point(8192)));
        model.AdvanceTo(new EffectTime(51));
        // First (HP 1) and Next (HP 3) each emitted a wave on the first update.
        Assert.Contains(model.Particles, p => p.Definition.EffectElementId == Sparkle);
        Assert.Contains(model.Particles, p => p.Definition.EffectElementId == Flake);
        Assert.DoesNotContain(model.Particles, p => p.Definition.EffectElementId == Part);
        // First's HP is gone but its sparkle (HP 2) lives: no death effect yet.
        model.AdvanceTo(new EffectTime(101));
        Assert.DoesNotContain(model.Particles, p => p.Definition.EffectElementId == Part);
        // The sparkle dies on the update after; First is removed and Death (HP 1, element Part) begins.
        model.AdvanceTo(new EffectTime(151));
        model.AdvanceTo(new EffectTime(201));
        ConstructionParticle part = Assert.Single(model.Particles, p => p.Definition.EffectElementId == Part);
        Assert.Equal(8192, part.HeightRaw);
    }

    [Fact]
    public void AGeneratorEffectCreatesEffectsNotElements()
    {
        RoomConstructionParticles model = Model(out _);
        model.Request(new ViewEffectRequest(new EffectId(Generator), PlayerIds.FirstKeeper, Point(8192)));
        model.AdvanceTo(new EffectTime(51));
        // Generator (HP 1, flag 0x40, generates First) made a First instance, and First's own Next.
        Assert.Empty(model.Particles);
        model.AdvanceTo(new EffectTime(101));
        Assert.Contains(model.Particles, p => p.Definition.EffectElementId == Sparkle);
        Assert.Contains(model.Particles, p => p.Definition.EffectElementId == Flake);
    }

    [Fact]
    public void GenerateRandomnessLetsOnlySomeWavesThrough()
    {
        // Randomness 7 lets a wave through one update in eight: over 240 updates of a long-lived
        // effect, about 30 waves; every update emits without it.
        RoomConstructionParticles model = Model(out _, randomness: 7, hp: 240);
        model.Request(new ViewEffectRequest(new EffectId(Next), PlayerIds.FirstKeeper, Point(8192)));
        int waves = 0;
        for (int call = 1; call <= 240; call++)
        {
            int before = model.Particles.Count(p => p.VisualUpdates == 0);
            model.AdvanceTo(new EffectTime(call * 50 + 1));
            if (model.Particles.Any(p => p.VisualUpdates == 0))
            {
                waves++;
            }
        }
        Assert.InRange(waves, 12, 60);
        RoomConstructionParticles every = Model(out _);
        every.Request(new ViewEffectRequest(new EffectId(Next), PlayerIds.FirstKeeper, Point(8192)));
        for (int call = 1; call <= 3; call++)
        {
            every.AdvanceTo(new EffectTime(call * 50 + 1));
        }

        Assert.Equal(3, every.Particles.Count(p => p.Definition.EffectElementId == Flake));
    }

    [Fact]
    public void AGroupArtsMembersAreFlungAtBirth_EachDrawingItsOwnMeshHalfATurnFromTheInstance()
    {
        RoomConstructionParticles model = Model(out _, groupParts: name => name == "Group_test"
            ? [new EffectGroupPart("PartA", 1000, -2000, 300), new EffectGroupPart("PartB", -500, 0, 0)] : null);
        model.Request(new ViewEffectRequest(new EffectId(Grouped), PlayerIds.FirstKeeper, Point(8192),
            new Dk2Angle(100)));
        Assert.Equal(2, model.Particles.Count);
        ConstructionParticle a = model.Particles.Single(p => p.MeshEntry == "PartA");
        Assert.Equal(Part, a.Definition.EffectElementId);
        Assert.Equal((10240 + 1000, 14336 - 2000, 8192 + 300), (a.XRaw, a.YRaw, a.HeightRaw));
        Assert.Equal((100 + 0x400) & 2047, a.HeadingRaw);
        Assert.Equal("PartB", model.Particles.Single(p => p.MeshEntry == "PartB").MeshEntry);
        // The members are the instance's children: it is not removed until they die.
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(2, model.Particles.Count);
    }

    [Fact]
    public void AGroupPartTakesTheBirthFloorResponse_WithoutDying_AndTakesTheGroupRecordsScale()
    {
        // Like the shipped 215 and its element 396: the part dies at the floor (flag 1) and has no
        // scale range, and the Heart's KMF offsets put every member just below the lid's height.
        // 0x004347E0 allocates each member through 0x004352E0 and 0x00435F20, which runs the birth
        // floor test (0x00435FDA) before the launch velocity is installed: the flag-1 kill is
        // overwritten by the authored HP and the elasticity-0 bounce clamps the part to the floor.
        // The member's resource record carries scale 0x1000 (0x004358C0).
        var model = new RoomConstructionParticles(Database(0, partFlags: 1, partScale: 0), 7,
            () => new EffectTime(0), floorHeight: _ => new Fp32(8192),
            groupParts: name => name == "Group_test" ? [new EffectGroupPart("PartA", 0, 0, -400)] : null);
        model.Request(new ViewEffectRequest(new EffectId(Grouped), PlayerIds.FirstKeeper, Point(8192)));
        ConstructionParticle part = Assert.Single(model.Particles);
        Assert.Equal(8192, part.HeightRaw);
        Assert.Equal(4096, part.ScaleRaw);
    }

    [Theory]
    // Flag 0x800: lit at the base on creation (0x0043A1E0), then 0/4, 1/4 ... 4/4, held (0x0043A2E0).
    [InlineData(0x800u, new[] { 4, 0, 1, 2, 3, 4, 4 })]
    // Flag 0x1000: the base, then 4/4, 3/4 ... 0/4, held at 0.
    [InlineData(0x1000u, new[] { 4, 4, 3, 2, 1, 0, 0 })]
    // Flag 0x2000: half the duration each way, 0/2 to 2/2 then down to 0/2.
    [InlineData(0x2000u, new[] { 2, 0, 1, 2, 2, 1, 0 })]
    public void AnEffectsLightRampsByItsFadeDuration(uint fadeFlag, int[] shownSteps)
    {
        var model = new RoomConstructionParticles(LitDatabase(fadeFlag, fade: 4),
            7, () => new EffectTime(0), floorHeight: _ => new Fp32(0));
        model.Request(new ViewEffectRequest(new EffectId(Lit), PlayerIds.FirstKeeper, Point(8192)));
        var lights = new List<EffectLightView>();
        for (int update = 0; update < shownSteps.Length; update++)
        {
            if (update > 0)
            {
                model.AdvanceTo(new EffectTime(update * 50 + 1));
            }

            model.CollectLights(lights);
            EffectLightView light = Assert.Single(lights);
            Assert.Equal(shownSteps[update], light.RampStep);
        }
    }

    [Fact]
    public void AnEffectsLightGoesWithTheEffect_AndIsLitAtIntensity128()
    {
        // HP 1 and no elements: removed on its first update, as the shipped 208 is.
        var model = new RoomConstructionParticles(LitDatabase(0x1000, fade: 120, hp: 1, generates: false), 7,
            () => new EffectTime(0), floorHeight: _ => new Fp32(0));
        model.Request(new ViewEffectRequest(new EffectId(Lit), PlayerIds.FirstKeeper, Point(8192)));
        var lights = new List<EffectLightView>();
        model.CollectLights(lights);
        ClassicPointLight light = ClassicPointLight.FromEffect(Assert.Single(lights))!.Value;
        Assert.Equal(1f, light.Intensity);
        // Offset z 4096 over the instance; radius 10240 × 2 / 3; flag 0x1000 adds 256 to green.
        Assert.Equal(new System.Numerics.Vector3(2.5f, 3f, -3.5f), light.Position);
        Assert.Equal(6826f / 4096, light.Radius);
        Assert.Equal(new System.Numerics.Vector3(30f / 255, 400f / 255, 255f / 255), light.Colour);
        model.AdvanceTo(new EffectTime(51));
        model.CollectLights(lights);
        Assert.Empty(lights);
    }

    /// <summary>Q2113: the shipped Heart beat 59 chains to 242 and the end of level's 259 to 298, lights with no art
    /// (<c>0x004403F4</c>, <c>0x00434D97</c>). 242 starts at 14745 / 16 an update up, loses
    /// 327 of 4096 of it each update and dims from its 2nd to its 41st of 60.</summary>
    [InstallFact]
    public void TheHeartBeatAndTheLevelsEndCarryTheirLights()
    {
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var lights = new List<EffectLightView>();
        RoomConstructionParticles beat = Chained(database, 59);
        beat.CollectLights(lights);
        EffectLightView mana = Assert.Single(lights, light => light.Light == database.Effects[242].Light);
        Assert.Equal((8192, 60, 94, 39), (mana.Light.Radius, mana.Light.Red, mana.Light.Green, mana.Light.Blue));
        Assert.Equal((8192f, 40, 40), (mana.Height, mana.RampStep, mana.RampSteps));
        for (int update = 1; update <= 10; update++)
        {
            beat.AdvanceTo(new EffectTime(update * 50 + 1));
        }

        beat.CollectLights(lights);
        mana = Assert.Single(lights, light => light.Id == mana.Id);
        Assert.Equal((8192f + 5992, 31), (mana.Height, mana.RampStep));
        beat.AdvanceTo(new EffectTime(60 * 50 + 1));
        beat.CollectLights(lights);
        Assert.DoesNotContain(lights, light => light.Id == mana.Id);

        RoomConstructionParticles end = Chained(database, 259);
        end.CollectLights(lights);
        Assert.Single(lights, light => light.Light == database.Effects[298].Light);
    }

    /// <summary>Every Next id is made, whatever its kind (<c>0x004403F4</c>-<c>0x00440401</c>): a link ours cannot draw yet
    /// does not end the chain.</summary>
    [Fact]
    public void ALinkThatIsNotDrawnDoesNotEndTheChain()
    {
        const ushort undrawnId = 900;
        GameDatabase plain = Database(0);
        EffectDef first = plain.Effects[First] with { NextEffectId = undrawnId };
        EffectDef undrawn = plain.Effects[Next] with { EffectId = undrawnId, GenerationType = 5, NextEffectId = Next };
        var database = new GameDatabase([], [], [], new GlobalVariables(), effects: [first, undrawn, plain.Effects[Next]],
            effectElements: [.. plain.EffectElements.Values]);
        var model = new RoomConstructionParticles(database, 7, () => new EffectTime(0), floorHeight: _ => new Fp32(0));
        model.Request(new ViewEffectRequest(new EffectId(First), PlayerIds.FirstKeeper, Point(8192)));
        model.AdvanceTo(new EffectTime(51));
        Assert.Contains(model.Particles, particle => particle.Definition.EffectElementId == Sparkle);
        Assert.Contains(model.Particles, particle => particle.Definition.EffectElementId == Flake);
    }

    private static RoomConstructionParticles Chained(GameDatabase database, ushort effect)
    {
        var model = new RoomConstructionParticles(database, 7, () => new EffectTime(0), floorHeight: _ => new Fp32(0));
        model.Request(new ViewEffectRequest(new EffectId(effect), PlayerIds.FirstKeeper, Point(8192)));
        return model;
    }

    /// <summary>Q609: the sprites ADR-0493's lit draw got wrong (the Heart's dust 381, static 383, sparkles 384 and
    /// 408, the claim mist 142 and 143) are additive in the shipped data, so DK2 never lights them.</summary>
    [InstallFact]
    public void TheSpritesThatLookedWrongLitAreAdditiveAndStayUnlit()
    {
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        foreach (ushort id in new ushort[] { 381, 383, 384, 408, 142, 143 })
        {
            Assert.False(SpriteLighting.IsLit(database.EffectElements[id].ArtResource.Type), $"element {id}");
        }

        Assert.True(SpriteLighting.IsLit(database.EffectElements[27].ArtResource.Type));
    }

    [Fact]
    public void ALightMadeByAWaveIsSteppedInTheSameUpdate_OneMadeByARemovalOnTheNext()
    {
        // 0x0043BFE0 updates every effect, then every light, then removes the spent effects. A
        // generator's wave (as 209 makes 210) comes before the light pass: its rising light shows 0
        // after that update. A death effect (as 224 makes 208) comes after it: it shows the base
        // colour (0x0043A1E0) until the next update steps it.
        var lights = new List<EffectLightView>();
        var waved = new RoomConstructionParticles(LitDatabase(0x800, fade: 4), 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0));
        waved.Request(new ViewEffectRequest(new EffectId(LitGenerator), PlayerIds.FirstKeeper, Point(8192)));
        waved.AdvanceTo(new EffectTime(51));
        waved.CollectLights(lights);
        Assert.Equal(0, Assert.Single(lights).RampStep);

        var died = new RoomConstructionParticles(LitDatabase(0x800, fade: 4), 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0));
        died.Request(new ViewEffectRequest(new EffectId(LitParent), PlayerIds.FirstKeeper, Point(8192)));
        died.AdvanceTo(new EffectTime(51));
        died.CollectLights(lights);
        Assert.Equal(4, Assert.Single(lights).RampStep);
        died.AdvanceTo(new EffectTime(101));
        died.CollectLights(lights);
        Assert.Equal(0, Assert.Single(lights).RampStep);
    }

    [InstallFact]
    public void NoShippedHeartStartupParticleSelectsAKeeperOrCyclingPalette()
    {
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var effects = new Queue<EffectDef>(new ushort[] { 223, 225, 314 }.Select(id => database.Effects[id]));
        var elements = new Queue<EffectElementDef>();
        var seenEffects = new HashSet<EffectId>();
        var seenElements = new HashSet<ushort>();
        while (effects.Count != 0 || elements.Count != 0)
        {
            if (effects.Count != 0)
            {
                EffectDef effect = effects.Dequeue();
                if (!seenEffects.Add(new EffectId(effect.EffectId)))
                {
                    continue;
                }

                foreach (ushort id in new[] { effect.NextEffectId, effect.DeathEffectId,
                    effect.HitSolidEffectId, effect.HitWaterEffectId, effect.HitLavaEffectId })
                {
                    if (id != 0)
                    {
                        effects.Enqueue(database.Effects[id]);
                    }
                }

                foreach (ushort id in effect.GenerateIds.Where(id => id != 0))
                {
                    if ((effect.Flags & 0x40) != 0)
                    {
                        effects.Enqueue(database.Effects[id]);
                    }
                    else
                    {
                        elements.Enqueue(database.EffectElements[id]);
                    }
                }
            }
            else
            {
                EffectElementDef element = elements.Dequeue();
                if (!seenElements.Add(element.EffectElementId))
                {
                    continue;
                }

                Assert.Equal(0u, element.ArtResource.Flags & 0x2u);
                foreach (ushort id in new[] { element.DeathElementId, element.HitSolidElementId,
                    element.HitWaterElementId, element.HitLavaElementId })
                {
                    if (id != 0)
                    {
                        elements.Enqueue(database.EffectElements[id]);
                    }
                }

                if (element.NextEffectId != 0)
                {
                    effects.Enqueue(database.Effects[element.NextEffectId]);
                }
            }
        }
        Assert.Equal(11, seenEffects.Count);
        Assert.Equal(new ushort[] { 379, 380, 381, 382, 383, 384, 396, 403, 406, 407, 408, 525 },
            seenElements.Order());
    }

    [InstallFact]
    public void TheHeartPlugsNinePiecesFlyOnTheirFirstUpdate_IfKmfGroupZPointsDown()
    {
        // Effect 215 at the plug's height with the floor there: every member of Group_plugbroke is
        // born just under it (its KMF z read as down, INFERRED) and takes the birth floor response
        // (0x00435FDA), landing at or above the floor (the flag-1 kill is overwritten by the authored
        // HP); its first step (element 396's vz 16384..22528 less mass 1638) lifts it clear
        // (heart-intro.md section 3).
        string install = Dk2InstallGate.Path;
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(install);
        using var art = DK2.Art.InstallArtProvider.Open(install, database);
        IReadOnlyList<EffectGroupPart>? Parts(string name)
        {
            return art.TryLoadGroup(name, out DK2.Art.Kmf.KmfGroup group)
            ? group.Elements.Select(member => new EffectGroupPart(member.Name, (int)(member.Position.X * Fp32.One),
                (int)(member.Position.Y * Fp32.One), (int)(-member.Position.Z * Fp32.One))).ToList()
            : null;
        }

        var model = new RoomConstructionParticles(database, 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(Fp32.One), groupParts: Parts);
        model.Request(new ViewEffectRequest(new EffectId(215), PlayerIds.FirstKeeper, Point(Fp32.One)));
        Assert.Equal(9, model.Particles.Count(p => p.MeshEntry != null));
        Assert.All(model.Particles, p => Assert.True(p.HeightRaw >= Fp32.One));
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(9, model.Particles.Count(p => p.MeshEntry != null));
        Assert.All(model.Particles, p => Assert.True(p.HeightRaw > Fp32.One && p.ScaleRaw == Fp32.One));
    }

    [InstallFact]
    public void HeartDeath0049BD20RunsTheShippedExplosionGraphAndArchDebrisToCompletion()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(install);
        using var art = DK2.Art.InstallArtProvider.Open(install, database);
        IReadOnlyList<EffectGroupPart>? Parts(string name)
        {
            return art.TryLoadGroup(name, out DK2.Art.Kmf.KmfGroup group)
            ? group.Elements.Select(member => new EffectGroupPart(member.Name, (int)(member.Position.X * Fp32.One),
                (int)(member.Position.Y * Fp32.One), (int)(-member.Position.Z * Fp32.One))).ToList()
            : null;
        }

        Assert.Equal((ushort)76, database.Objects[13].DeathEffectId);
        Assert.Equal("Group_dharch", database.Effects[300].ArtResource.Name);
        var model = new RoomConstructionParticles(database, 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0), groupParts: Parts);
        model.Request(new ViewEffectRequest(new EffectId(database.Objects[13].DeathEffectId),
            new PlayerId(4), Point(0)));
        // Child effects are generated on their first visual update, not at the request.
        for (int update = 1; update <= 3; update++)
        {
            model.AdvanceTo(new EffectTime(update * 50 + 1));
        }

        Assert.Contains(model.Particles, p => p.Definition.EffectElementId == 512 && p.MeshEntry != null);
        // Arch debris contract: at least one of 183/506/507 is alive at the sample. After the Q2121
        // view-stream correction (the wave's randomness test draws even at zero) the ids alive at
        // the single update-3 sample are a stream-dependent detail this regression does not pin, so
        // the same existential requirement is observed across the run's existing bounded window,
        // keeping the mesh-512 group part check at update 3 and the final-empty-at-400 contract.
        bool sawArchDebris = model.Particles.Any(p => p.MeshEntry == null && p.Definition.EffectElementId is 183 or 506 or 507);
        for (int update = 4; update <= 400; update++)
        {
            model.AdvanceTo(new EffectTime(update * 50 + 1));
            sawArchDebris |= model.Particles.Any(p => p.MeshEntry == null && p.Definition.EffectElementId is 183 or 506 or 507);
        }

        Assert.True(sawArchDebris);
        Assert.Empty(model.Particles);
    }

    // Q2119: a child effect begets through view slot +0x94 (0x0043A8E0), which forwards to the gated
    // creator 0x00440420; the parent's acceptance does not carry to the child's own point. The
    // top-level requests below are Ungated, as a shot trail's (slot +0x98) is, so the child's own
    // gate is what the assertions exercise.

    [Theory]
    [InlineData(true, GateChild, true)]
    [InlineData(false, GateChild, false)]
    [InlineData(false, GateBypassChild, true)]
    public void AFlag0x40GeneratedChildTakesTheGateAtItsOwnPoint(bool inCamera, ushort child, bool creates)
    {
        RoomConstructionParticles model = GateModel(child, 0, cameraVisible: _ => inCamera);
        model.Request(new ViewEffectRequest(new EffectId(GateParent), PlayerIds.FirstKeeper, Point(8192))
            with { Visibility = EffectVisibility.Ungated });
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        if (creates)
        {
            Assert.Contains(model.Particles, p => p.Definition.EffectElementId == GateSparkle);
        }
        else
        {
            // The parent was accepted ungated; the child's point, off camera, is refused.
            Assert.Empty(model.Particles);
        }
    }

    // The gate must see the child's own id: the native generated call passes the generated id into
    // the gated slot +0x94, and the visibility adapters classify by it (WorldEffectVisibility.Effect).
    // A callback that distinguishes parent from child id must decide the child by the child's id.

    [Theory]
    [InlineData(GateParent, true)]
    [InlineData(GateChild, false)]
    public void AFlag0x40GeneratedChildIsGatedByItsOwnId_NotTheParents(ushort refusedId, bool creates)
    {
        RoomConstructionParticles model = GateModel(GateChild, 0, effectVisible: r => r.EffectId.Value != refusedId);
        model.Request(new ViewEffectRequest(new EffectId(GateParent), PlayerIds.FirstKeeper, Point(8192))
            with { Visibility = EffectVisibility.Ungated });
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        if (creates)
        {
            Assert.Contains(model.Particles, p => p.Definition.EffectElementId == GateSparkle);
        }
        else
        {
            Assert.Empty(model.Particles);
        }
    }

    [Theory]
    [InlineData((TerrainFlags)0, SolidSparkle, false)]
    [InlineData(TerrainFlags.Lava, WaterSparkle, false)]
    [InlineData(TerrainFlags.Water, LavaSparkle, false)]
    [InlineData((TerrainFlags)0, SolidSparkle, true)]
    public void AnEmitterFloorContactChildTakesTheGateAtTheContactPoint_AndKeepsTheSwappedLiquidSelection(
        TerrainFlags terrain, ushort sparkle, bool hidden)
    {
        RoomConstructionParticles model = GateModel(GateChild, 8192,
            effectVisible: hidden ? _ => false : null, terrainFlags: _ => terrain);
        model.Request(new ViewEffectRequest(new EffectId(GateContact), PlayerIds.FirstKeeper, Point(8192))
            with { Visibility = EffectVisibility.Ungated });
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        if (hidden)
        {
            Assert.Empty(model.Particles);
        }
        else
        {
            // The file's HitWater/HitLava names are reversed in this branch (0x004470EF): lava takes
            // HitWaterEffectId, water takes HitLavaEffectId.
            Assert.Contains(model.Particles, p => p.Definition.EffectElementId == sparkle);
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void AnElementsNextEffectTakesTheGateAtTheElementsPoint(bool visible, bool creates)
    {
        RoomConstructionParticles model = GateModel(GateChild, 0, effectVisible: visible ? null : _ => false);
        model.Request(new ViewEffectRequest(new EffectId(GateWave), PlayerIds.FirstKeeper, Point(8192))
            with { Visibility = EffectVisibility.Ungated });
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        model.AdvanceTo(new EffectTime(151));
        if (creates)
        {
            Assert.Contains(model.Particles, p => p.Definition.EffectElementId == NextSparkle);
        }
        else
        {
            // The element is still allocated (the element-side gate is Q2125); its Next effect,
            // refused at the element's point, leaves nothing.
            Assert.Empty(model.Particles);
        }
    }

    private const ushort Lit = 30, LitGenerator = 31, LitParent = 32;

    private static GameDatabase LitDatabase(uint fadeFlag, ushort fade, ushort hp = 20, bool generates = true)
    {
        var sparkle = new EffectElementDef([])
        {
            Name = "sparkle", EffectElementId = Sparkle, ArtResource = new KwdArtResource("Sparkle-03g", 0, new byte[12], 3, 0, 0, 0),
            MinHp = 2, MaxHp = 2, MinScale = 1024, MaxScale = 1024,
        };
        var lit = new EffectDef([])
        {
            Name = "lit", EffectId = Lit, ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            // Effect 210's light: rgb 30,144,255, radius 10240, z 4096, flags 0x1002.
            Light = new KwdLight(0, 0, 4096, 10240, 0x1002, 30, 144, 255, 0),
            GenerateIds = generates ? [Sparkle] : [], Flags = 0x80 | fadeFlag, FadeDuration = fade,
            GenerationType = 4, ElementsPerTurn = 1, MinHp = hp, MaxHp = hp,
        };
        var unlit = new EffectDef([])
        {
            Name = "unlit", ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0), GenerationType = 4, ElementsPerTurn = 1, MinHp = 1, MaxHp = 1,
            GenerateIds = [],
        };
        EffectDef generator = unlit with { Name = "lit generator", EffectId = LitGenerator, GenerateIds = [Lit], Flags = 0x80 | 0x40 };
        EffectDef parent = unlit with { Name = "lit parent", EffectId = LitParent, DeathEffectId = Lit, Flags = 0x80 };
        return new GameDatabase([], [], [], new GlobalVariables(), effects: [lit, generator, parent], effectElements: [sparkle]);
    }

    private static FpPosition3 Point(int height)
    {
        return new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(height));
    }

    private static RoomConstructionParticles Model(out GameDatabase database, ushort randomness = 0,
        Func<string, IReadOnlyList<EffectGroupPart>?>? groupParts = null, ushort hp = 3)
    {
        database = Database(randomness, hp);
        return new RoomConstructionParticles(database, 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(0), groupParts: groupParts);
    }

    private static GameDatabase Database(ushort randomness, ushort nextHp = 3, uint partFlags = 0, int partScale = 1024)
    {
        var art = new KwdArtResource("Sparkle-03g", 0, new byte[12], 3, 0, 0, 0);
        var sparkle = new EffectElementDef([])
        {
            Name = "sparkle", EffectElementId = Sparkle, ArtResource = art, MinHp = 2, MaxHp = 2,
            MinScale = 1024, MaxScale = 1024, Red = 10, Green = 255, Blue = 200
        };
        EffectElementDef flake = sparkle with { Name = "flake", EffectElementId = Flake, MinHp = 10, MaxHp = 10 };
        EffectElementDef part = sparkle with { Name = "part", EffectElementId = Part, MinHp = 10, MaxHp = 10, ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Flags = partFlags, MinScale = partScale, MaxScale = partScale };
        EffectDef Effect(ushort id, string name, ushort hp, ushort[] generates, ushort next = 0, ushort death = 0,
            uint flags = 0x80, KwdArtResource? ownArt = null, byte perTurn = 1)
        {
            return new EffectDef([])
            {
                Name = name,
                EffectId = id,
                ArtResource = ownArt ?? new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
                Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
                GenerateIds = generates,
                Flags = flags,
                GenerationType = 4,
                ElementsPerTurn = perTurn,
                MinHp = hp,
                MaxHp = hp,
                NextEffectId = next,
                DeathEffectId = death,
                GenerateRandomness = randomness,
            };
        }

        EffectDef first = Effect(First, "first", 1, [Sparkle], next: Next, death: Death);
        EffectDef nextEffect = Effect(Next, "next", nextHp, [Flake]);
        EffectDef death = Effect(Death, "death", 1, [Part]);
        EffectDef generator = Effect(Generator, "generator", 1, [First], flags: 0x80 | 0x40);
        // Like the shipped 215: a group art and no wave of its own (ElementsPerTurn 0).
        EffectDef grouped = Effect(Grouped, "grouped", 1, [Part], ownArt: new KwdArtResource("Group_test", 0, new byte[12], 8, 0, 0, 0), perTurn: 0);
        return new GameDatabase([], [], [], new GlobalVariables(), effects: [first, nextEffect, death, generator, grouped],
            effectElements: [sparkle, flake, part]);
    }

    private static RoomConstructionParticles GateModel(ushort generatedChild, int floor,
        Func<ViewEffectRequest, bool>? effectVisible = null, Func<ViewEffectRequest, bool>? cameraVisible = null,
        Func<TilePos, TerrainFlags>? terrainFlags = null)
    {
        return new RoomConstructionParticles(GateDatabase(generatedChild), 7, () => new EffectTime(0),
            floorHeight: _ => new Fp32(floor), effectVisible: effectVisible, cameraVisible: cameraVisible,
            terrainFlags: terrainFlags);
    }

    private static GameDatabase GateDatabase(ushort generatedChild)
    {
        var art = new KwdArtResource("Sparkle-03g", 0, new byte[12], 3, 0, 0, 0);
        EffectElementDef Element(ushort id, ushort next = 0, ushort hp = 2)
        {
            return new EffectElementDef([])
            {
                Name = $"element {id}", EffectElementId = id, ArtResource = art, MinHp = hp, MaxHp = hp,
                MinScale = 1024, MaxScale = 1024, NextEffectId = next,
            };
        }
        EffectDef Effect(ushort id, string name, uint flags, ushort[] generates)
        {
            return new EffectDef([])
            {
                Name = name, EffectId = id, ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
                Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0), GenerateIds = generates, Flags = flags,
                GenerationType = 4, ElementsPerTurn = 1, MinHp = 1, MaxHp = 1,
            };
        }

        EffectDef contact = Effect(GateContact, "gate contact", 0x80, [])
            with { MinSpeedYz = -4096, MaxSpeedYz = -4096, HitSolidEffectId = GateHitSolid,
                HitWaterEffectId = GateHitWater, HitLavaEffectId = GateHitLava };
        return new GameDatabase([], [], [], new GlobalVariables(),
            effects: [Effect(GateParent, "gate parent", 0x80 | 0x40, [generatedChild]),
                Effect(GateChild, "gate child", 0x80, [GateSparkle]),
                Effect(GateBypassChild, "gate bypass child", 0x80 | 0x8000, [GateSparkle]),
                contact, Effect(GateHitSolid, "gate hit solid", 0x80, [SolidSparkle]),
                Effect(GateHitWater, "gate hit water", 0x80, [WaterSparkle]),
                Effect(GateHitLava, "gate hit lava", 0x80, [LavaSparkle]),
                Effect(GateWave, "gate wave", 0x80, [GateNextElement]),
                Effect(GateNext, "gate next", 0x80, [NextSparkle])],
            effectElements: [Element(GateSparkle), Element(SolidSparkle), Element(WaterSparkle),
                Element(LavaSparkle), Element(GateNextElement, next: GateNext, hp: 1), Element(NextSparkle)]);
    }
}
