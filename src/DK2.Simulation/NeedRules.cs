// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Whether a need may take a creature away from what it is doing: DK2's needs routine
/// <c>0x00477C20</c>, which the dispatcher runs for every non-worker every turn before the
/// state's handler (ADR-0198, <c>creature-needs-routine.md</c>).</summary>
/// <remarks>The routine does nothing for a state of group 7, the needs' own. Otherwise each
/// need asks the transition rule's entry-mask half about its own category, Eating (8),
/// Sleeping (9) or Payday (20), against the creature's category, read through a walk to the
/// state it resumes. All three masks are <c>0x800A3C3B</c>: idle, the job categories,
/// Sulking, the Casino, Spectating and category 0 are admitted; the Lair, Prison, Torture,
/// the Combat Pit and combat are not. So a hungry researcher breaks off to eat, and a
/// creature on a torture device does not.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-needs-routine.md")]
public static class NeedRules
{
    /// <summary>The needs' own state group: the routine returns at once for it.</summary>
    public const byte NeedGroup = 7;

    /// <summary>The group the busy test <c>0x00477B40</c> refuses every attempt from: captives,
    /// the devices, leaving, the pit fighter.</summary>
    public const byte BusyGroup = 1;

    /// <summary>Whether <paramref name="need"/> may take this creature from its state: the entry-mask half of the
    /// transition rule against the state's category, or through a walk the resumed state's. A group-7 state admits
    /// none (<c>0x00477C5F</c>). The mask has no word on group 1, which <see cref="IsBusy"/> refuses.</summary>
    public static bool Admits(CreatureState creature, CreatureStateCategory need)
    {
        if (InNeedGroup(creature))
        {
            return false;
        }

        CreatureStateCategory from = ResolvedCategory(creature);

        // Hunger and sleep also refuse their own category (`!= 8`, `!= 9`); pay has no such
        // test, and only the group-7 skip keeps it from asking a creature already at it.
        if (from == need)
        {
            return need == CreatureStateCategory.Payday;
        }

        return CreatureStateCategoryTable.Get(need).AdmitsFrom(CreatureStateCategoryTable.Get(from));
    }

    /// <summary>Turns between two tries of one need: hunger's <c>+0x50</c>, sleep's <c>+0x5C</c>
    /// and pay's <c>+0x60</c> are stamped four turns on.</summary>
    public const int RetryTurns = 4;

    /// <summary>The constructor's stamp for <c>+0x48</c>, <c>+0x50</c>, <c>+0x54</c>, <c>+0x5C</c> and
    /// <c>+0x60</c> (<c>0x00476B40</c>): the turn rounded down to 8, ORed with the low three bits of the
    /// thing id (creature <c>+4</c>, ours' native tag), so creatures spawned together fall due across
    /// eight turns (Q102).
    /// The rounding is on DK2's turn, our tick + 1 (ADR-0119); the stamp comes back as our tick.</summary>
    public static long SpawnStamp(long tick, int thingTag)
    {
        return (((tick + 1) & ~7L) | (uint)(thingTag & 7)) - 1;
    }

    /// <summary>How long a creature dropped on a room is left alone: five seconds of
    /// <c>LastDroppedCounter</c> (<c>+0x46D</c>, <c>5 ×</c> variable 19 turns).</summary>
    public const int DroppedOnARoomGraceTicks = 5 * SimulationTiming.OriginalTicksPerGameSecond;

    /// <summary>The busy test <c>0x00477B40</c> (through <c>0x0048F380</c>), which refuses every attempt of the needs
    /// routine and every lair attempt: a group-1 state, a keeper binding (<c>+0x3CB</c>) or a Combat Pit fighter,
    /// combat, a follower of the possessed creature (<c>+0x482</c>), a stunned state, a Call To Arms
    /// (<c>0x004888C0</c>), a rebel, a leaver, five seconds after a drop on a room (<c>+0x3E6</c> bit 26) and a
    /// jackpot winner inside its deadline (<c>+0x3F2</c>).</summary>
    /// <remarks>Not built: the speed timer <c>+0x45B</c> (Q1783). A rebel that counts down is ours' stand-in for
    /// state 271 with RebelActive set.</remarks>
    public static bool IsBusy(WorldState world, CreatureState creature, long now)
    {
        return (CreatureStateMachine.HasState(creature)
                && (CreatureStateTable.Get(creature.Dk2StateId).Group == BusyGroup
                    || ResolvedCategory(creature) == CreatureStateCategory.Combat))
            || PrisonRules.HasKeeperBinding(creature)
            || creature.CombatPitFighter
            || creature.FollowLeaderId != 0
            || Combat.StatusEffectRules.IsStunned(creature)
            || CallToArmsRules.IsUnderCallToArms(world, creature)
            || IsRebel(creature)
            || creature.LeavingDungeon   // 0x00477BDF
            || (creature.DroppedOnARoom && now - creature.PickupTick < DroppedOnARoomGraceTicks)
            || creature.JackpotDeadlineTicks != 0;
    }

