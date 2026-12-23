// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation;

/// <summary>Health and hunger; every number below is the shipped data's. Own-land regeneration is
/// a no-op for 44 of the 46 creatures: only the Imp (67 a second) and King Reginald (400) carry a
/// rate. Going unfed costs no health — the price is anger (<c>angerNoFood</c>, 100 for a Goblin)
/// and no balance variable turns hunger into damage.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-needs.md")]
public static class CreatureHealthRules
{
    /// <summary>The 32767 that means "never" in the creature record — a saturated 16-bit value in a
    /// wider field, set <b>per need</b> not per creature: eight never get hungry, six never sleep,
    /// and neither set contains the other (the Vampire sleeps but never eats, the Dwarf eats but
    /// never sleeps), which rules out one "undead" flag. <c>CreatureNeedsOnRealDataTests</c> names both sets.</summary>
    public const int Never = short.MaxValue;

    /// <summary>Maximum health: the record's <c>Hp</c> scaled by the creature's level
    /// (<see cref="CreatureLevelRules"/>), which is why it takes the state and the database. There
    /// is deliberately no level-free overload — one would cap a level-10 Goblin at 1500, not 9000.</summary>
    public static int MaxHealth(
        GameDatabase database, CreatureDef creature, CreatureState state)
    {
        return CreatureLevelRules.MaxHealth(database, creature, state.Level);
    }

    /// <summary>A health change as <c>Thing_ModifyHealth</c> (<c>0x004B2CE0</c>) makes it: the delta is added with
    /// no lower clamp (<c>0x004B2EEC..0x004B2F03</c>), so a blow's overkill stays and a heal lifts it from there.
    /// A positive delta is capped at the level maximum (<c>0x004B2D79..0x004B2DE1</c>). Damage that leaves health at or below zero
    /// books the collapse (<see cref="CreatureState.CollapseDue"/>; DK2 collapses inside the call, <c>0x004B2FB5</c>,
    /// for a heal too). A dying or dead creature keeps the zero floor and books nothing. Returns what landed, counted from zero. The <paramref name="source"/> is stamped first,
    /// for any delta (ADR-0764, ADR-0765).</summary>
    public static int Apply(
        GameDatabase database, CreatureDef creature, CreatureState state, int delta, byte source)
    {
        state.HealthSourcePlayerId = source;
        int before = state.Health;
        if (delta < 0)
        {
            NotifyPossessionDamage(creature, state);
        }

        int max = MaxHealth(database, creature, state);
        bool floor = CreatureDeathRules.IsDying(state) || CreatureDeathRules.IsCorpse(state);
        state.Health = Math.Min(before + delta, max);
        if (floor && state.Health < 0)
        {
            state.Health = 0;
        }

        if (!floor && delta < 0 && state.Health <= 0)
        {
            state.CollapseDue = true;
        }

        return Math.Max(state.Health, 0) - Math.Max(before, 0);
    }

    /// <summary>A health change <c>0x004B2CE0</c> refuses: it stamps the source (<c>0x004B2CF3</c>) and
    /// returns health unchanged, as for a dying creature in mode 0 (<c>0x004B2DE7</c>). Returns what landed: nothing.</summary>
    public static int Refuse(CreatureState state, byte source)
    {
        state.HealthSourcePlayerId = source;
        return 0;
    }

    internal static void NotifyPossessionDamage(CreatureDef definition, CreatureState state)
    {
        if ((definition.Flags & (CreatureFlags.IsHorny | CreatureFlags.OnlyAttackableByHorny)) != 0
            || CreatureDeathRules.IsDying(state) || state.CarriedByCreatureId >= 0 || state.InHand)
        {
            return;
        }

        state.NotifyPossessionColour(PossessionColourEvent.Damaged);
    }

    /// <summary>Whether this creature is at or below <c>CreatureCriticalHealthPercentageOfMax</c>
    /// (20 %) of its maximum. No simulation reader, and no reader found in DK2 either: a raw scan of
    /// every initialised block for the variable's cached global finds one reference, the loader
    /// writing it (ADR-0085). Kept because the variable is shipped and named.</summary>
    public static bool IsCriticallyHurt(
        GameDatabase database, CreatureDef creature, CreatureState state)
    {
        return state.Health * 100
            <= MaxHealth(database, creature, state)
               * database[VariableTypeId.CreatureCriticalHealthPercentageOfMax];
    }

