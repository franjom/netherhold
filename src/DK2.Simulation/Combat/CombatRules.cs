// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Combat;

/// <summary>What an engagement's target is: DK2 keeps one tag and reads the thing's class.</summary>
public enum FightTargetKind : byte
{
    None = 0,
    Creature = 1,

    /// <summary>An enemy dungeon heart, which DK2 attacks through its Arch Pillar objects — the health
    /// routine redirects a pillar's delta to the owner's heart (<c>0x004DA200</c>); here the heart tile
    /// stands in for the pillar, whose placement is unread (Q363).</summary>
    Heart = 2,

    /// <summary>A door, by <see cref="DoorState.Id"/>: forced on a creature that walks into a hostile
    /// one (<c>0x0048A2EB</c>) and fought as a thing (door-blocking.md).</summary>
    Door = 3,

    /// <summary>A trap, by <see cref="TrapState.Id"/>: chosen by <c>SelectAVictim</c>'s scan D when it
    /// is completed and revealed (traps.md §11) and fought as a thing.</summary>
    Trap = 4,

    /// <summary>A shot, by <see cref="ShotState.Id"/>: only a possessed creature's swing aims at one
    /// (possession-arms-and-inputs.md §2).</summary>
    Shot = 5,

    /// <summary>A corpse, by its creature id (DK2's body, class 6): the possessed swing's alone.</summary>
    Body = 6,

    /// <summary>An object struck by the possessed swing, by <see cref="ObjectState.Id"/>: a Book Case
    /// (64) is the only one the pick sends there.</summary>
    Object = 7,
}

/// <summary>The engagement record and the rules around it: who may look for a fight, who can be
/// attacked, how an engagement is registered on its target and how it is let go. Each is one of
/// DK2's routines, named by address in docs/research/combat-acquisition.md: the gate
/// <c>0x0045A6D0</c> (§2), the attackability recompute <c>0x0045A8B0</c> (§4), the registration
/// <c>0x0045A9A0</c> and the fight-starter <c>0x0045A550</c> (§8). Where a DK2 test reads a state
/// or timer this simulation does not have, the mapping is said at the test.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/combat-acquisition.md")]
public static class CombatRules
{
    public const int NoTarget = 0;

    /// <summary>Eight melee and eight ranged slots on every creature.</summary>
    public const int Slots = 8;

    /// <summary>DK2 tests the creature <i>type</i> id 1 by literal wherever the Imp is special.</summary>
    public const byte ImpCreatureTypeId = 1;

    /// <summary>A creature standing where it stood last tick looks for a fight on the tenth
    /// tick since it last looked; an Imp on the fourth (<c>ProcessFight</c>, §3).</summary>
    public const int StandingScanPeriod = 10;
    public const int ImpStandingScanPeriod = 4;

    /// <summary>What <c>SelectAVictim</c>'s melee commit adds to <c>MeleeRange</c> for a thing, by its
    /// class (<c>+0x12</c>, <c>0x0045DFC3</c>–<c>0x0045E0A5</c>): a trap (3) a quarter tile; a door (4)
    /// half, a Secret Door three quarters; an object (2) or any class but 0, 3, 4 and 6 (a body's own arm), half.</summary>
    public const int TrapReach = 0x400;
    public const int ThingReach = 0x800;

    /// <summary>The low nibble of <c>creature+0x529</c>, which <c>spFighting</c> switches on to
    /// start action 16 (spell) or 17 (melee) — combat-entry.md §3.</summary>
    public enum AttackMode : byte
    {
        SpellAtCreature = 0,
        MeleeAtCreature = 1,
        SpellAtThing = 2,
        SpellAtAlly = 3,
        MeleeAtThing = 4,

        /// <summary>The death unlink's mark: my target has died, and <c>spFighting</c> takes the victory
        /// arm on its next tick (combat-approach-and-victory.md §5).</summary>
        Victorious = 0xF,
    }

    public static bool IsFighting(CreatureState creature)
    {
        return creature.Activity == CreatureActivity.Fighting;
    }

