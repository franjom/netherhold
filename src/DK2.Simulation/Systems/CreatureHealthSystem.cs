// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Lair healing, the cannot-sleep drain and death once per game second; terrain is every turn's, in
/// <see cref="TerrainHealthStep"/>, and the hunger clock is the needs routine's, in <see cref="CreatureEatSystem"/>.</summary>
/// <remarks>Zero health enters the rescue window rather than immediately creating a corpse.
/// Lair healing follows the sleep step so a rescued sleeper can recover before collapse is booked.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-needs.md")]
public sealed class CreatureHealthSystem : ISimulationSystem
{
    private const string SystemName = "CreatureHealth";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        CorpseFliesRules.Update(context);
        // Standalone hosts without the creature recovery step still dispatch 216/217 each turn.
        for (int i = context.World.Creatures.Count - 1; i >= 0; i--)
        {
            CreatureState state = context.World.Creatures[i];
            if (CreatureDeathRules.IsDying(state))
            {
                DyingStateRules.Update(context, state);
            }
        }
        if ((context.Tick.Value + 1) % SimulationTiming.TicksPerSecond != 0)
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;

        // Descending, so removing a dead creature cannot skip its neighbour.
        for (int i = world.Creatures.Count - 1; i >= 0; i--)
        {
            CreatureState state = world.Creatures[i];

            // A prisoner's HEALTH belongs to PrisonSystem alone: it withers at
            // PrisonModifyCreatureHealthPerSecond and dies into a Skeleton, not a
            // collapse, so nothing here touches its health or dying clock
            // (ADR-0064). Its hunger clock runs in the needs routine like anyone's (ADR-0074).
            // Heart removal zeros health after this creature's native update. Leave its
            // corpse-suppressed death to the next removal walk, without a rescue window.
            if (PrisonRules.IsPrisonInmate(state) || HeartDestructionSystem.KilledInHand(world, state))
            {
                continue;
            }

            CreatureDef creature = database.CreatureById(state.CreatureTypeId);

            // A dying creature does nothing but die: above all, no regeneration. A corpse counts its own clock down and does
            // nothing else — no health to regenerate, no hunger to feel, nothing
            // left to collapse into.
            if (CreatureDeathRules.IsCorpse(state))
            {
                if (context.DyingStatesUpdatedThisTick.Contains(state))
                {
                    continue;
                }

                Rotting(context, creature, state);
                continue;
            }

            if (CreatureDeathRules.IsDying(state))
            {
                continue;
            }

            if (!state.Possessed)
            {
                CannotSleep(context, database, creature, state);
            }

            // The lair heal, once a second; own-land regeneration is the creature update's, every
            // turn (RegenerateOnOwnLand). Lair healing is not gated at zero health: a bed is the one
            // route back from a collapse.
            int regen = state.Possessed ? 0 : CreatureHealthRules.LairHealPerSecond(world, database, state);

            if (regen != 0)
            {
                // Regeneration passes the creature's own +0x36 back (0x00488C32): the source is kept. The
                // lair heal's own call site is unread and kept the same way.
                int landed = CreatureHealthRules.Apply(database, creature, state, regen, state.HealthSourcePlayerId);
                if (landed != 0)
                {
                    context.Emit(SystemName, "creature_health",
                        $"creature={state.Id} type={creature.Name} " +
                        $"player={state.OwnerPlayerId} delta={landed} " +
                        $"health={state.Health}/{CreatureHealthRules.MaxHealth(database, creature, state)}");
                }
            }

            // Last, and deliberately after the healing above: a creature
            // rescued into its bed at zero health is healed to 100 on this same
            // second and so is never seen collapsed. CreatureDeathRules.Rescue
            // explains why reversing these two would undo every rescue.
            if (!CreatureDeathRules.HasCollapsed(state))
            {
                continue;
            }

            RunOutOfHealth(context, creature, state);
        }
    }

    /// <summary>What zero health leads to. Four gates, not one: no body, possessed, standing in a Prison
    /// or a Torture Chamber, or DieInstantly out of doors (Q303); everything else gets its sixty
    /// seconds. A Vampire's run-out health first tries the reincarnation (<c>0x0048FFC0</c>, Q329).</summary>
    internal static void RunOutOfHealth(SimulationContext context, CreatureDef creature, CreatureState state)
    {
        state.CollapseDue = false;
        if (CreatureDeathRules.CanBeResurrected(creature) && CreatureDeathRules.TryReincarnate(context, creature, state))
        {
            context.Emit(SystemName, "creature_reincarnated",
                $"creature={state.Id} type={creature.Name} player={state.OwnerPlayerId} " +
                $"level={state.Level} at=({state.Tile.X},{state.Tile.Y})");
            return;
        }

        if (CreatureDeathRules.HasDyingState(context.World, context.Database, creature, state))
        {
            Collapse(context, creature, state, CreatureDeathRules.DyingWindowTicks(context.Database), struckDown: true);
        }
        else
        {
            Die(context, SystemName, creature, state);
        }
    }

    /// <summary>Tired and not asleep: the needs routine's health loss (NeedRules, ADR-0199).</summary>
    private static void CannotSleep(
        SimulationContext context, GameDatabase database, CreatureDef creature, CreatureState state)
    {
        int delta = NeedRules.CannotSleepHealthPerSecond(database, creature, state);
        if (delta == 0)
        {
            return;
        }

        int landed = CreatureHealthRules.Apply(database, creature, state, delta, state.OwnerPlayerId); // 0x00477E7B: own owner
        if (landed == 0)
        {
            return;
        }

        context.Emit(SystemName, "creature_cannot_sleep_health",
            $"creature={state.Id} type={creature.Name} player={state.OwnerPlayerId} delta={landed} " +
            $"health={state.Health}/{CreatureHealthRules.MaxHealth(database, creature, state)}");
    }

    /// <summary>
    /// Counts the corpse window down, and removes what it runs out on — the
    /// owner's <i>"if that timer runs out and no one carries the corpse it just
    /// disappears"</i> (Q99).
    ///
    /// <para><b>Not in an imp's arms.</b> The body's lifetime (<c>+0x40</c>) counts down in
    /// <c>0x004B12D0</c> only while its carried flag <c>+0x138</c> is clear; take-hold
    /// <c>0x0048B4A0</c> sets it and the drop <c>0x0048B500</c> clears it (Q164).</para>
    /// </summary>
    private static void Rotting(
        SimulationContext context, CreatureDef creature, CreatureState state)
    {
        // The sink arms returned before the lifetime count on the turns they took (0x004B16C0, CorpseSinkRules).
        int counted = SimulationTiming.TicksPerSecond - state.BodyLifetimeTurnsSkipped;
        state.BodyLifetimeTurnsSkipped = 0;
        if (state.CarriedByCreatureId >= 0)
        {
            return;
        }

        state.DyingTicks += counted;

        if (!CreatureDeathRules.BodyWindowElapsed(context.Database, state))
        {
            return;
        }

        DestroyBody(context, SystemName, state, "corpse_rotted");
    }

    /// <summary><c>Corpse_Destroy</c> (<c>0x004B1070</c>): how a body ends, rotted or raised. One lying in a
    /// Graveyard is buried as it goes (Q578), and the flies' sound is asked. <paramref name="unburiedEvent"/> names the end of one that lies in none.</summary>
    internal static void DestroyBody(SimulationContext context, string system, CreatureState state, string unburiedEvent)
    {
        CreatureDef creature = context.Database.CreatureById(state.CreatureTypeId);
        if (GraveyardRules.BuryLying(context, state) is { } result)
        {
            string raised = result.SpawnedCreatureId < 0
                ? "raised=none"
                : $"raised={context.Database.CreatureById(result.SpawnedCreatureTypeId).Name} as={result.SpawnedCreatureId}";
            context.Emit(system, "corpse_buried",
                $"player={state.OwnerPlayerId} body={state.Id} type={creature.Name} " +
                $"at=({state.Tile.X},{state.Tile.Y}) decompose_value={creature.DecomposeValue} " +
                $"tally={result.DecomposeValue} {raised}");
        }
        else
        {
            context.Emit(system, unburiedEvent,
                $"creature={state.Id} type={creature.Name} " +
                $"player={state.OwnerPlayerId} at=({state.Tile.X},{state.Tile.Y}) " +
                $"decompose_value={creature.DecomposeValue} " +
                $"carried_by={state.CarriedByCreatureId}");
        }

        RequestCorpseSound(context, state);
        Remove(context, system, state);
    }

    /// <summary><c>Corpse_Destroy</c> (<c>0x004B10A0</c>, the removal of a body that rotted or was buried): <c>0xF4</c> in <c>OBJECT_FLIES</c>
    /// (the global category <c>0x006E5048</c>, looked up from that name by <c>0x004B1980</c>) at the body's position with the body's own handle,
    /// which in DK2 is the flies' loop (<c>0x004B1373</c>, <see cref="CorpseFliesRules"/>); the voice here is the body's.</summary>
    private static void RequestCorpseSound(SimulationContext context, CreatureState body)
    {
        ThingSoundRules.Request(context, SystemName, new SoundSourceId(SoundSourceKind.Corpse, body.Id), "OBJECT_FLIES",
            ThingSoundEvent.CorpseDestroyed, new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(body.PosZ)));
    }

    /// <summary>
    /// Takes a creature out of the world, and out of whatever arms were holding
    /// it. One place, so that no removal path can leave a carrier pointing at a
    /// creature that no longer exists. <paramref name="system"/> names the caller
    /// in the events: <see cref="ManaRemovalSystem"/> ends an imp through here too.
    /// </summary>
    internal static void Remove(SimulationContext context, string system, CreatureState state)
    {
        CarryRules.DropWhatever(context.World, state);
        if (state.CarriedByCreatureId >= 0)
        {
            CreatureState? carrier = context.World.CreatureById(state.CarriedByCreatureId);
            if (carrier is not null)
            {
                CarryRules.PutDown(carrier, state);
            }
        }

        // And whatever it was carrying goes on the floor where it fell, rather
        // than out of the world with it (ADR-0065).
        if (ObjectCarryRules.DropWhatever(context.World, state))
        {
            context.Emit(system, "object_dropped",
                $"imp={state.Id} object={state.CarriedObjectId} " +
                $"at=({state.Tile.X},{state.Tile.Y}) reason=carrier_gone");
        }

        context.World.RemoveCreature(state.Id);
    }

    /// <summary>The own-land regeneration, first in the creature's own update (<c>0x00488C32</c>), with
    /// the creature's own <c>+0x36</c> as the source. Ours alone skips a Prison inmate, whose health is PrisonSystem's (ADR-0064); a pit binding does not suppress it.</summary>
    internal static void RegenerateOnOwnLand(SimulationContext context, CreatureDef creature, CreatureState state)
    {
        if (PrisonRules.IsPrisonInmate(state))
        {
            return;
        }

        int regen = CreatureHealthRules.OwnLandRegenPerTurn(context.World, context.Database, creature, state);
        if (regen == 0)
        {
            return;
        }

        int landed = CreatureHealthRules.ApplyOrdinary(
            context.World, context.Database, creature, state, regen, state.HealthSourcePlayerId);
        if (landed != 0 && !ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            context.Emit(SystemName, "creature_health",
                $"creature={state.Id} type={creature.Name} player={state.OwnerPlayerId} delta={landed} " +
                $"health={state.Health}/{CreatureHealthRules.MaxHealth(context.Database, creature, state)}");
        }
    }

    /// <summary>The tail of a scripted or placed arrival whose <c>Flags</c> bit 7 is set
    /// (<c>0x00518C62</c>-<c>0x00518C9E</c>; the level's loaders share it): health above a sixth of the
    /// maximum is cut to it in the owner's name, then <c>Creature_Collapse</c> <c>0x0048B770</c> runs bare.
    /// It stores no countdown, so the health kept is the rescue window, a turn a point. A creature that
    /// dies instantly has its health zeroed instead.</summary>
    /// <remarks>The health routine's own gates (a body to leave, the room, the reincarnation, a party's
    /// knock-out) are not asked: the arrival does not die, it is laid down.</remarks>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/trigger-dispatch-tables.md")]
    internal static void ArriveCollapsed(SimulationContext context, CreatureState state)
    {
        CreatureDef creature = context.Database.CreatureById(state.CreatureTypeId);
        int limit = CreatureDeathRules.ArrivalHealthLimit(context.Database, creature, state);
        // 0x004B2D67: the health routine refuses a loss to a Horned Reaper, which keeps all of its health.
        if (state.Health > limit && (creature.Flags & CreatureFlags.IsHorny) == 0)
        {
            CreatureHealthRules.Apply(context.Database, creature, state, limit - state.Health, state.OwnerPlayerId);
        }

        if (CreatureDeathRules.DiesInstantly(creature, state))
        {
            // 0x0048B770's vtable +0x20 (0x004B2AD0) only zeroes the health; the removal walk's bookkeeping follows.
            state.Health = 0;
            Die(context, SystemName, creature, state);
            return;
        }

        Collapse(context, creature, state, window: state.Health, struckDown: false);
    }

    /// <summary>
    /// Drops a creature to the floor. It is still alive, still its keeper's, and
    /// still holds its bed, but its gold falls out: the state-216 entry 0x004596D0
    /// calls 0x0048F930, so a rescued creature comes back with empty hands.
    /// <paramref name="struckDown"/> is false for an arrival, which skips the health routine's own tail.
    /// </summary>
    private static void Collapse(
        SimulationContext context, CreatureDef creature, CreatureState state, int window, bool struckDown)
    {
        if (!CreatureDeathRules.Collapse(context.Hooks, state))
        {
            return;
        }

        CreatureDeathRules.StartWindowAt(context.Database, state, window);
        // Only when 216 took: 0x004596D0 returns before the picks and the drop if SetState refuses it.
        int carried = state.GoldHeld;
        int dropped = 0;
        if (state.Dk2StateId == CreatureDeathRules.FallingState)
        {
            // 0x004596D0's heading picks, then its gold drop (0x004597CE), both before 0x0048B770 begins
            // action 62; the begin's install can draw from the same stream.
            DeathFallRules.Enter(context, state);
            dropped = FloorGold.DropFrom(context.World, context.Database, state, context.Rng);
            // 0x0048B80C..0x0048B817: the running action ends before action 62 begins, so a swing
            // held when the blow came never lands.
            CollapseActionRules.Begin(context, state);
        }
        if (struckDown)
        {
            HeroPartyRules.KnockedOut(context.Hooks, state);
        }

        // Creature event 16, "dying", from the countdown start 0x0048B770 (trigger-walkers.md,
        // "Who fires what"). Level 2 counts four of its heroes going down this way.
        context.FireCreatureEvent(state, CreatureTriggerEvent.Dying);

        context.Emit(SystemName, "creature_collapsed",
            $"creature={state.Id} type={creature.Name} " +
            $"player={state.OwnerPlayerId} at=({state.Tile.X},{state.Tile.Y}) " +
            $"rescue_window={window / SimulationTiming.TicksPerSecond}s " +
            $"bed={LairRules.BedTileIndex(context.World, context.Database, state)} " +
            $"gold_dropped={dropped} gold_lost_to_rounding={carried - dropped}");
    }

    /// <summary>DK2's death bookkeeping (<c>0x00487C70</c>): the Killed event, the bed, the
    /// gold, then a corpse or removal. Reached from the dying window here and directly from
    /// <see cref="ManaRemovalSystem"/>, whose zero-health write skips the window.</summary>
    internal static void Die(
        SimulationContext context, string system, CreatureDef creature, CreatureState state)
    {
        // 0x00487E4A: the cry, unless the removal counts nothing (+0x3E6 bit 0x40, DeathUncounted, set by
        // creature trigger action 35, CreatureRemovalSystem). Not mirrored: the function head's skip while the world's level-leave probe (vtable +0x4C, 0x00487CB8) is nonzero, and the
        // skip while world +0x7239 bit 0x80 is set (a saved game being restored, INFERRED); a simulation has neither. DK2 runs the bookkeeping for every freed
        // creature; ours asks it where the creature dies or the game ends it (EndWithoutBody), not where the Temple's pool frees one, uncounted.
        if (!state.DeathUncounted)
        {
            ThingSoundRules.Request(context, system, state, ThingSoundEvent.CreatureFreed);
        }
        // A hypnotised or following creature's bookkeeping (0x00487DD2, 0x00487E6A) before the possession exit.
        PossessionRules.CreatureFreed(context.World, state);
        if (state.Possessed && context.World.HasPlayer(state.OwnerPlayerId))
        {
            ref PlayerState keeper = ref context.World.Player(state.OwnerPlayerId);
            PossessionRules.Leave(context, ref keeper);
            ManaRules.ChargePossessedDeath(context.Database, ref keeper);
        }
        // 0x00487CCB: +0x3E6 bit 0x40 jumps past the killed event (0x00487CF5).
        if (!state.DeathUncounted)
        {
            context.FireCreatureEvent(state, CreatureTriggerEvent.Killed);
        }

        // A dead creature gives up its bed, or a lair leaks a tile forever.
        // Not on collapse — the rescue path carries it back to that bed. A
        // creature that goes on to be a corpse releases it here too, so a body
        // lying on the floor is not still holding a lair tile.
        LairRules.ReleaseBed(context.World, context.Database, state);

        // The body is delivered by an imp task (ADR-0063). A corpse is not an
        // object (objects.md section 4); DK2 makes it a CDeadBody thing, ours
        // keeps it in the creature list with no state id (ADR-0206). The runtime
        // copy of the flag counts here, as in 0x00487C70 (ADR-0277).
        bool leavesBody = CreatureDeathRules.LeavesBody(creature, state);
        // The carrier's tag names the creature, which is freed, and the body is a new thing on the floor: the arms are empty (0x0048B693).
        if (state.CarriedByCreatureId >= 0)
        {
            if (context.World.CreatureById(state.CarriedByCreatureId) is { } carrier && carrier.CarriedCreatureId == state.Id)
            {
                CarryRules.PutDown(carrier, state);
            }
            state.CarriedByCreatureId = -1;
        }

        bool frozen = state.FrozenTicks != 0;
        AskDeathEffect(context, system, creature, state, frozen);
        leavesBody &= !frozen;
        if (leavesBody)
        {
            AskBloodPool(context, system, state);
        }

        // What it was carrying falls where it fell -- in one, two or three
        // piles, and the original's integer division destroys the remainder
        // (FloorGold.DropFrom). Reported as dropped-and-lost rather than as one
        // number, because the two are different amounts and the difference is
        // DK2's own quirk.
        // Bit 0x40 also skips the carried-gold drop (0x0048814B): the gold goes with it.
        int carried = state.GoldHeld;
        int dropped = state.DeathUncounted ? 0 : FloorGold.DropFrom(context.World, context.Database, state, context.Rng);
        if (state.DeathUncounted)
        {
            state.GoldHeld = 0;
        }

        PortalRules.ArrivalDied(context.World, state);
        CreditHeroKill(context.World, creature, state);

        context.Emit(system, "creature_died",
            $"creature={state.Id} type={creature.Name} " +
            $"player={state.OwnerPlayerId} at=({state.Tile.X},{state.Tile.Y}) " +
            $"gold_dropped={dropped} gold_lost_to_rounding={carried - dropped} " +
            $"piles={FloorGold.PileCount(carried)} dying_for={state.DyingTicks} " +
            $"leaves_body={leavesBody}");

        // A creature that leaves a body does not leave the world: it becomes a
        // corpse and starts its second clock. Everything else is gone on the
        // spot -- the Imp is "dead right away" and a Vampire reincarnates.
        if (leavesBody)
        {
            // DK2's body is a new thing; the creature is freed here, so its pool row refills and its first
            // marked-target slot is freed (0x00488396-0x004883CC) now. A creature removed outright does both in
            // WorldState.RemoveCreature.
            PortalRules.ReturnToPool(context.World, state);
            HeroSlotRules.FreeCreature(context.World, state.Id);
            CarryRules.DropWhatever(context.World, state);
            ObjectCarryRules.DropWhatever(context.World, state);
            CreatureDeathRules.BecomeCorpse(context.World, context.Database, state);
            context.World.RelinkAsBody(state);
            return;
        }

        Remove(context, system, state);
    }

    /// <summary>A creature the game ends itself: sacked, given back at the Heart, dismissed, risen as a Skeleton or escaped with
    /// gold. DK2 clears +0x3E6 bit 0x20, so no body is left, and zeroes the health (slot +0x20, <c>0x004B2AD0</c>; a prisoner's is
    /// already below 1), but never sets bit 0x40: it is a counted death, with all of <see cref="Die"/> (Q1653, Q2468). The caller spends the purse where DK2 does;
    /// what is left spills. DK2's turn for it is the removal walk, ours the act (Q769).</summary>
    internal static void EndWithoutBody(SimulationContext context, string system, CreatureState state)
    {
        state.CorpseSuppressed = true;
        state.Health = 0;
        Die(context, system, context.Database.CreatureById(state.CreatureTypeId), state);
    }

    /// <summary>The effects of the death bookkeeping (<c>0x00487E94</c>-<c>0x00487F05</c>, KB 00487C70), only when the removal counts
    /// (+0x3E6 bit 0x40 clear, <see cref="CreatureState.DeathUncounted"/>): a frozen creature (word +0x447, <see cref="CreatureState.FrozenTicks"/>)
    /// asks effect 260 (Frozen Body Explode) and clears the runtime body bit (+0x3E6 bit 0x20), so it leaves no body, and skips the
    /// definition's death effect; any other asks that (<see cref="CreatureDef.DeathEffectId"/>, +0x778) when it is nonzero. Both sit at the
    /// creature's position, heading and owner, once, tied to nothing. The body, when there is one, is made after them. The z is
    /// the creature's, one tile over its floor-relative height, as other creature effects.</summary>
    private static void AskDeathEffect(SimulationContext context, string system, CreatureDef creature, CreatureState state, bool frozen)
    {
        if (state.DeathUncounted)
        {
            return;
        }

        ushort effect = frozen ? FrozenBodyExplodeEffect : creature.DeathEffectId;
        if (effect == 0)
        {
            return;
        }

        context.RequestEffect(system, new ViewEffectRequest(new EffectId(effect), state.OwnerPlayerId,
            new FpPosition3(new Fp32(state.PosX), new Fp32(state.PosY), new Fp32(state.PosZ + FloorHeightRules.Ordinary)),
            new Dk2Angle((ushort)state.Heading)));
    }

    /// <summary>The blood pool (<c>0x00487F97</c>-<c>0x00487FFD</c>, KB 00487C70): once the body is made, effect 140 at the x and y of the
    /// dying creature's mesh point 5000 (its head, as last drawn), else its position, with the z of the floor under that point
    /// (<c>0x004545C0</c>), heading the creature's, owner its keeper's, tied to nothing. The view finds the point
    /// (<see cref="EffectPlacement"/>); the request's own position, the creature's with its floor, stands without one.</summary>
    private static void AskBloodPool(SimulationContext context, string system, CreatureState state)
    {
        var floor = new Fp32(FloorHeightRules.At(context.World, context.Database, state.PosX, state.PosY));
        context.RequestEffect(system, new ViewEffectRequest(new EffectId(BloodPoolEffect), state.OwnerPlayerId,
            new FpPosition3(new Fp32(state.PosX), new Fp32(state.PosY), floor), new Dk2Angle((ushort)state.Heading))
        {
            Placement = EffectPlacement.OnCreature(state.Id, EffectPlacement.HeadPoint, EffectPlacementFlags.FloorUnderPoint),
        });
    }

    /// <summary>Effect 140, Blood Pool Effect (<c>0x00487FF8</c>).</summary>
    public const ushort BloodPoolEffect = 140;

    /// <summary>Effect 260, Frozen Body Explode (<c>0x00487EBA</c>).</summary>
    public const ushort FrozenBodyExplodeEffect = 260;

    /// <summary>The hero count of the death bookkeeping (<c>0x0048822F</c>–<c>0x004882DC</c>,
    /// STRONGLY INFERRED): at health 0 or below, the credited player is the victim's health source
    /// (<c>+0x36</c>, <see cref="CreatureState.HealthSourcePlayerId"/>), or when that is 0 the
    /// owner of the first engaged attacker, slot by slot from 0 to 7. The mixed-slot adapter
    /// boundary is recorded in <c>docs/research/functions/00487C70.md</c>. With a credited player, a
    /// <see cref="CreatureState.DeathUncounted"/> victim counts nothing; otherwise an
    /// <c>IsGood</c> victim (definition <c>+0x686</c> bit 8) adds one to that player's
    /// <see cref="PlayerState.HeroesDestroyed"/>, with no owner test. Returns the credited player,
    /// 0 for none. The rest of the tally is <see cref="LevelStatisticsRules.CreditDeath"/>; not
    /// built: the MPD score (game mode 4) and the per-owner kill tally (<c>+0x19E</c>).</summary>
    public static byte CreditHeroKill(WorldState world, CreatureDef creature, CreatureState state)
    {
        if (state.Health > 0)
        {
            return 0;
        }

        byte credited = state.HealthSourcePlayerId;
        if (credited == 0)
        {
            for (int i = 0; i < Combat.CombatRules.Slots; i++)
            {
                int attacker = state.EngagedMelee[i] != 0 ? state.EngagedMelee[i] : state.EngagedRanged[i];
                if (attacker == 0)
                {
                    continue;
                }
                // DK2 reads the slot's thing whatever it is; a creature gone from our list reads as no owner.
                credited = world.CreatureById(attacker)?.OwnerPlayerId ?? 0;
                break;
            }
        }
        LevelStatisticsRules.CreditDeath(world, creature, state, credited);
        if (credited == 0 || state.DeathUncounted)
        {
            return credited;
        }

        if (((creature.Flags & CreatureFlags.IsGood) == CreatureFlags.IsGood) && world.HasPlayer(credited))
        {
            world.Player(credited).HeroesDestroyed++;
        }

        return credited;
    }
}
