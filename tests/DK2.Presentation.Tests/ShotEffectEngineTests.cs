// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Reflection;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public class ShotEffectEngineTests
{
    [InstallFact]
    public void ChosenCreatureSingleElementProducesFloorStarsAndLaterFloatingStars()
    {
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        EffectDef effect = database.Effects[102];
        EffectElementDef element = database.EffectElements[243];
        Assert.Equal(new ushort[] { 243, 0, 0, 0, 0, 0, 0, 0 }, effect.GenerateIds);
        Assert.Equal(0, effect.NextEffectId);
        Assert.Equal(0, effect.DeathEffectId);
        Assert.Equal(0, element.NextEffectId);
        Assert.Equal(-819, element.Mass);
        var model = new RoomConstructionParticles(database, 7, () => default, floorHeight: _ => new Fp32(Fp32.One));
        model.Request(Request() with { EffectId = new EffectId(102), Position = Point(10000, 12000, Fp32.One) });
        for (int step = 1; step <= 20; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        Assert.All(model.Particles, star => Assert.Equal((ushort)243, star.Definition.EffectElementId));
        Assert.Contains(model.Particles, star => star.HeightRaw >= Fp32.One + 2048);
        Assert.Contains(model.Particles, star => star.HeightRaw == Fp32.One);
        for (int step = 21; step <= 54; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        Assert.Empty(model.Particles);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(16u)]
    public void BirthFloorPlacementPrecedesAuthoredLaunchVelocityAndHealth(uint flags)
    {
        EffectDef source = Effect() with { LowerHeightLimit = unchecked((ushort)-150),
            UpperHeightLimit = unchecked((ushort)-150) };
        EffectElementDef moving = Element() with { Flags = flags, MinSpeedXy = 7372, MaxSpeedXy = 7372,
            MinSpeedYz = 160, MaxSpeedYz = 160 };
        var model = new RoomConstructionParticles(new GameDatabase([], [], [], new GlobalVariables(),
            effects: [source], effectElements: [moving]), 7, () => default, floorHeight: _ => new Fp32(Fp32.One));
        model.Request(Request() with { Position = Point(10000, 12000, Fp32.One) });

        model.AdvanceTo(new EffectTime(51));

        ConstructionParticle particle = Assert.Single(model.Particles);
        Assert.Equal(Fp32.One, particle.HeightRaw);
        Assert.True(particle.VelocityX != 0 || particle.VelocityY != 0);
        Assert.Equal(160, particle.VelocityZ);
        Assert.Equal(20, particle.Health);
    }

    [InstallFact]
    public void ChosenCreatureStarsStartAtTheFloorAndExpandInsteadOfLosingTheirHorizontalLaunch()
    {
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var model = new RoomConstructionParticles(database, 7, () => default, floorHeight: _ => new Fp32(Fp32.One));
        model.Request(Request() with { EffectId = new EffectId(102), Position = Point(10000, 12000, Fp32.One) });
        model.AdvanceTo(new EffectTime(51));
        ConstructionParticle[] first = [.. model.Particles];
        Assert.Equal(16, first.Length);
        Assert.All(first, star => Assert.Equal(Fp32.One, star.HeightRaw));

        model.AdvanceTo(new EffectTime(101));

        Assert.All(first, star =>
        {
            Assert.True(star.XRaw != 10000 || star.YRaw != 12000);
            Assert.True(star.HeightRaw > Fp32.One);
        });
        for (int step = 3; step <= 54; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        Assert.Empty(model.Particles);
    }

    [Fact]
    public void SignedOriginHeightPlacesChosenCreatureStarsNearTheFeetInsteadOfAboveTheMap()
    {
        EffectDef chosen = Effect() with
        {
            LowerHeightLimit = unchecked((ushort)-150),
            UpperHeightLimit = unchecked((ushort)-150),
        };
        EffectElementDef rising = Element() with { Mass = -819, AirFriction = 655 };
        RoomConstructionParticles model = Model([chosen], [rising]);
        model.Request(Request() with { Position = Point(10000, 12000, Fp32.One) });

        model.AdvanceTo(new EffectTime(51));

        ConstructionParticle star = Assert.Single(model.Particles);
        Assert.Equal(Fp32.One - 2400, star.HeightRaw);
        model.AdvanceTo(new EffectTime(101));
        Assert.True(star.HeightRaw > Fp32.One - 2400);
        Assert.True(star.VelocityZ > 0);
    }

    [Theory]
    [InlineData(false, 4596)]
    [InlineData(true, 7500)]
    public void GroundRelativeFlamesResolveBeforeTheVisibilityGateWithoutChangingTheirRandomOffset(bool hasCreature, int expected)
    {
        FpPosition3 observed = default;
        var model = new RoomConstructionParticles(new GameDatabase([], [], [], new GlobalVariables(),
            effects: [Effect()], effectElements: [Element()]), 7, () => default,
            floorHeight: point => new Fp32(point.X.Raw < 10000 ? 4096 : 0), effectVisible: request => { observed = request.Position; return true; },
            creatureGroundHeight: id => id.Value == 3 ? new Fp32(7000) : null);
        model.Request(Request() with { Position = Point(10000, 12000, 500), HeightSpace = EffectHeightSpace.AboveGround,
            GroundAnchor = Point(9999, 12000, 0), GroundCreatureId = new CreatureId(hasCreature ? 3 : 0) });
        Assert.Equal(expected, observed.Z.Raw);
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(expected, Assert.Single(model.Particles).HeightRaw);
    }

    [Fact]
    public void ViewRandomnessUsesTheNativeGeneratorAndKeepsTheDiscardedUniformDraw()
    {
        EffectElementDef moving = Element() with { MinSpeedXy = 4096, MaxSpeedXy = 4096 };
        RoomConstructionParticles uniform = Model([Effect()], [moving]);
        uniform.Request(Request());
        uniform.AdvanceTo(new EffectTime(51));
        // Seed 7: probability draw 3D20BDBA, origin E9DAB1D1 (1749), heading 9CCC40FC (1634).
        ConstructionParticle particle = Assert.Single(uniform.Particles);
        Assert.Equal((-3913, -1213), (particle.VelocityX, particle.VelocityY));
        RoomConstructionParticles jet = Model([Effect() with { DirectionalSpread = 1 }], [moving]);
        jet.Request(Request());
        jet.AdvanceTo(new EffectTime(51));
        // After the discarded uniform heading, ED4EA82B supplies 5 of 8: heading 512+5-4=513.
        particle = Assert.Single(jet.Particles);
        Assert.Equal((4095, 13), (particle.VelocityX, particle.VelocityY));
    }

    [Fact]
    public void ALaunchVelocityIsAddedToTheEffectsOwn()
    {
        RoomConstructionParticles model = Model([Effect() with { Flags = 0x100, MinSpeedYz = 160, MaxSpeedYz = 160 }]);
        model.Request(Request() with { LaunchVelocity = Point(32, 48, 64) });
        model.AdvanceTo(new EffectTime(51));
        ConstructionParticle child = Assert.Single(model.Particles);
        Assert.Equal((32, 48, 224), (child.VelocityX, child.VelocityY, child.VelocityZ));
    }

    [Fact]
    public void InheritanceAddsBothCarriedAndEmitterMotionOnlyWithFlag100()
    {
        EffectDef source = Effect() with { Flags = 0x100, MinSpeedYz = 160, MaxSpeedYz = 160 };
        RoomConstructionParticles inherited = Model([source]);
        inherited.Request(Request() with { CarriedVelocity = Point(32, 48, 64) });
        inherited.AdvanceTo(new EffectTime(51));
        ConstructionParticle child = Assert.Single(inherited.Particles);
        Assert.Equal((32, 48, 224), (child.VelocityX, child.VelocityY, child.VelocityZ));
        RoomConstructionParticles plain = Model([source with { Flags = 0 }]);
        plain.Request(Request() with { CarriedVelocity = Point(32, 48, 64) });
        plain.AdvanceTo(new EffectTime(51));
        Assert.Equal(0, Assert.Single(plain.Particles).VelocityZ);
    }

    [Theory]
    [InlineData(0u, 512)]
    [InlineData(0x400u, 0)]
    public void ElementHeadingDropsParentOnlyWith400(uint flags, int heading)
    {
        RoomConstructionParticles model = Model([Effect() with { Flags = flags }]);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(heading, Assert.Single(model.Particles).HeadingRaw);
    }

    [Fact]
    public void DirectionalSpreadMakesAJetAndFlightYawUsesItsActualVelocity()
    {
        EffectElementDef element = Element() with { Flags = 0x40, MinSpeedXy = 16384, MaxSpeedXy = 16384 };
        RoomConstructionParticles model = Model([Effect() with { DirectionalSpread = 1, ElementsPerTurn = 20 }], [element]);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(20, model.Particles.Count);
        Assert.All(model.Particles, p =>
        {
            Assert.InRange(p.VelocityX, 16380, 16384);
            Assert.InRange(p.VelocityY, -202, 202);
            Assert.InRange(p.HeadingRaw, 508, 515);
        });
    }

    [Theory]
    [InlineData(0x40u, 0)]
    [InlineData(0x440u, 512)]
    public void GeneratedEffectHeadingAddsParentOnlyWith400(uint flags, int heading)
    {
        RoomConstructionParticles model = Model([Effect() with { Flags = flags, GenerateIds = [11] }, Effect() with { EffectId = 11 }]);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        Assert.Equal(heading, Assert.Single(model.Particles).HeadingRaw);
    }

    [Fact]
    public void Type18MakesOnlyFourSlotsPerQuarterCountAtTheExactPoint()
    {
        EffectDef burst = Effect() with { GenerationType = 18, Flags = 0x40, ElementsPerTurn = 8,
            GenerateIds = [11, 11, 11, 11, 11], OuterOriginRange = 100 };
        RoomConstructionParticles model = Model([burst, Effect() with { EffectId = 11 }]);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        Assert.Equal(8, model.Particles.Count);
        Assert.All(model.Particles, p => Assert.Equal((10000, 12000, 14000), (p.XRaw, p.YRaw, p.HeightRaw)));
    }

    [Fact]
    public void Type6UsesAnInclusiveIdRangeAndExactOrigin()
    {
        RoomConstructionParticles model = Model([Effect() with { GenerationType = 6, GenerateIds = [20, 22], ElementsPerTurn = 100 }],
            [Element(), Element() with { EffectElementId = 21 }, Element() with { EffectElementId = 22 }]);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(new ushort[] { 20, 21, 22 }, model.Particles.Select(p => p.Definition.EffectElementId).Distinct().Order());
        Assert.All(model.Particles, p => Assert.Equal((10000, 12000, 14000), (p.XRaw, p.YRaw, p.HeightRaw)));
    }

    [Fact]
    public void Type3InitialBurstUsesTheMiddleHalfTileAndOwnVelocityKick()
    {
        RoomConstructionParticles model = Model([Effect() with { GenerationType = 3, ElementsPerTurn = 10,
            MinSpeedYz = 160, MaxSpeedYz = 160 }]);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(10, model.Particles.Count);
        Assert.All(model.Particles, p =>
        {
            Assert.InRange(p.XRaw, 11024, 13071);
            Assert.InRange(p.YRaw, 13024, 15071);
            Assert.Equal(18106, p.HeightRaw);
            Assert.Equal(160, p.VelocityZ);
        });
    }

    [Fact]
    public void ElementNextEffectIsRequestedEveryUpdate()
    {
        RoomConstructionParticles model = Model([Effect(), Effect() with { EffectId = 11, GenerateIds = [21] }],
            [Element() with { NextEffectId = 11 }, Element() with { EffectElementId = 21 }]);
        model.Request(Request());
        for (int step = 1; step <= 4; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        Assert.Equal(2, model.Particles.Count(p => p.Definition.EffectElementId == 21));
    }

    [Theory]
    [InlineData(TerrainFlags.Lava, 21)]
    [InlineData(TerrainFlags.Water, 22)]
    [InlineData((TerrainFlags)0, 23)]
    public void EffectFloorContactPreservesTheNativeSwappedLiquidFields(TerrainFlags terrain, int expected)
    {
        EffectDef falling = Effect() with { Flags = 1, MinHp = 10, MaxHp = 10, GenerateIds = [],
            MinSpeedYz = -16000, MaxSpeedYz = -16000,
            HitWaterEffectId = 11, HitLavaEffectId = 12, HitSolidEffectId = 13 };
        RoomConstructionParticles model = Model([falling, Effect() with { EffectId = 11, GenerateIds = [21] },
            Effect() with { EffectId = 12, GenerateIds = [22] }, Effect() with { EffectId = 13, GenerateIds = [23] }],
            [Element() with { EffectElementId = 21 }, Element() with { EffectElementId = 22 }, Element() with { EffectElementId = 23 }],
            terrain: _ => terrain);
        model.Request(Request() with { Position = Point(10000, 12000, 500) });
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        Assert.Equal(expected, Assert.Single(model.Particles).Definition.EffectElementId);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    public void WallContactRaisesHitSolidWithOrWithoutKillFlag(uint flags)
    {
        EffectDef source = Effect() with { Flags = flags, MinHp = 10, MaxHp = 10, GenerateIds = [],
            MinSpeedXy = 65536, MaxSpeedXy = 65536, HitSolidEffectId = 11 };
        RoomConstructionParticles model = Model([source, Effect() with { EffectId = 11 }], solid: tile => tile.X >= 3);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        Assert.Single(model.Particles);
        var lights = new List<EffectLightView>();
        model.CollectLights(lights);
        // A wall response never kills the emitter; with flag1 it stops at the previous point.
        model.AdvanceTo(new EffectTime(151));
        Assert.Single(model.Particles);
    }

    [Fact]
    public void ElementFloorContactChoosesWaterIdWithoutInspectingTerrain()
    {
        EffectElementDef falling = Element() with { Flags = 1, MinSpeedYz = -16000, MaxSpeedYz = -16000,
            HitWaterElementId = 21, HitLavaElementId = 22, HitSolidElementId = 23 };
        RoomConstructionParticles model = Model([Effect()], [falling, Element() with { EffectElementId = 21 },
            Element() with { EffectElementId = 22 }, Element() with { EffectElementId = 23 }]);
        model.Request(Request() with { Position = Point(10000, 12000, 500) });
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        Assert.Equal(21, Assert.Single(model.Particles).Definition.EffectElementId);
    }

    [Fact]
    public void Type6RequestsItsSecondaryEffectOnlyAtAgesDivisibleByThree()
    {
        RoomConstructionParticles model = Model([Effect() with { GenerationType = 6, GenerateIds = [20], ElementsPerTurn = 0,
            OuterOriginRange = 11, MinHp = 10, MaxHp = 10 }, Effect() with { EffectId = 11 }]);
        model.Request(Request());
        for (int step = 1; step <= 3; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        Assert.Empty(model.Particles);
        model.AdvanceTo(new EffectTime(201));
        Assert.Single(model.Particles);
        for (int step = 5; step <= 7; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        Assert.Equal(2, model.Particles.Count);
    }

    [Theory]
    [InlineData((byte)18)]
    [InlineData((byte)6)]
    public void GeneratedEffectsTakeTheGateAtTheirOwnPointAfterTheParentHasBeenAccepted(byte type)
    {
        // Type 18 emits one child at every update; type 6 only at ages divisible by three, so its
        // parent must live to age 6 (HP 6) to offer an allowed opportunity after the hidden age 3.
        EffectDef parent = Effect() with { GenerationType = type, Flags = 0x40, GenerateIds = [11],
            ElementsPerTurn = type == 18 ? (byte)4 : (byte)0, OuterOriginRange = 11,
            MinHp = type == 6 ? (byte)6 : (byte)5, MaxHp = type == 6 ? (byte)6 : (byte)5 };
        EffectDef child = Effect() with { EffectId = 11 };
        bool visible = true;
        var model = new RoomConstructionParticles(new GameDatabase([], [], [], new GlobalVariables(),
            effects: [parent, child], effectElements: [Element()]), 7, () => default,
            floorHeight: _ => default, effectVisible: _ => visible, cameraVisible: _ => visible);
        model.Request(Request());
        visible = false;
        for (int step = 1; step <= 4; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        // The parent was accepted while visible, yet every emission while hidden is refused at
        // the child's own point: type 18's four updates, type 6's age 3.
        Assert.Empty(model.Particles);
        visible = true;
        for (int step = 5; step <= (type == 18 ? 6 : 7); step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
        }

        // The parent's next genuine opportunity is allowed: type 18's age 5, its last at HP 5;
        // type 6's age 6. The child's own wave shows one update after its acceptance.
        Assert.NotEmpty(model.Particles);
    }

    [Fact]
    public void InheritedVelocityDoesNotIndexAnUnsupportedChildAllocation()
    {
        RoomConstructionParticles model = Model([Effect() with { Flags = 0x140, GenerateIds = [11] },
            Effect() with { EffectId = 11, GenerationType = 14 }]);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        Assert.Empty(model.Particles);
    }

    [Fact]
    public void AnInheritedOwnArtSpriteMovesWithItsEmitter()
    {
        EffectDef sprite = Effect() with { EffectId = 11, GenerationType = 0, ArtResource = Element().ArtResource,
            GenerateIds = [], MinHp = 10, MaxHp = 10 };
        RoomConstructionParticles model = Model([Effect() with { Flags = 0x140, GenerateIds = [11] }, sprite]);
        model.Request(Request() with { CarriedVelocity = Point(160, 0, 0) });
        model.AdvanceTo(new EffectTime(51));
        Assert.Equal(10000, Assert.Single(model.Particles).XRaw);
        model.AdvanceTo(new EffectTime(101));
        Assert.Equal(10010, Assert.Single(model.Particles).XRaw);
    }

    [Fact]
    public void ABlockingElementWallHitRemovesTheElementAndLeavesItsContactChild()
    {
        EffectElementDef moving = Element() with { Flags = 1, MinSpeedXy = 65536, MaxSpeedXy = 65536,
            HitSolidElementId = 21 };
        RoomConstructionParticles model = Model([Effect() with { DirectionalSpread = 1 }],
            [moving, Element() with { EffectElementId = 21 }], solid: tile => tile.X >= 3);
        model.Request(Request());
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        ConstructionParticle child = Assert.Single(model.Particles);
        Assert.Equal(21, child.Definition.EffectElementId);
        Assert.Equal(10000, child.XRaw);
    }

    [Fact]
    public void ContactChildrenKeepTheirGivenHeadingAndDoNotInheritLaunchVelocityAgain()
    {
        EffectElementDef falling = Element() with { MinSpeedYz = -16000, MaxSpeedYz = -16000, Flags = 1,
            HitWaterElementId = 21 };
        RoomConstructionParticles model = Model([Effect() with { Flags = 0x100 }], [falling, Element() with { EffectElementId = 21 }]);
        model.Request(Request() with { Position = Point(10000, 12000, 500), CarriedVelocity = Point(160, 0, 0) });
        model.AdvanceTo(new EffectTime(51));
        model.AdvanceTo(new EffectTime(101));
        ConstructionParticle child = Assert.Single(model.Particles);
        Assert.Equal((0, 0, 0), (child.VelocityX, child.VelocityY, child.VelocityZ));
        Assert.Equal(512, child.HeadingRaw);
    }

    [InstallFact]
    public void TheShippedInfernoCarpetUsesRandomnessThreeAndEightPasses()
    {
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        EffectDef carpet = database.Effects[106];
        Assert.Equal(3, carpet.GenerateRandomness);
        Assert.Equal(8, carpet.ElementsPerTurn);
        Assert.Equal(112, carpet.MinHp);
        // Isolate the carpet's wave gate from its initial Explosion/Fire Ring and death mist.
        var isolated = new GameDatabase([], [], [], new GlobalVariables(),
            effects: [carpet with { NextEffectId = 0, DeathEffectId = 0 }], effectElements: database.EffectElements.Values);
        var model = new RoomConstructionParticles(isolated, 7, () => default, floorHeight: _ => default);
        model.Request(Request() with { EffectId = new EffectId(106) });
        int waves = 0;
        var ids = carpet.GenerateIds.ToHashSet();
        for (int step = 1; step <= 112; step++)
        {
            model.AdvanceTo(new EffectTime(step * 50 + 1));
            if (model.Particles.Any(p => p.VisualUpdates == 0 && ids.Contains(p.Definition.EffectElementId)))
            {
                waves++;
            }
        }
        Assert.InRange(waves, 15, 45);
    }

    [InstallFact]
    public void SpecialGenerationRecordsHaveNoAuthoredRequestSourcesInTheGlobalDatabase()
    {
        GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        Assert.Equal(6, database.Effects[27].GenerationType);
        Assert.Equal(3, database.Effects[182].GenerationType);
        var sources = new List<string>();
        IEnumerable<object> records = database.Shots.Values.Cast<object>().Concat(database.Creatures.Values)
            .Concat(database.Rooms.Values).Concat(database.Objects.Values).Concat(database.Traps.Values)
            .Concat(database.Doors.Values).Concat(database.KeeperSpells.Values).Concat(database.Effects.Values)
            .Concat(database.EffectElements.Values);
        foreach (object record in records)
        {
            foreach (PropertyInfo property in record.GetType().GetProperties())
            {
                if (!property.Name.EndsWith("EffectId", StringComparison.Ordinal) || property.Name == "EffectId")
                {
                    continue;
                }

                object? value = property.GetValue(record);
                if (value is not ushort && value is not byte)
                {
                    continue;
                }

                int id = Convert.ToInt32(value);
                if (id is 27 or 182)
                {
                    sources.Add($"{record.GetType().Name} {record.GetType().GetProperty("Name")?.GetValue(record)} {property.Name} -> {id}");
                }
            }
        }

        foreach (EffectDef effect in database.Effects.Values)
        {
            if ((effect.Flags & 0x40) != 0 && effect.GenerateIds.Any(id => id is 27 or 182))
            {
                sources.Add($"Effect {effect.EffectId} {effect.Name}: generates {string.Join(",", effect.GenerateIds)}");
            }
        }

        Assert.Empty(sources);
    }

    private static ViewEffectRequest Request()
    {
        return new ViewEffectRequest(new EffectId(10), PlayerIds.FirstKeeper, Point(10000, 12000, 14000), new Dk2Angle(512));
    }

    private static FpPosition3 Point(int x, int y, int z)
    {
        return new FpPosition3(new Fp32(x), new Fp32(y), new Fp32(z));
    }

    private static readonly KwdArtResource EmptyArt = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0);
    private static EffectDef Effect()
    {
        return new EffectDef([])
        {
            Name = "effect",
            EffectId = 10,
            ArtResource = EmptyArt,
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
            GenerateIds = [20],
            GenerationType = 4,
            ElementsPerTurn = 1,
            MinHp = 1,
            MaxHp = 1,
        };
    }

    private static EffectElementDef Element()
    {
        return new EffectElementDef([])
        {
            Name = "element",
            EffectElementId = 20,
            ArtResource = new KwdArtResource("spark", 0, new byte[12], 2, 0, 0, 0),
            MinHp = 20,
            MaxHp = 20,
            MinScale = 4096,
            MaxScale = 4096,
        };
    }

    private static RoomConstructionParticles Model(EffectDef[] effects, EffectElementDef[]? elements = null,
            Func<TilePos, TerrainFlags>? terrain = null, Func<TilePos, bool>? solid = null)
    {
        return new RoomConstructionParticles(new GameDatabase([], [], [], new GlobalVariables(), effects: effects, effectElements: elements ?? [Element()]),
                7, () => default, floorHeight: _ => default, terrainFlags: terrain, solidTile: solid);
    }
}