    /// <summary>DK2's state group 22 with the walks it sends creatures on: fighting, fleeing,
    /// withdrawing, raising the alarm, reporting danger, celebrating a kill or walking to a body
    /// to celebrate over — the states the job systems leave alone.</summary>
    public static bool InCombat(CreatureState creature)
    {
        return creature.Activity is CreatureActivity.Fighting or CreatureActivity.Fleeing or CreatureActivity.Withdrawing
            or CreatureActivity.RaisingAlarm or CreatureActivity.Reporting
            or CreatureActivity.Celebrating or CreatureActivity.GoingToBody;
    }

    /// <summary>What the job systems leave alone: possession, the combat group and incapacitation.</summary>
    public static bool Preoccupied(CreatureState creature)
    {
        return creature.Possessed || InCombat(creature) || StatusEffectRules.IsIncapacitated(creature);
    }

    /// <summary>The engagement's registration on its target: the first free slot of the melee or
    /// the ranged array. False when all eight are taken, and then the attacker does not engage.</summary>
    public static bool Register(CreatureState target, int attackerId, bool ranged)
    {
        int[] slots = ranged ? target.EngagedRanged : target.EngagedMelee;
        for (int i = 0; i < Slots; i++)
        {
            if (slots[i] != NoTarget)
            {
                continue;
            }

            slots[i] = attackerId;
            RefreshAttackable(target);   // 0x0045AA08: only when a slot was taken
            return true;
        }
        return false;
    }

    /// <summary>Strikes <paramref name="attackerId"/> out of both of the target's arrays — the walk
    /// every disengagement makes over the other side's lists.</summary>
    public static void Unregister(CreatureState target, int attackerId)
    {
        for (int i = 0; i < Slots; i++)
        {
            if (target.EngagedMelee[i] == attackerId)
            {
                target.EngagedMelee[i] = NoTarget;
            }

            if (target.EngagedRanged[i] == attackerId)
            {
                target.EngagedRanged[i] = NoTarget;
            }
        }
    }