    /// <summary>Whether this creature is hurt enough that DK2 sends it to bed —
    /// <c>CreatureSleepsWhenBelowPercentHealth</c>, 50. Puts a bedless creature to sleep untired (state 80, <c>0x0046F785</c>);
    /// with a bed it also needs tiredness (ADR-0543). Read by <see cref="Systems.CreatureSleepSystem"/>.</summary>
    public static bool ShouldSleepFromWounds(
        GameDatabase database, CreatureDef creature, CreatureState state)
    {
        return state.Health * 100
            < MaxHealth(database, creature, state)
              * database[VariableTypeId.CreatureSleepsWhenBelowPercentHealth];
    }

    /// <summary>The creature update's own-land regeneration (<c>0x00488A73..0x00488C32</c>), every turn:
    /// on a tile its owner holds (<c>[tile+8] &amp; 0xFFF</c> == <c>+0x28</c>), the record's per-second value
    /// over the turn rate (the loader's <c>def+0x6A6</c>, Imp 67 to 16), level-scaled, negatives to 0 and
    /// capped at <c>0xFFFE</c>, then cut so health stops at the level's maximum. Skipped only for a dying
    /// creature (<c>+0x3E6</c> bit 21, <c>0x0048B839</c>; ADR-0764): ours reads the bit as the dying state or a
    /// pending collapse DK2's damage call would have made (<see cref="CreatureDeathRules.HasDyingState"/>). An
    /// Imp or a possessed creature below 1 health is healed until the removal walk. A hero player's creature on
    /// Hero Lair terrain takes the terrain's word negated instead (<c>0x00488A8F..0x00488AB3</c>), unscaled and
    /// under the same cap, and <see cref="TerrainHealthPerTurn"/> as well later in the update (Q766). Not built:
    /// the record's heal effect (def <c>+0x774</c>, <c>0x00488BF2</c>).</summary>
    public static int OwnLandRegenPerTurn(
        WorldState world, GameDatabase database, CreatureDef creature, CreatureState state)
    {
        int perTurn = creature.OwnLandHealthIncreasePerSecond / SimulationTiming.OriginalTicksPerGameSecond;
        bool hero = state.OwnerPlayerId == PlayerIds.Good;
        if ((perTurn == 0 && !hero) || CreatureDeathRules.IsCorpse(state)
            || CreatureDeathRules.HasDyingBit(world, database, creature, state))
        {
            return 0;
        }

        TilePos at = state.Tile;
        if (!world.Contains(at))
        {
            return 0;
        }

        ref readonly TileState tile = ref world.Tile(at.X, at.Y);
        int amount;
        if (hero && tile.TerrainId == HeroLairRules.HeroLairTerrainId)
        {
            amount = -database.TerrainById(tile.TerrainId).Damage;
        }
        else if (tile.OwnerPlayerId == state.OwnerPlayerId)
        {
            amount = Math.Min(Math.Max(CreatureLevelRules.Scale(perTurn,
                CreatureLevelRules.Percent(database, CreatureStatId.OwnLandHealthIncreasePerSecond, state.Level)), 0), 0xFFFE);
        }
        else
        {
            return 0;
        }

        if (amount == 0)
        {
            return 0;
        }

        int max = CreatureLevelRules.MaxHealth(database, creature, state.Level);
        return state.Health + amount > max ? max - state.Health : amount;
    }

