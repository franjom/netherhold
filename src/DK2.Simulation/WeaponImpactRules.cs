// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The impact lookup the melee swing runs on each class arm (<c>Attack_LookupImpactPair</c>, <c>0x004998A0</c>, called
/// with the attacker as <c>this</c> at <c>0x00499072</c>, <c>0x00499168</c>, <c>0x00499194</c>, <c>0x004991C0</c> and the possessed act's
/// <c>0x00514C8B</c>): the attacker's attack type picks one of four records of the table at <c>0x0069DA38</c>, none
/// asks nothing. With a record it asks effect <c>0xED</c> for any surface byte, the surface's pair effect (<c>0x139</c>, blade and scythe on
/// surfaces 4 and 5) and, for surface 1 to 7 only, the pair's sound in the record's weapon category with the attacker's handle at its position
/// (<c>0x00499A15</c>), all before the blow-of-zero test. The effects are untied, head with the attacker (<c>+0xF4</c>), are owned by its keeper and
/// stand at the attacker's mesh point 0 as last drawn, else the target's position (<c>0x00498F08</c>). Docs: sound-effects-combat.md section 5.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/sound-effects-combat.md#5-the-swing-death-and-corpses")]
public static class WeaponImpactRules
{
    /// <summary>The record's category: type 1 <c>WEAPON_METAL</c>, 2 <c>WEAPON_WOOD</c>, 3 <c>WEAPON_FLESH</c>, <c>0xF</c> <c>WEAPON_SCYTHE</c>.</summary>
    public static string? CategoryOf(AttackType type)
    {
        return type switch
        {
            AttackType.MeleeBlade => "WEAPON_METAL",
            AttackType.MeleeBlunt => "WEAPON_WOOD",
            AttackType.MeleeBody => "WEAPON_FLESH",
            AttackType.MeleeScythe => "WEAPON_SCYTHE",
            _ => null,
        };
    }

    /// <summary>The sound of surface 1 to 7 in every record: <c>0x114</c>, <c>0x1BC</c>, <c>0x113</c>, <c>0x1BB</c>, <c>0x112</c>, <c>0x112</c>, <c>0x1BD</c>. The
    /// jump table <c>0x00499A24</c> sends surface 6 to the pair at record <c>+0x21</c> and surface 7 to the one at <c>+0x1D</c>.</summary>
    private static readonly ushort[] BySurface = [0x114, 0x1BC, 0x113, 0x1BB, 0x112, 0x112, 0x1BD];

    /// <summary>The impact on a creature (<c>0x00499072</c>, definition <c>+0x685</c>).</summary>
    public static void OnCreature(SimulationContext context, string system, CreatureState attacker, CreatureDef mine, CreatureState target)
    {
        if (ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            return;
        }

        Request(context, system, attacker, mine.MeleeAttackType, context.Database.CreatureById(target.CreatureTypeId).ImpactKind,
            new FpPosition3(new Fp32(target.PosX), new Fp32(target.PosY), new Fp32(target.PosZ + FloorHeightRules.Ordinary)));
    }

    /// <summary>The impact on a door (<c>0x00499168</c>, definition <c>+0xB3</c>).</summary>
    public static void OnDoor(SimulationContext context, string system, CreatureState attacker, CreatureDef mine, DoorState door)
    {
        if (ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            return;
        }

        Request(context, system, attacker, mine.MeleeAttackType, context.Database.Doors.TryGetValue(door.DoorId, out DoorDef? def) ? def.ImpactKind : (byte)0,
            ThingSoundRules.AtTile(context, door.X, door.Y));
    }

    /// <summary>The impact on a trap (<c>0x00499194</c>, definition <c>+0xBF</c>).</summary>
    public static void OnTrap(SimulationContext context, string system, CreatureState attacker, CreatureDef mine, TrapState trap)
    {
        if (ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            return;
        }

        Request(context, system, attacker, mine.MeleeAttackType, context.Database.Traps.TryGetValue(trap.TrapId, out TrapDef? def) ? def.ImpactKind : (byte)0,
            ThingSoundRules.AtTile(context, trap.X, trap.Y));
    }

    /// <summary>The impact on an object (<c>0x004991C0</c>, definition <c>+0x11C</c>); also the possessed act's (<c>0x00514C8B</c>).</summary>
    public static void OnObject(SimulationContext context, string system, CreatureState attacker, CreatureDef mine, ObjectState target)
    {
        if (ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            return;
        }

        Request(context, system, attacker, mine.MeleeAttackType, context.Database.ObjectById(target.ObjectTypeId)?.ImpactKind ?? (byte)0,
            ThingSoundRules.PointOf(context, target));
    }

    /// <summary>The impact on an Arch Pillar (<c>0x004991C0</c>: the Heart's pillar is an object of type 94 to the swing).</summary>
    public static void OnPillar(SimulationContext context, string system, CreatureState attacker, CreatureDef mine, HeartPillarTarget pillar)
    {
        if (ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            return;
        }

        Request(context, system, attacker, mine.MeleeAttackType, context.Database.ObjectById(HeartPillarRules.ArchPillarObjectId)?.ImpactKind ?? (byte)0,
            new FpPosition3(pillar.X, pillar.Y, new Fp32(FloorHeightRules.At(context.World, context.Database, pillar.X.Raw, pillar.Y.Raw))));
    }

    /// <summary>Effect 0xED, asked once a record is found, for any surface byte (<c>0x004999B5</c>).</summary>
    public const ushort StrikeEffect = 0xED;

    /// <summary>The pair effect of a surface (<c>0x004999E1</c>): <c>0x139</c> on surfaces 4 and 5 of the blade and scythe records (record
    /// <c>+0x17</c> and <c>+0x1B</c>), 0 for every other pair in the table.</summary>
    public static ushort PairEffect(AttackType type, byte surface)
    {
        return (type is AttackType.MeleeBlade or AttackType.MeleeScythe) && (surface is 4 or 5) ? (ushort)0x139 : (ushort)0;
    }

    private static void Request(SimulationContext context, string system, CreatureState attacker, AttackType type, byte surface,
        FpPosition3 target)
    {
        if (ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            return;
        }

        if (CategoryOf(type) is not { } category)
        {
            return;
        }

        AskEffect(context, system, attacker, StrikeEffect, target);
        ushort pair = PairEffect(type, surface);
        if (pair != 0)
        {
            AskEffect(context, system, attacker, pair, target);
        }

        if (surface is < 1 or > 7)
        {
            return;
        }

        ThingSoundRules.Request(context, system, SoundSourceId.Of(new CreatureId(attacker.Id)), category,
            (ThingSoundEvent)BySurface[surface - 1],
            new FpPosition3(new Fp32(attacker.PosX), new Fp32(attacker.PosY), new Fp32(attacker.PosZ + FloorHeightRules.Ordinary)));
    }

    private static void AskEffect(SimulationContext context, string system, CreatureState attacker, ushort effect, FpPosition3 target)
    {
        context.RequestEffect(system, new ViewEffectRequest(new EffectId(effect), attacker.OwnerPlayerId, target,
            new Dk2Angle((ushort)attacker.Heading))
        {
            Placement = EffectPlacement.OnCreature(attacker.Id, EffectPlacement.StrikePoint),
        });
    }
}
