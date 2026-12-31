// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Generic;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Combat;

namespace DK2.Presentation;

/// <summary>The bits of a creature's thing <c>+0x91</c> and <c>+0x92</c> its point trails read (<see cref="PointTrails"/>).</summary>
[Flags]
public enum TrailMarks
{
    None = 0,

    /// <summary><c>+0x91</c> bit <c>0x08</c>: the installed art slot is 5 or 6.</summary>
    Attack = 1,

    /// <summary><c>+0x91</c> bit <c>0x10</c>: the speed blur's countdown <c>+0x4DD</c> ran.</summary>
    SpeedBlur = 2,

    /// <summary>Any other bit that keeps the history going without drawing a ribbon.</summary>
    Kept = 4,
}

/// <summary>What the chooser <c>0x0048BE50</c> writes into those bits as it installs an art (0x0048C662-0x0048C701). The blur's
/// countdown is not kept by the simulation, so it is told from the state that is: a self-cast speed spell sets it to its
/// percent in turns (0x0046525E, 0x00515277), a shot's to its seconds taken as turns (0x004AE086); a slap's speed sets none.
/// A second shot landing while a speed effect runs starts it again in DK2, not here.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0048BE50.md")]
public sealed class CreatureTrailMarks
{
    private const int MeleeArtSlot = 5, CastArtSlot = 6, NormalPercent = 100;
    private const byte KeptCreatureType = 12;
    private readonly GameDatabase _database;
    private readonly List<(int Percent, int Seconds)> _speedShots = [];

    public CreatureTrailMarks(GameDatabase database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        foreach (CreatureSpellDef spell in database.CreatureSpells.Values)
        {
            if ((spell.Flags & PossessionRules.SpeedSpellFlag) == 0 && unchecked((int)spell.ShotData1) > NormalPercent
                && database.Shots.TryGetValue(spell.ShotTypeId, out ShotDef? shot) && shot.ProcessType == ShotRules.SpeedProcess)
            {
                _speedShots.Add((unchecked((int)spell.ShotData1), unchecked((int)spell.ShotData2)));
            }
        }
    }

    /// <summary>The marks an art installed now would get, <paramref name="melee"/> and <paramref name="cast"/> telling whether it
    /// is the creature's melee or its cast clip.</summary>
    public TrailMarks Of(CreatureState creature, CreatureDef definition, bool melee, bool cast, GameTick now)
    {
        if (creature is null || definition is null || CreatureDeathRules.IsCorpse(creature))
        {
            return TrailMarks.None;
        }

        TrailMarks marks = TrailMarks.None;
        if ((melee && IsAttackSlot(definition, MeleeArtSlot)) || (cast && IsAttackSlot(definition, CastArtSlot)))
        {
            marks |= TrailMarks.Attack;
        }

        if (Blurs(creature, definition, now))
        {
            marks |= TrailMarks.SpeedBlur;
        }

        if ((definition.Flags & (CreatureFlags.IsWorker | CreatureFlags.IsHorny)) != 0
            || creature.CreatureTypeId == KeptCreatureType || creature.BurningTicks != 0 || creature.GemCarrier)
        {
            marks |= TrailMarks.Kept;
        }

        return marks;
    }

    private static bool IsAttackSlot(CreatureDef definition, int slot)
    {
        return AnimationTimingRules.ResolveArtSlot(definition, slot) is MeleeArtSlot or CastArtSlot;
    }

    private bool Blurs(CreatureState creature, CreatureDef definition, GameTick now)
    {
        for (int slot = 0; slot < SpellRules.Slots; slot++)
        {
            long since = now.Value - creature.SpellStamps[slot];
            if (creature.SpellStamps[slot] != CreatureState.NeverUsed && since >= 0
                && SpellRules.SpellOf(_database, definition, slot) is CreatureSpellDef spell
                && (spell.Flags & PossessionRules.SpeedSpellFlag) != 0
                && unchecked((int)spell.ShotData1) > NormalPercent && since < unchecked((int)spell.ShotData1))
            {
                return true;
            }
        }

        if (creature.SpeedEffectTicks <= 0 || creature.SpeedPercent <= NormalPercent || FromSlap(creature, now))
        {
            return false;
        }

        foreach ((int percent, int seconds) in _speedShots)
        {
            int since = (seconds * SimulationTiming.OriginalTicksPerGameSecond) - creature.SpeedEffectTicks;
            if (percent == creature.SpeedPercent && since >= 0 && since < seconds)
            {
                return true;
            }
        }

        return false;
    }

    // The effect that runs began with the last slap: what is left of it and the turns since make up the slap's length.
    private static bool FromSlap(CreatureState creature, GameTick now)
    {
        long length = creature.SpeedEffectTicks + (now.Value - creature.LastSlapTick);
        return creature.LastSlapTick != 0
            && Math.Abs(length - (SlapRules.SpeedSeconds * SimulationTiming.OriginalTicksPerGameSecond)) <= 1;
    }
}
