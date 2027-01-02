// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

public enum IdleActionId : byte { None = 0, Held = 18, Sleep = 24, Sulk = 25, TortureWheel = 36, TortureChair = 37, Cheer = 35, Dance = 57, First = 43, Second = 44, ReaperChicken = 45, Stun = 52, GetUp = 53, Collapse = 62, Whip = 63, Knockdown = 64, CasinoSpecial = 65, CasinoHappy = 66, CasinoUnhappy = 67, CasinoStand = 68, Alarm = 79, CryptRest = 80 }

/// <summary>The idle chooser's counted clips and the Reaper's chicken action, polled before
/// state handlers and advanced after them (0x004776C0, 0x00496AA0, ADR-0701).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/idle-action-clock.md")]
internal static class IdleActionRules
{
    private const uint ChickenWorkDelayTicks = 8;
    private const uint SulkDurationTicks = 4;
    private const byte HeldArtSlot = 11;
    private const byte SleepArtSlot = 12;
    /// <summary>Action 25's record names art 9; with a nonzero duration 0x00496700 leaves the install to the chooser.</summary>
    private const byte SulkArtSlot = 9;
    private const uint HeldSoundComparisonNumerator = 20;

    internal static void BeginSleep(SimulationContext context, CreatureState creature)
    {
        ActionAnimationClock.Begin(creature, context.Database.CreatureById(creature.CreatureTypeId), SleepArtSlot, context.Rng);
        creature.IdleAction = IdleActionId.Sleep;
        creature.ActionUntilTick = 0;
        creature.ActionHandlerDone = false;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, nameof(CreatureSleepSystem), creature, (int)IdleActionId.Sleep);
        }
        ThingSoundRules.Request(context, nameof(CreatureSleepSystem), creature, ThingSoundEvent.Sleeping);
        context.IdleActionsPolledThisTick.Add(creature);
    }

    internal static void UpdateHeldState(SimulationContext context, CreatureState creature)
    {
        if (creature.Dk2StateId != HandRules.HeldState || creature.Possessed
            || CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return;
        }
        creature.ActionUntilTick = 0;
        ActionAnimationClock.Begin(creature, context.Database.CreatureById(creature.CreatureTypeId), HeldArtSlot, context.Rng);
        creature.IdleAction = IdleActionId.Held;
        creature.ActionHandlerDone = false;
        context.IdleActionsPolledThisTick.Add(creature);
    }

    internal static void BeginSulk(SimulationContext context, CreatureState creature)
    {
        creature.IdleAction = IdleActionId.Sulk;
        creature.ActionUntilTick = context.Tick.Value + SulkDurationTicks;
        creature.ActionCount = 0;
        creature.ActionHandlerDone = false;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, nameof(SulkRules), creature, (int)IdleActionId.Sulk);
        }
        context.IdleActionsPolledThisTick.Add(creature);
    }
    internal static bool TryBegin(SimulationContext context, CreatureState creature, IdleActionId action)
    {
        int slot = action switch
        {
            IdleActionId.First => 20,
            IdleActionId.Second => 31,
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if (!AnimationTimingRules.ResolvesPresent(definition, slot))
        {
            return false;
        }

        if (creature.IdleAction == IdleActionId.None)
        {
            CreatureStateMachine.EndAction(creature);
        }

        creature.ActionUntilTick = 0;
        ActionAnimationClock.BeginCounted(creature, definition,
            (byte)slot, ActionAnimationClock.SinglePlay, context.Rng);
        creature.IdleAction = action;
        creature.ActionHandlerDone = false;
        context.IdleActionsPolledThisTick.Add(creature);
        return true;
    }

    internal static void Poll(SimulationContext context, CreatureState creature)
    {
        if (creature.IdleAction == IdleActionId.None || !context.IdleActionsPolledThisTick.Add(creature))
        {
            return;
        }

        if (creature.IdleAction == IdleActionId.CryptRest)
        {
            CryptRestActionRules.Poll(context, creature);
            return;
        }
        if (creature.IdleAction == IdleActionId.Whip)
        {
            WhipActionRules.Poll(context, creature);
            return;
        }
        if (CasinoActionRules.IsCasinoAction(creature.IdleAction))
        {
            if (ActionAnimationClock.CountedActionEnded(creature))
            {
                Cancel(creature);
            }
            return;
        }
        if (creature.IdleAction == IdleActionId.Stun)
        {
            StunActionRules.Poll(creature);
            return;
        }

        if (creature.IdleAction is IdleActionId.Knockdown or IdleActionId.GetUp or IdleActionId.Alarm)
        {
            creature.ActionHandlerDone = true;
            if (ActionAnimationClock.PollMode3Animation(creature))
            {
                Cancel(creature);
            }
            return;
        }

        if (creature.IdleAction == IdleActionId.Held)
        {
            PollHeldSound(context, creature);
            return;
        }

        if (creature.IdleAction is IdleActionId.TortureWheel or IdleActionId.TortureChair)
        {
            TortureActionRules.Poll(context, creature);
            return;
        }

        // The runner (0x00496AA0) has no hand test: a lift ends the action earlier, when the pick-up
        // preparation takes state 75 (0x004BFC44), so sulk and sleep need no in-hand arm of their own.
        if (creature.IdleAction == IdleActionId.Sulk)
        {
            // ActionUntilTick holds the start turn plus the record's duration, so the start is recovered from it.
            long started = creature.ActionUntilTick - SulkDurationTicks;
            uint elapsed = unchecked((uint)context.Tick.Value - (uint)started);
            if (elapsed > SulkDurationTicks)
            {
                creature.IdleAction = IdleActionId.None;
                creature.ActionUntilTick = 0;
                creature.ActionCount = 0;
                creature.ActionHandlerDone = false;
                creature.ReaperChickenActionTargetId = 0;
                creature.ReaperChickenActionStart = 0;
            }
            return;
        }

        if (creature.IdleAction == IdleActionId.Sleep)
        {
            if (ActionAnimationClock.CountedActionEnded(creature))
            {
                // Mode 0 clears the action block, retaining the separate looping art and sticky wrap.
                creature.IdleAction = IdleActionId.None;
                creature.ActionUntilTick = 0;
                creature.ActionCount = 0;
                creature.ActionHandlerDone = false;
            }
            return;
        }

        if (creature.IdleAction == IdleActionId.ReaperChicken)
        {
            if (!creature.ActionHandlerDone && ChickenWorkIsDue(creature, context.Tick))
            {
                ObjectState? target = context.World.ObjectById(creature.ReaperChickenActionTargetId);
                if (target is not null)
                {
                    target.Health = 0;
                }
                creature.ActionHandlerDone = true;
            }
        }
        else
        {
            creature.ActionHandlerDone = true;
        }
        bool animationDone = ActionAnimationClock.CountedActionEnded(creature);
        if (creature.InHand || (creature.ActionHandlerDone && animationDone))
        {
            Cancel(creature);
        }
    }

    /// <summary>Action 18's handler (0x00499A40) never completes. Its sound uses the viewer's
    /// last held thing and the unsigned, reversed subtraction from the shared state deadline.</summary>
    private static void PollHeldSound(SimulationContext context, CreatureState creature)
    {
        PlayerId viewer = context.World.LocalPlayerId;
        if (!context.World.HasPlayer(viewer)
            || (creature.ActionAnimationPhase != 0
                && creature.ActionAnimationPreviousPhase <= creature.ActionAnimationPhase))
        {
            return;
        }
        List<HandItem> hand = context.World.Player(viewer).Hand;
        if (hand.Count == 0 || hand[^1].IsObject || hand[^1].Id != creature.Id)
        {
            return;
        }
        CreatureFlags flags = context.Database.CreatureById(creature.CreatureTypeId).Flags;
        if ((flags & (CreatureFlags.IsWorker | CreatureFlags.IsGood)) == CreatureFlags.IsWorker)
        {
            return;
        }
        uint deadlineDifference = unchecked((uint)creature.StateDeadlineTick - (uint)context.Tick.Value);
        ThingSoundRules.Request(context, nameof(HandRules), creature,
            HeldSoundComparisonNumerator / SimulationTiming.OriginalTicksPerGameSecond > deadlineDifference ? ThingSoundEvent.Angry : ThingSoundEvent.Held,
            viewerOnlyFor: viewer);
    }

    /// <summary>0x00498260 compares unsigned turns, with the deadline wrapping near turn 2^32.</summary>
    private static bool ChickenWorkIsDue(CreatureState creature, GameTick now)
    {
        return unchecked((uint)now.Value) > unchecked(creature.ReaperChickenActionStart + ChickenWorkDelayTicks);
    }

    internal static void Advance(SimulationContext context, CreatureState creature)
    {
        if (context.IdleActionsAdvancedThisTick.Contains(creature))
        {
            return;
        }
        // On the chooser's ordinary arm the standing or movement resource is tested before a running action's art
        // overrides it (0x0048C349, 0x0048C41A, 0x0048C4E4): absent, nothing installs or advances. Held (state 76),
        // sulk and the dying arm are chosen by earlier arms; the remaining idle actions' arms are unread.
        if (creature.IdleAction is IdleActionId.Knockdown or IdleActionId.GetUp or IdleActionId.Stun
                or IdleActionId.Whip or IdleActionId.TortureWheel or IdleActionId.TortureChair
                or IdleActionId.CasinoSpecial or IdleActionId.CasinoHappy or IdleActionId.CasinoUnhappy or IdleActionId.CasinoStand
                or IdleActionId.Alarm or IdleActionId.CryptRest or IdleActionId.Cheer or IdleActionId.Dance
            && !LateArtChooser.HasOrdinaryArt(context, creature))
        {
            return;
        }
        bool dyingArt = CollapseActionRules.ChooseArt(context, creature);
        bool ordinaryArt = !dyingArt && LateArtChooser.Choose(context, creature);
        if ((creature.IdleAction == IdleActionId.None && !dyingArt && !ordinaryArt)
            || !context.IdleActionsAdvancedThisTick.Add(creature))
        {
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        // The late chooser (0x0048BE50) installs the sulk art only when another slot is showing; it keeps the
        // same resource and slot once Complete rather than restarting it.
        if (creature.IdleAction == IdleActionId.Sulk && creature.ActionArtSlot != SulkArtSlot)
        {
            ActionAnimationClock.Begin(creature, definition, SulkArtSlot, context.Rng);
        }
        ActionAnimationClock.Advance(creature, definition);
    }

    internal static void Cancel(CreatureState creature)
    {
        if (creature.IdleAction == IdleActionId.None)
        {
            return;
        }

        // EndAction keeps the installed clip (0x00496D20); with no action left, the late chooser (0x0048BE50,
        // LateArtChooser) replaces it with standing or movement art that turn, and the dying arm chooses collapse
        // art. Torture's clip also serves a same-turn restart. The other actions still clear their art: the view
        // draws their creatures' movement itself.
        bool preserveArt = creature.IdleAction is IdleActionId.TortureWheel or IdleActionId.TortureChair
            or IdleActionId.Stun or IdleActionId.GetUp or IdleActionId.Collapse or IdleActionId.Whip or IdleActionId.Knockdown or IdleActionId.Alarm or IdleActionId.CryptRest
            or IdleActionId.Cheer or IdleActionId.Dance || CasinoActionRules.IsCasinoAction(creature.IdleAction);
        creature.LateChooserOwnsArt = preserveArt && creature.IdleAction != IdleActionId.Collapse;
        creature.IdleAction = IdleActionId.None;
        creature.WhipActionTargetTag = NativeCreatureTag.None.Value;
        creature.WhipActionStartedTick = GameTick.Zero;
        creature.WhipAnimationDone = false;
        creature.TortureActionStartedTick = GameTick.Zero;
        creature.CryptRestActionTick = GameTick.Zero;
        creature.ReaperChickenActionTargetId = 0;
        creature.ReaperChickenActionStart = 0;
        if (preserveArt)
        {
            creature.ActionCount = 0;
            creature.ActionUntilTick = 0;
            creature.ActionHandlerDone = false;
        }
        else
        {
            ActionAnimationClock.Clear(creature);
        }
    }
}
