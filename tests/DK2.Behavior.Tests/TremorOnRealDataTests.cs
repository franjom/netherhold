// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class TremorOnRealDataTests
{
    [InstallFact]
    public void ShippedTremorHasTheResearchedDescriptorAndCarrierValues()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        KeeperSpellDef spell = db.KeeperSpellById(8)!;
        Assert.Equal("Tremor", spell.Name);
        Assert.Equal((30000, 0, 0), (spell.ManaCost, spell.ManaUpkeepPerSecond, spell.CooldownRaw));
        Assert.Equal(((byte)5, (byte)4), (spell.LocationSelector, spell.TargetSelector));
        Assert.Equal(0x14u, (uint)spell.Flags);
        Assert.Equal(((byte)24, 5, 3), spell.Shot(false));
        Assert.Equal(((byte)24, 7, 3), spell.Shot(true));
        ShotDef shot = db.Shots[spell.ShotTypeId];
        Assert.Equal((byte)27, shot.ProcessType);
        Assert.Equal(0x40u, shot.ShotProcessFlags);
        Assert.Equal(4u, shot.Flags);
        Assert.Equal(10, shot.Health);
        Assert.Equal(((byte)0, (byte)2), (shot.DamageType, shot.CollideType));
        Assert.Equal("Tremor Rocks", db.Effects[43].Name);
        Assert.Equal((ushort)43, db.Effects[43].EffectId);
    }

    /// <summary>The legacy fitted hold helpers, now diagnostic only: production runs actions 64 and 53 on the counted
    /// clock, which <see cref="KnockdownActionOnRealDataTests"/> pins. Neither set is a native capture.</summary>
    [InstallFact]
    public void LegacyRecoveryHoldHelpersKeepTheirFittedValuesAndFallbacks()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        foreach ((int id, int knockdownTicks, int getUpTicks) in new[]
        {
            (5, 5, 8), (7, 7, 11), (10, 5, 5), (12, 3, 13), (14, 3, 4), (29, 5, 4),
        })
        {
            CreatureDef creature = db.CreatureById((byte)id);
            Assert.Equal(knockdownTicks, AnimationTimingRules.KnockdownHoldTicks(creature));
            Assert.Equal(getUpTicks, AnimationTimingRules.GetUpHoldTicks(creature));
        }
        CreatureDef horny = db.CreatureById(27);
        Assert.Equal(1, AnimationTimingRules.KnockdownHoldTicks(horny));
        Assert.Equal(9, AnimationTimingRules.GetUpHoldTicks(horny));
    }
}