    /// <summary>RebelActive (<c>+0x3E6</c> bit 3), which a rebel keeps through state 271's countdown; ours counts down
    /// in the idle states, whose 89 clears the flag.</summary>
    public static bool IsRebel(CreatureState creature)
    {
        return creature.RebelActive || RebellionRules.IsDefecting(creature);
    }

    /// <summary>The health a tired creature that is not asleep loses a second:
    /// <c>CannotSleepModifyCreatureHealthPerSecond</c> ÷ variable 19 a turn (a truncating
    /// <c>IDIV</c>, <c>0x00477E74</c>), so four times that a second. Zero in every shipped level.</summary>
    /// <remarks>DK2 takes it inside the needs routine: keepers' non-workers only, not in a
    /// group-7 state, while the sleep latch <c>+0x58</c> is set and the category through a
    /// walk is not Sleeping. Ours reads the latch as <see cref="IsTired"/>, wounds aside.</remarks>
    public static int CannotSleepHealthPerSecond(
        GameDatabase database, CreatureDef definition, CreatureState creature)
    {
        if (!IsAsked(definition, creature) || !IsTired(definition, creature))
        {
            return 0;
        }

        if (CreatureStateMachine.HasState(creature)
            && (CreatureStateTable.Get(creature.Dk2StateId).Group == NeedGroup
                || ResolvedCategory(creature) == CreatureStateCategory.Sleeping))
        {
            return 0;
        }

        int perTurn = database[VariableTypeId.CannotSleepModifyCreatureHealthPerSecond]
                      / SimulationTiming.OriginalTicksPerGameSecond;
        return perTurn * SimulationTiming.OriginalTicksPerGameSecond;
    }

    /// <summary>Whether the needs routine runs for this creature at all: the dispatcher skips
    /// workers (definition flag bit 0) and the hero and neutral players' creatures.</summary>
    public static bool IsAsked(CreatureDef definition, CreatureState creature)
    {
        return (definition.Flags & CreatureFlags.IsWorker) == 0 && RunsNeeds(creature);
    }

    /// <summary>The dispatcher's owner test (<c>0x00476FC0</c>): the hero player's creatures
    /// (<c>[0x006F254C]</c>) skip the need-anger routine, the needs routine and the mood choosers
    /// outright, and the neutral player's (<c>[0x006F2548]</c>) run <c>0x004790A0</c> instead
    /// (<c>NeutralAdoptionSystem</c>, Q705); only a keeper's creatures are asked (Q599, ADR-0485).</summary>
    public static bool RunsNeeds(CreatureState creature)
    {
        return PlayerIds.IsKeeper(creature.OwnerPlayerId);
    }

    /// <summary>The persistent native sleep latch, independent of the current clock flag.</summary>
    public static bool IsTired(CreatureDef definition, CreatureState creature)
    {
        return definition.TimeSleep != 0 && creature.SleepDebtTicks > 0;
    }

    /// <summary>Loads one period of sleep debt when LastSleptTime is overdue; busy creatures still update.</summary>
    public static void UpdateSleepClock(CreatureDef definition, CreatureState creature, GameTick now)
    {
        if (!IsAsked(definition, creature) || definition.TimeSleep == 0
            || definition.TimeAwake >= CreatureHealthRules.Never || !TirednessClockRuns(creature))
        {
            return;
        }

        if (now.Value - creature.LastSleptTick.Value < SimulationTiming.TicksFromSeconds(definition.TimeAwake))
        {
            return;
        }

        creature.LastSleptTick = now;
        creature.SleepDebtTicks = SimulationTiming.TicksFromSeconds(definition.TimeSleep);
    }