    /// <summary>The health one turn on <paramref name="terrain"/> gives this creature (<c>0x0048A674..0x0048A789</c>,
    /// Q118): <c>TerrainDef.Damage</c>, a <b>signed delta and not damage</b>, unscaled and negated so positive
    /// heals. Three of 41 terrains carry one: Water +100, Lava +100, Hero Lair −67. A flyer takes nothing, a
    /// creature that can cross the hazard (<see cref="CreatureFlags.CanWalkOnWater"/>, 44 of 46, not either
    /// Vampire; <see cref="CreatureFlags.CanWalkOnLava"/>, seven) pays nothing (CONFIRMED, owner), and one
    /// above the floor (<c>+0x22</c> over <c>+0x26</c>) takes half, toward zero.</summary>
    /// <remarks>DK2's physical pass (<c>0x004B2030</c>) has no possession gate, so it drops a possessed creature
    /// to a liquid's lower floor before this block. Ours leaves a possessed creature out of that pass
    /// (<see cref="CreaturePhysicsRules.OwnsHeight"/>) and never puts it below the ordinary floor
    /// (<see cref="PossessionRules.Move"/>); judging it against the ordinary floor stands in for the drop.</remarks>
    public static int TerrainHealthPerTurn(
        WorldState world, GameDatabase database, CreatureDef creature, CreatureState state, TerrainDef terrain)
    {
        if (terrain.Damage == 0
            || (terrain.IsLava && (creature.Flags & CreatureFlags.CanWalkOnLava) != 0)
            || (terrain.IsWater && (creature.Flags & CreatureFlags.CanWalkOnWater) != 0)
            || WaterSpeedRules.IsFlying(creature, state))
        {
            return 0;
        }

        int floor = FloorHeightRules.RelativeAt(world, database, state.PosX, state.PosY);
        if (state.Possessed)
        {
            floor = Math.Max(floor, 0);
        }

        return state.PosZ > floor ? -(terrain.Damage / 2) : -terrain.Damage;
    }

    /// <summary>A creature update's own health change, the terrain's or the regeneration's, through the health
    /// routine's mode-0 gates (<c>0x004B2CE0</c>):
    /// the source is stamped before every refusal; a dying or dragged creature is refused both ways; damage
    /// takes <see cref="StatusEffectRules.Hurt"/>'s own refusals and multiplier; healing is refused for an
    /// <c>OnlyAttackableByHorny</c> definition only, not in the hand. The invulnerable word is not asked.
    /// Returns what landed.</summary>
    public static int ApplyOrdinary(
        WorldState world, GameDatabase database, CreatureDef creature, CreatureState state, int delta, byte source)
    {
        if (CreatureDeathRules.HasDyingBit(world, database, creature, state) || state.CarriedByCreatureId >= 0)
        {
            return Refuse(state, source);
        }

        if (delta < 0)
        {
            return StatusEffectRules.Hurt(world, database, creature, state, -delta, source);
        }

        return (creature.Flags & CreatureFlags.OnlyAttackableByHorny) != 0
            ? Refuse(state, source)
            : Apply(database, creature, state, delta, source);
    }

    /// <summary>The sleeping adapter's health per second, gated on the creature's own bed.
    /// DK2's shared category effect also heals awake creatures; Sulking mirrors it separately in
    /// <see cref="SulkRules.UpdateCategory"/>. Other lair categories retain this narrower adapter
    /// (creature-anger.md, Q123). CONFIRMED by the owner (Q101, 2026-09-04): a wounded creature heals in
    /// the lair only asleep in its own bed. Q103's stopwatch corroborates the rate; that a Goblin's 9-second
    /// <c>TimeSleep</c> at 100 a second is worth 900 of its 1500 health is our arithmetic. That awake idle
    /// is in no lair-hook category, and so fits the shared category reading, is inferred.</summary>
    public static int LairHealPerSecond(
        WorldState world, GameDatabase database, CreatureState state)
    {
        return LairRules.AsleepInOwnBed(world, database, state)
            ? database[VariableTypeId.ModifyHealthOfCreatureInLairPerSecond]
            : 0;
    }

    /// <summary>Whether this creature ever gets hungry — false for the eight at
    /// <see cref="Never"/>. Tested on <c>HungerFill</c> rather than the 32767 sentinel: a creature
    /// needing zero chickens can never be hungry, and the two encodings agree on all 46 (<c>CreatureNeedsOnRealDataTests</c> checks that).</summary>
    public static bool CanGetHungry(CreatureDef creature)
    {
        return creature.HungerFill > 0;
    }

    /// <summary>One chicken eaten in a hatchery: pays off one of the <c>HungerNeed</c>, restarts
    /// the hunger clock and restores <c>HpFromChicken</c>, capped at the level-scaled maximum. The
    /// clamp is load-bearing, not defensive: <c>HpFromChicken</c> is 0 for the Firefly even though
    /// it eats two, and 250 for Jack, whose whole maximum is 240.</summary>
    public static void Eat(GameDatabase database, CreatureDef creature, CreatureState state, long now)
    {
        if (!EatingRules.StillOwesFood(state))
        {
            return;
        }

        EatingRules.Eat(database, creature, state, now);
    }
}