    /// <summary>Eight melee and eight ranged attackers already on it: nobody else may.</summary>
    public static bool AllSlotsTaken(CreatureState creature)
    {
        for (int i = 0; i < Slots; i++)
        {
            if (creature.EngagedMelee[i] == NoTarget || creature.EngagedRanged[i] == NoTarget)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How many slots of both arrays are taken — the retaliation rule's head-count.</summary>
    public static int AttackerCount(CreatureState creature)
    {
        int count = 0;
        for (int i = 0; i < Slots; i++)
        {
            if (creature.EngagedMelee[i] != NoTarget)
            {
                count++;
            }

            if (creature.EngagedRanged[i] != NoTarget)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>The two counters the fighting arms score with (<c>0x0045B420</c>, <c>0x0045B490</c>):
    /// over both of the candidate's arrays, how many attackers fight as Blitzer or Blocker, and
    /// how many as Support. Neither tests sides.</summary>
    public static void CountEngaged(WorldState world, GameDatabase database, CreatureState candidate, out int melee, out int ranged)
    {
        melee = 0;
        ranged = 0;
        for (int i = 0; i < Slots; i++)
        {
            Count(world, database, candidate.EngagedMelee[i], ref melee, ref ranged);
            Count(world, database, candidate.EngagedRanged[i], ref melee, ref ranged);
        }

        static void Count(WorldState world, GameDatabase database, int id, ref int melee, ref int ranged)
        {
            if (id == NoTarget)
            {
                return;
            }

            CreatureState? attacker = world.CreatureById(id);
            if (attacker is null)
            {
                return;
            }

            FightStyle style = database.CreatureById(attacker.CreatureTypeId).FightStyle;
            if (style is FightStyle.Blitzer or FightStyle.Blocker)
            {
                melee++;
            }
            else if (style == FightStyle.Support)
            {
                ranged++;
            }
        }
    }

    /// <summary>DK2's <c>IsAttackable</c>, <c>+0x3EA</c> bit 6, as every one of its readers sees it: the bit
    /// <see cref="RefreshAttackable"/> last stored (every <c>TEST [+0x3EA],0x40</c> reader), so a creature
    /// updated before another reads that one's value from its previous update. A corpse reads clear (DK2's
    /// dead creature is freed). A held creature keeps the bit it had until its own next update clears it
    /// (the pick-up does not call <c>0x0045A8B0</c>), so the selectors and the nearest-attacker scan, which
    /// test only the bit, can still choose it (ADR-0763); <see cref="IsAttackableOnMap"/> adds the off-map test.</summary>
    public static bool IsAttackable(CreatureState creature)
    {
        return creature.Attackable && !CreatureDeathRules.IsCorpse(creature);
    }

    /// <summary>The bit and the off-map test DK2 puts first where it reads one: <c>spFighting</c> tests
    /// <c>+0x16 == 2</c> (<c>0x0045F2BE</c>, set by <c>0x004B4F60</c> when the hand takes the creature)
    /// before the bit. Also what the trap, tremor, heart-defence and fear-guard readers use, whose own
    /// order DK2 has not been read for: they kept the old held refusal.</summary>
    public static bool IsAttackableOnMap(CreatureState creature)
    {
        return IsAttackable(creature) && !HandRules.IsHeld(creature);
    }

    /// <summary><c>0x0045A8B0</c>: stores <see cref="ComputeAttackable"/> in the bit. Called at the end of
    /// the creature's own update (<c>0x0048A037</c>), on a target whose registration took
    /// (<c>0x0045AA08</c>), after the invisible drop (<c>0x0045EF39</c>) and a defection (<c>0x0047511B</c>).</summary>
    public static void RefreshAttackable(CreatureState creature)
    {
        creature.Attackable = ComputeAttackable(creature);
    }

    /// <summary>The recompute's test (<c>0x0045A8B0</c>). Cleared for a dying creature, a Prison inmate (by its state,
    /// <c>0x0045A8FF</c>, not its keeper binding), one leaving, one
    /// in a state whose table flag says so (<see cref="CreatureStateFlags.NotAttackable"/>, tested on
    /// the state held, so a walk to bed in state 6 is attackable; ADR-0585), one with all
    /// sixteen slots taken, one whose invisible word runs (creature-status-effects.md §2), and a
    /// Combat Pit fighter, which only its forced opponent reaches (combat-pit.md §4).
    /// State 76 and involuntary torture also prevent attackability.</summary>
    public static bool ComputeAttackable(CreatureState creature)
    {
        return !CreatureDeathRules.IsDown(creature)
        // 76 carries the flag too; DK2 also tests it by number (0x0045A8CC).
        && creature.Dk2StateId != DropLandingRules.LandingState
        && (creature.TortureVoluntary || !OnTortureDevice(creature))
        && creature.Activity != CreatureActivity.ReaperArriving
        && !creature.CombatPitFighter
        && !PrisonRules.IsPrisonInmate(creature)
        && creature.Activity != CreatureActivity.Leaving
        && !creature.LeavingDungeon   // 0x0045A924
        && !HandRules.IsHeld(creature)
        && ((((CreatureFightFlags)creature.Flags) & CreatureFightFlags.Attackable) == CreatureFightFlags.Attackable)
        && !(CreatureStateMachine.HasState(creature) && CreatureStateTable.Get(creature.Dk2StateId).Has(CreatureStateFlags.NotAttackable))
        && !StatusEffectRules.IsInvisible(creature)
        && !AllSlotsTaken(creature);
    }

    /// <summary><c>0x00485210</c>: state 136, or the Torture category through a walk.</summary>
    public static bool OnTortureDevice(CreatureState creature)
    {
        return creature.Dk2StateId == TortureRules.ReleasedState
        || (CreatureStateMachine.HasState(creature)
            && NeedRules.ResolvedCategory(creature) == CreatureStateCategory.Torture);
    }

    /// <summary>The gate <c>0x0045A6D0</c>: may this creature look for a fight? Refused for a Prison inmate or involuntary torturee,
    /// one asleep, one leaving unless forced, one in the hand or with <c>+0x46F</c> bit 0 clear (a sprung
    /// Jack, ADR-0615) unless forced, the possessed
    /// creature, a dying one, one in a state flagged <see cref="CreatureStateFlags.NoFightLookup"/>
    /// (the stuns, but not 257, getting up: a dropped creature fights as it rises), one whose
    /// freeze timer runs, and one walking to its withdraw
    /// destination unless forced, and under its keeper's Call to Arms one farther than
    /// <c>CallToArmsFightDistanceTiles</c> from the flag unless forced (Q361), and a chicken
    /// (<c>ChickenTimer</c> <c>+0x44B</c> running). A Horned Reaper is refused, forced or not, while its state word
    /// <c>+0x2F5</c> holds anything (<c>0x0045A887</c>). Not modelled: hypnosis and the threat-response state.</summary>
    public static bool MayLookForAFight(WorldState world, GameDatabase database, CreatureState creature, bool force)
    {
        return !PrisonRules.IsPrisonInmate(creature)
        && (creature.TortureVoluntary || !OnTortureDevice(creature))
        && (!((database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny)
            || ((force || creature.ReaperCanAcquireFight) && creature.Activity != CreatureActivity.ReaperArriving
                && creature.StateWord == 0))
        && (force || CallToArmsRules.WithinFightDistance(world, database, creature))
        && creature.Activity != CreatureActivity.Sleeping
        && ((creature.Activity != CreatureActivity.Leaving && !creature.LeavingDungeon) || force)   // 0x0045A77B
        && (creature.Activity is not (CreatureActivity.Withdrawing or CreatureActivity.RaisingAlarm) || force)
        && (!creature.InHand || force)
        && !creature.LandingPending   // state 76 is refused even when forced (0x0045A6D0)
        && (((((CreatureFightFlags)creature.Flags) & CreatureFightFlags.MayLookForAFight) == CreatureFightFlags.MayLookForAFight) || force)
        && !CreatureDeathRules.IsPossessed(world, creature)
        && !NoFightLookup(creature)
        && !StatusEffectRules.IsFrozen(creature)
        && !ChickenRules.IsChicken(creature)
        && !CreatureDeathRules.IsDown(creature);
    }

    private static bool NoFightLookup(CreatureState creature)
    {
        return CreatureStateMachine.HasState(creature)
        && CreatureStateTable.Get(creature.Dk2StateId).Has(CreatureStateFlags.NoFightLookup);
    }

    /// <summary>The throttle at the top of <c>ProcessFight</c>: bump the counter; a creature on a
    /// new tile looks now, one standing still looks when the counter reaches its period. Either
    /// way the counter is cleared when it looks.</summary>
    public static bool ScanIsDue(CreatureState creature, bool movedTile)
    {
        creature.FightProcessCounter = (byte)((creature.FightProcessCounter + 1) & 0xF);
        bool due = movedTile
            || creature.FightProcessCounter >= StandingScanPeriod
            || (creature.FightProcessCounter >= ImpStandingScanPeriod && creature.CreatureTypeId == ImpCreatureTypeId);
        if (due)
        {
            creature.FightProcessCounter = 0;
        }

        return due;
    }

    /// <summary>Squared distance between two positions in DK2's units: each axis squared and
    /// shifted down twelve, then summed, exactly as every scan computes it.</summary>
    public static int DistanceSquared(int ax, int ay, int bx, int by)
    {
        long dx = Math.Abs((long)ax - bx), dy = Math.Abs((long)ay - by);
        return (int)(((dx * dx) >> 12) + ((dy * dy) >> 12));
    }

    /// <summary>A sight or hearing range as the scans hold it: the loader rounds the definition's
    /// value to whole tiles, the scan squares that and shifts it up twelve.</summary>
    public static int RangeSquared(Fp32 range)
    {
        int tiles = (range.Raw + 0x800) >> 12;
        return (tiles * tiles) << 12;
    }

    /// <summary>The alignment discount: a target of the opposite alignment reads an eighth nearer.</summary>
    public static int Discounted(int distanceSquared)
    {
        return (7 * distanceSquared) >> 3;
    }

    public static bool OppositeAlignment(CreatureDef me, CreatureDef candidate)
    {
        return ((me.Flags & CreatureFlags.IsGood) == CreatureFlags.IsGood)
            ? ((candidate.Flags & CreatureFlags.IsEvil) == CreatureFlags.IsEvil)
            : ((candidate.Flags & CreatureFlags.IsGood) == CreatureFlags.IsGood);
    }

    /// <summary><c>0x004BF390</c>: another player's creature is an enemy unless allied.</summary>
    public static bool IsHostile(WorldState world, byte mySide, byte theirSide)
    {
        return !world.AreAllied(mySide, theirSide);
    }

    /// <summary>The one line the four fighting arms differ in (combat-target-selection.md §5):
    /// <c>d</c> the discounted distance, <c>r</c> the squared sight range, <c>melee</c> and
    /// <c>ranged</c> the counts of <see cref="CountEngaged"/>. Lower wins.</summary>
    public static int Score(FightStyle style, int d, int r, int melee, int ranged, bool candidateIsSupport)
    {
        return style switch
        {
            FightStyle.Blocker => d,
            FightStyle.Blitzer => candidateIsSupport ? d : d + r,
            FightStyle.Support => melee > 0 ? (melee * r) + d : d + (9 * r),
            FightStyle.Flanker => melee > 0 ? (melee * r) + d : ranged > 0 ? ((ranged + 8) * r) + d : d + (17 * r),
            _ => throw new ArgumentOutOfRangeException(nameof(style), style, "No scoring arm for this fight style."),
        };
    }

    /// <summary>The fight-starter's melee reach: my <c>MeleeRange</c> plus half the target's
    /// footprint, squared and shifted down twelve.</summary>
    public static int MeleeReachSquared(CreatureDef me, CreatureDef target)
    {
        return ReachSquared(me.MeleeRange + new Fp32(target.FootprintRadius.Raw >> 1));
    }

    /// <summary>The same reach against a thing: <c>MeleeRange</c> plus the thing's allowance.</summary>
    public static int ReachSquared(int reach)
    {
        return unchecked(reach * reach) >> 12;
    }

    public static int ReachSquared(Fp32 reach)
    {
        return ReachSquared(reach.Raw);
    }

    /// <summary>Seconds in the record to ticks, as the loader converts both melee clocks
    /// (combat-cadence.md §3): multiply by the tick rate, shift the fixed point away, truncate.</summary>
    public static int TicksOf(Fp32 seconds)
    {
        return (seconds.Raw * SimulationTiming.OriginalTicksPerGameSecond) >> 12;
    }

    /// <summary>Gate B (<c>0x0048C9B0</c>): a melee swing may begin when <c>MeleeRecharge</c> ticks
    /// have passed since the last one began, after possession scaling and the work-rate divisor.</summary>
    public static bool SwingMayBegin(GameDatabase database, CreatureState creature, CreatureDef definition, long tick)
    {
        return creature.TimeLastUsedMelee == CreatureState.NeverUsed
        || creature.TimeLastUsedMelee + Scaled(
            RechargeTicks(database, creature, TicksOf(definition.MeleeRecharge)), creature, definition) < tick;
    }

    /// <summary>Possession's recharge factor, with each fixed-point division truncated separately.</summary>
    public static Fp32 RechargeMultiplier(GameDatabase database, CreatureState creature)
    {
        if (!creature.Possessed && !creature.InfluencedByPossessed)
        {
            return new Fp32(Fp32.One);
        }

        int stat = database.FirstPersonStat(CreatureStatId.MeleeRecharge);
        int numerator = unchecked((100 + stat) << 12);
        int ceiling = creature.Possessed ? 100 : 200;
        int factor = unchecked((int)(((ulong)(uint)numerator << 12) / (uint)(ceiling << 12)));
        if (creature.Possessed)
        {
            int percent = unchecked((byte)database[VariableTypeId.FirstPersonRechargeModifyPercentage]);
            int percentageFactor = (percent << 12) / 100;
            factor = unchecked((int)(((long)factor * percentageFactor) >> 12));
        }
        return new Fp32(factor);
    }

    public static int RechargeTicks(GameDatabase database, CreatureState creature, int rechargeTicks)
    {
        return (RechargeMultiplier(database, creature) * new Fp32(unchecked(rechargeTicks << 12))).Raw >> 12;
    }

    /// <summary>The cooldown divisor Gate B and the spell gate share (<c>0x0043D750</c> over
    /// <c>+0x3AF</c>/<c>+0x3B3</c>): the interval in ticks × 4096 over the creature's work rate and
    /// enhancement — 0.8 fresh, so a fresh creature waits a quarter longer than the file's seconds
    /// (creature-status-effects.md §4, Q393).</summary>
    public static int Scaled(int ticks, CreatureState creature, CreatureDef definition)
    {
        return (int)(((long)ticks << 12) / EfficiencyRules.Modifier(creature, definition));
    }

    /// <summary>Gate A (<c>0x00498E30</c>): the blow lands <see cref="CreatureDef.MeleeHitDelay"/>
    /// ticks after the swing began, the original's <c>now &gt; start + interval - 1</c>.
    /// Possession bypasses this wind-up; influence does not.</summary>
    public static bool BlowLands(CreatureState creature, CreatureDef definition, long tick)
    {
        return creature.Possessed || tick >= creature.SwingStartTick + TicksOf(definition.MeleeHitDelay);
    }

    /// <summary>Lets go of the engagement: struck out of the target's arrays, target and reach
    /// cleared, and a creature that was fighting stands idle with no job. A swing already begun
    /// keeps its own target and still lands. Out of the Combat category, the release and the
    /// walk speed are its leave hook's (<see cref="LeaveCombat"/>, ADR-0319).</summary>
    public static void Disengage(in StateHookContext hooks, CreatureState creature)
    {
        if (!InCombat(creature))
        {
            Unlink(hooks.World, creature, dropForced: false);
            return;
        }

        creature.CurrentJob = JobType.None;
        creature.JobTileIndex = -1;
        creature.StopMoving();
        if (CreatureStateMachine.LeavingCategory(creature) == CreatureStateCategory.Combat
            && CreatureStateMachine.Classify(creature, CreatureStateMachine.Idle) != StateTransition.Refused)
        {
            CombatStates.Idle(hooks, creature);
            return;
        }

        // Reporting danger (category 26), or a walk saved from outside Combat: no Combat hook runs.
        Unlink(hooks.World, creature, dropForced: false);
        creature.Running = false;
        CombatStates.Idle(hooks, creature);
    }

    /// <summary>The Combat category's enter hook <c>0x0047A810</c>: the stop, and a running action
    /// ended (any but 21, which ours has none of). Its six cleared words are not modelled
    /// (combat-category-hooks.md §3).</summary>
    internal static bool EnterCombat(CreatureState creature)
    {
        creature.StopMoving();
        CreatureStateMachine.EndAction(creature);
        return true;
    }

    /// <summary>The Combat category's leave hook <c>0x0047A980</c>: the fight-leave routine, then
    /// the walk speed <c>0x004887D0(0, 0)</c>, which is the definition's and so ends a hero party's
    /// shared pace.</summary>
    internal static void LeaveCombat(in StateHookContext hooks, CreatureState creature)
    {
        LeaveFight(in hooks, creature);
        creature.Running = false;
        creature.PartySpeedRaw = 0;
    }

    /// <summary><c>0x0045ADC0</c> (combat-category-hooks.md §2): my forced target and engagement
    /// dropped, then every attacker in my slots let go of me, with the victory nibble only if I
    /// am dead. DK2's health is the dying countdown once a creature is down, so "dead" is ours at
    /// zero health with no dying state (§5). Also called by a walk out of Combat.</summary>
    internal static void LeaveFight(in StateHookContext hooks, CreatureState creature)
    {
        WorldState world = hooks.World;
        CombatPitRules.ClearForcedTarget(world, creature);
        // Its epilogue clears the body's blocker and ignore-blocker bits (0x0045AF8F..0x0045AFA6).
        creature.Body.IsBlocker = false;
        creature.Body.IgnoreBlocker = false;
        if (AttackerCount(creature) == 0)
        {
            return;
        }

        bool dead = creature.Health <= 0 && !CreatureDeathRules.HasDyingState(
            world, hooks.Database, hooks.Database.CreatureById(creature.CreatureTypeId), creature);
        WalkRelease(world, creature, dead, creature.EngagedRanged, creature.EngagedMelee);
    }

    /// <summary>One attacker of <paramref name="me"/>: DK2 clears only its engagement word and keeps
    /// its attack nibble, so ours keeps <see cref="CreatureState.AttackType"/> too.</summary>
    private static void ReleaseAttacker(WorldState world, CreatureState me, int attackerId, bool dead)
    {
        if (attackerId == NoTarget)
        {
            return;
        }

        CreatureState? attacker = world.CreatureById(attackerId);
        if (attacker is null || attacker.FightTargetKind != FightTargetKind.Creature || attacker.FightTargetId != me.Id)
        {
            return;
        }

        if (dead)
        {
            attacker.AttackType = AttackMode.Victorious;
        }

        attacker.FightTargetId = NoTarget;
        attacker.FightTargetKind = FightTargetKind.None;
        attacker.FightTargetPlayerId = 0;
        attacker.FightTargetTileIndex = -1;
        if (!attacker.AttackAbnormalTargets)
        {
            return;
        }
        // 0x0048F3F0's own unlink finds the engagement gone; ours would also wipe the nibble.
        attacker.AttackingId = NoTarget;
        attacker.AttackAbnormalTargets = false;
    }

    /// <summary>The shared per-pair traversal of a creature's sixteen attacker slots: at each index
    /// the attacker registered in <paramref name="first"/> is released and the slot cleared, then
    /// the same for <paramref name="second"/>. <paramref name="victory"/> is the death walk's
    /// outright-death nibble condition; the fight-leave routine keeps its own dead computation and
    /// order (its spell slots first).</summary>
    private static void WalkRelease(WorldState world, CreatureState victim, bool victory, int[] first, int[] second)
    {
        for (int i = 0; i < Slots; i++)
        {
            ReleaseAttacker(world, victim, first[i], victory);
            first[i] = NoTarget;
            ReleaseAttacker(world, victim, second[i], victory);
            second[i] = NoTarget;
        }
    }

    /// <summary>The death bookkeeping's attacker walk (0x00487C00, Q1654) in its native per-pair
    /// order: melee <c>+0x514</c> before spell <c>+0x504</c> at each index (0x00487C13/0x0045E4A0/
    /// 0x00487C32, then 0x00487C36). A victim that is removed without leaving a body lets go of
    /// every attacker it had registered, giving each one whose target word names it the victory
    /// nibble (only on an outright death) and a cleared target; the walk sets no state, so the mark
    /// defers to the attacker's next fight step, which seeks a replacement first and celebrates
    /// only if it finds none. That a body keeps its attackers until they find it is our bounded
    /// adapter behavior (VictoryRules.TargetDied), not a native fact.</summary>
    internal static void ReleaseAttackersAtDeath(WorldState world, CreatureState victim)
    {
        bool dead = victim.Health <= 0;   // 0x0045E4A0: the nibble is only for an outright death
        WalkRelease(world, victim, dead, victim.EngagedMelee, victim.EngagedRanged);
    }

    /// <summary><c>0x0045EF50</c>: the engagement is let go and the attacker slot on its target
    /// freed, and the state is left as it is. A held forced target goes with an engagement
    /// (<c>0x0045EFD8</c>-<c>0x0045EFF5</c>, <c>0x0048F3F0</c>), whose own unlink then finds none.</summary>
    public static void Unlink(WorldState world, CreatureState creature)
    {
        Unlink(world, creature, dropForced: true);
    }

    /// <summary>Ours: <see cref="Disengage"/>'s two arms that run no Combat hook have no DK2 site
    /// read, and keep a forced target as they did before ADR-0591.</summary>
    private static void Unlink(WorldState world, CreatureState creature, bool dropForced)
    {
        bool engaged = creature.FightTargetId != NoTarget;
        if (creature.FightTargetKind == FightTargetKind.Creature && creature.FightTargetId != NoTarget)
        {
            CreatureState? target = world.CreatureById(creature.FightTargetId);
            if (target != null)
            {
                Unregister(target, creature.Id);
            }
        }
        creature.FightTargetId = NoTarget;
        creature.FightTargetKind = FightTargetKind.None;
        creature.FightTargetPlayerId = 0;
        creature.FightTargetTileIndex = -1;
        creature.AttackType = 0;
        creature.AttackRangeSquared = 0;
        if (dropForced && engaged && creature.AttackAbnormalTargets && creature.AttackingId != NoTarget)
        {
            CombatPitRules.ClearForcedTarget(world, creature);
        }
    }
}