    /// <summary>The category DK2 judges a creature by: its state's, or through a walk the state
    /// the walk resumes (<c>+0xDF</c>).</summary>
    public static CreatureStateCategory ResolvedCategory(CreatureState creature)
    {
        return CreatureStateTable.Get(ResolvedStateId(creature)).Category;
    }

    /// <summary>The state behind <see cref="ResolvedCategory"/>: the current one, or through a
    /// walk the one it resumes (<c>0x00478050</c> reads <c>+0xDF</c> when the category is 2).</summary>
    public static int ResolvedStateId(CreatureState creature)
    {
        ref readonly CreatureStateDef current = ref CreatureStateTable.Get(creature.Dk2StateId);
        return current.IsUtility ? creature.UtilityNewState : creature.Dk2StateId;
    }

    /// <summary>Whether the overdue hunger update runs: outside group 7 and states flagged
    /// <see cref="CreatureStateFlags.SuppressHungerClock"/>, the Casino's. The clock's time
    /// still passes, so a helping overdue on leaving lands at once.</summary>
    public static bool HungerClockRuns(CreatureState creature)
    {
        return !InNeedGroup(creature) && !Flagged(creature, CreatureStateFlags.SuppressHungerClock);
    }

    /// <summary>Whether overdue sleep debt may reload: outside group 7 and states flagged
    /// <see cref="CreatureStateFlags.SuppressTirednessClock"/>, the Casino's.</summary>
    public static bool TirednessClockRuns(CreatureState creature)
    {
        return !InNeedGroup(creature) && !Flagged(creature, CreatureStateFlags.SuppressTirednessClock);
    }

    /// <summary>State-flag bit 1 gates the need-anger routine and the angry/unhappy dispatcher
    /// prelude (0x00478D0C, 0x00477169); the happy idle handler is separate.</summary>
    public static bool NeedAngerRuns(CreatureState creature)
    {
        return !Flagged(creature, CreatureStateFlags.SuppressNeedAnger);
    }

    /// <summary>The tests the need anger (<c>0x00478D0C</c> to <c>0x00478D85</c>) and the mood choosers
    /// (<c>0x00477169</c> to <c>0x0047721C</c>) share: the state flag, a follower, a Call To Arms, a keeper binding, a
    /// rebel, Horny and combat. Not built: the possession marks, <c>+0x3E6</c> bits 8 and 9 (Q1540).</summary>
    public static bool MindsItsNeeds(WorldState world, CreatureDef definition, CreatureState creature)
    {
        return NeedAngerRuns(creature)
            && creature.FollowLeaderId == 0
            && !CallToArmsRules.IsUnderCallToArms(world, creature)
            && !PrisonRules.HasKeeperBinding(creature)
            && !creature.CombatPitFighter
            && !IsRebel(creature)
            && (definition.Flags & CreatureFlags.IsHorny) != CreatureFlags.IsHorny
            && ResolvedCategory(creature) != CreatureStateCategory.Combat;
    }

    /// <summary>A need has taken the creature off its job: no job and no job tile. The need's own
    /// route, already set, is kept.</summary>
    public static void EndJob(CreatureState creature)
    {
        creature.CurrentJob = JobType.None;
        creature.JobTileIndex = -1;
        creature.TortureTargetTile = -1;
    }

    /// <summary>Whether the creature is at a job or on its way to one, the case a need
    /// interrupts rather than starts from idle.</summary>
    public static bool IsAtAJob(CreatureState creature)
    {
        return creature.Activity is CreatureActivity.AtWork or CreatureActivity.GoingToJob;
    }

    /// <summary>Whether the state is of the needs' own group 7, which the needs routine and both choosers skip.</summary>
    public static bool InNeedGroup(CreatureState creature)
    {
        return CreatureStateMachine.HasState(creature)
        && CreatureStateTable.Get(creature.Dk2StateId).Group == NeedGroup;
    }

    private static bool Flagged(CreatureState creature, CreatureStateFlags flag)
    {
        return CreatureStateMachine.HasState(creature)
        && (CreatureStateTable.Get(creature.Dk2StateId).Flags & flag) != 0;
    }
}
