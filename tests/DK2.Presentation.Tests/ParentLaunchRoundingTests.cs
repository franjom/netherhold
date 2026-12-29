// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>The parent launch quotient of 0x004347E0 (0x0043497B-0x004349AA): DK2 multiplies the
/// launch speed by the signed Q16 trig-table entry and floors the quotient toward minus infinity,
/// then negates the vertical component only after that flooring (Q2115). The X component takes the
/// sin table and the Y the cos table (the sin table a quarter turn on). The fixtures pin every draw
/// range, so the launch components are pure functions of the request heading and the fixed speed;
/// the parent inherits its launch velocity into one zero-speed element, which is the public
/// observation.</summary>
public class ParentLaunchRoundingTests
{
    [Fact]
    public void SignedParentLaunchQuotientsFloorTowardMinusInfinity()
    {
        // Heading 1280 (225 degrees): the native Q16 tables hold sin[1280] = cos[1280] = -46340, so at
        // speed 3 both quotients are 3 * -46340 / 65536 = -2.121, a negative fraction. The parent floors
        // to -3 (away from zero) and negates the vertical one only after that flooring.
        ConstructionParticle child = Launch(Model(seed: 7, speed: 3), heading: 1280);
        Assert.Equal(-3, child.VelocityX); // floor(-2.121); truncation would give -2
        Assert.Equal(3, child.VelocityY); // -floor(-2.121) = 3; truncation would give 2
    }

    [Fact]
    public void AnAxisAlignedParentLaunchesExactlyOnTheTable()
    {
        // Heading 0: sin[0] = 0 and cos[0] = 65536, so at speed 3 the components are 0 and
        // -floor(3 * 65536 / 65536) = -3, exact on the axis (floor and truncation agree there).
        ConstructionParticle child = Launch(Model(seed: 7, speed: 3), heading: 0);
        Assert.Equal(0, child.VelocityX);
        Assert.Equal(-3, child.VelocityY);
    }

    [Fact]
    public void AZeroSpeedParentLaunchesStill()
    {
        ConstructionParticle child = Launch(Model(seed: 7, speed: 0), heading: 1280);
        Assert.Equal((0, 0, 0), (child.VelocityX, child.VelocityY, child.VelocityZ));
    }

    /// <summary>Requests the parent at the given heading and advances one update; the generated
    /// element carries the parent's launch velocity.</summary>
    private static ConstructionParticle Launch(RoomConstructionParticles model, ushort heading)
    {
        model.Request(new ViewEffectRequest(new EffectId(17), PlayerIds.FirstKeeper,
            new FpPosition3(new Fp32(10240), new Fp32(14336), new Fp32(0)), new Dk2Angle(heading)));
        model.AdvanceTo(new EffectTime(51));
        return model.Particles.Single(p => p.Definition.EffectElementId == 1);
    }

    private static RoomConstructionParticles Model(uint seed, int speed)
    {
        return new RoomConstructionParticles(Database(speed), seed, () => new EffectTime(0));
    }

    /// <summary>A moving type-4 parent (17) that inherits its launch velocity (flag 0x100) into one
    /// zero-speed element; the element's own launch is zero and no velocity is carried, so its
    /// velocity is the parent's launch velocity exactly. AirFriction and Mass are zero so the parent's
    /// velocity is unscaled by the time it is inherited.</summary>
    private static GameDatabase Database(int speed)
    {
        var effect = new EffectDef([])
        {
            EffectId = 17, Name = "parent-launch",
            ArtResource = new KwdArtResource("", 0, new byte[12], 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0),
            GenerationType = 4, Flags = 0x100, ElementsPerTurn = 1,
            GenerateIds = [1], GenerateRandomness = 0,
            MinHp = 1, MaxHp = 1,
            MinSpeedXy = speed, MaxSpeedXy = speed,
            MinSpeedYz = 0, MaxSpeedYz = 0,
            AirFriction = 0, Mass = 0,
            InnerOriginRange = 0, OuterOriginRange = 0,
        };
        var element = new EffectElementDef([])
        {
            Name = "element", EffectElementId = 1,
            ArtResource = new KwdArtResource("sprite", 0, new byte[12], 3, 0, 0, 0),
            MinHp = 1, MaxHp = 1,
            MinScale = 1024, MaxScale = 1024,
            MinSpeedXy = 0, MaxSpeedXy = 0,
            MinSpeedYz = 0, MaxSpeedYz = 0,
        };
        return new GameDatabase([], [], [], new GlobalVariables(), effects: [effect],
            effectElements: [element]);
    }
}
