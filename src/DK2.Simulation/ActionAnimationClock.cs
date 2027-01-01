// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The animation flags a creature's action clock keeps (DK2's animation object +0xAD,
/// creature +0xF1).</summary>
[Flags]
public enum ActionAnimationFlags : byte
{
    None = 0,
    Loop = 1,
    Complete = 2,
    /// <summary>Set by a Main wrap; the counted runner may consume this cycle flag
    /// (<c>0x00496AA0</c>).</summary>
    Wrapped = 4,
    /// <summary>The handler's stop request: Main does not wrap again but runs into End.</summary>
    Stop = 8,
    InStart = 16,
    InEnd = 32,
    /// <summary>The install swapped in the definition's alternate clip (bit 6, <c>0x004B37D0</c>).</summary>
    Alternate = 64,
}

/// <summary>The shared animation/count clock for null-handler actions in modes 0 and 3, kept rather than
/// reconstructed: phase and rate in 1/4096 of a segment, advanced once a turn (animation-clock.md).
/// Install is <c>0x004B37D0</c> with <c>0x004B41E0</c>'s rate, the advance <c>0x004B3C10</c>, and
/// <see cref="Begin"/> the keep-or-install test of <c>0x00496700</c>. The queued resource, the
/// alternate rate and the walk scalar are not modelled: no action built on it uses them.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/animation-clock.md")]
public static class ActionAnimationClock
{
    private const int One = 4096;
    private const byte AnimatedResourceType = 6;

    /// <summary>Art flags that make an install flip a coin on the simulation stream (<c>0x004B37D0</c>
    /// tests <c>flags &amp; 0xFC00</c>); of them, <c>0x400</c> lets a 1 swap in the alternate clip.</summary>
    private const uint DrawFlags = 0xFC00;
    private const uint AlternateFlag = 0x400;

    /// <summary>An action that plays <paramref name="slot"/> begins: the running clip is kept when it
    /// is the same slot and has not finished a non-looping play, otherwise installed fresh. Its play
    /// count is 0, the looping action of <c>0x00496980</c>.</summary>
    public static void Begin(CreatureState creature, CreatureDef definition, byte slot, SimRandom rng)
    {
        PossessionAbilityRules.CancelPrayer(creature);
        PossessedMeleeRules.Cancel(creature);
        creature.PossessedMelee = default;
        PossessedExcavationRules.Cancel(creature);
        creature.PossessedExcavation = default;
        ReinforcementActionRules.Cancel(creature);
        ClaimActionRules.Cancel(creature);
        creature.ClaimAction = default;
        creature.Tunnel.Digging = false;
        creature.LateChooserOwnsArt = false;
        ActionAnimationFlags flags = creature.ActionAnimationFlags;
        bool finished = (flags & (ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped)) != 0
            && (flags & ActionAnimationFlags.Loop) == 0;
        creature.ActionCount = 0;
        if (creature.ActionArtSlot == slot && !finished)
        {
            return;
        }

        Install(creature, definition, slot, rng);
    }

    /// <summary>The count every single-play caller passes to <c>0x004969D0</c>.</summary>
    public const byte SinglePlay = 1;

    /// <summary>A counted action begins (<c>0x004969D0</c>): keep or install as <see cref="Begin"/>,
    /// then hold <paramref name="plays"/> + 1 in the count. Signed-byte counts below two clear the loop bit;
    /// larger counts retain it for the runner (<see cref="CountedActionEnded"/>).</summary>
    public static void BeginCounted(CreatureState creature, CreatureDef definition, byte slot, byte plays, SimRandom rng)
    {
        Begin(creature, definition, slot, rng);
        StoreCount(creature, plays);
    }

    /// <summary>The counted wrapper's stores after a successful common begin (<c>0x004969D0</c>): <paramref name="plays"/> + 1
    /// in the count, and signed-byte counts below two clear the loop bit. A begin with its own sound
    /// between install and these stores (the Casino's) calls this after the sound.</summary>
    internal static void StoreCount(CreatureState creature, byte plays)
    {
        creature.ActionCount = unchecked((byte)(plays + 1));
        if (unchecked((sbyte)plays) < 2)
        {
            creature.ActionAnimationFlags &= ~ActionAnimationFlags.Loop;
        }
    }

    /// <summary>The shared null-handler poll (<c>0x00496AA0</c>, modes 0 and 3): it ends
    /// when the rate is 0, or when the clip has wrapped or completed with the count at 0; a wrapped
    /// or completed clip updates the count and cycle flags using the runner's 0/1/other branches.</summary>
    public static bool CountedActionEnded(CreatureState creature)
    {
        if (creature.ActionAnimationRate == 0)
        {
            return true;
        }

        return PollCountedCycle(creature);
    }

    /// <summary>Mode3 in <c>0x00496AA0</c> latches a stopped clip and still processes its cycle flags
    /// on that poll. Its caller skips later animation polls once this completion is latched.</summary>
    internal static bool PollMode3Animation(CreatureState creature)
    {
        bool stopped = creature.ActionAnimationRate == 0;
        bool cycleEnded = PollCountedCycle(creature);
        return stopped || cycleEnded;
    }

    private static bool PollCountedCycle(CreatureState creature)
    {
        if ((creature.ActionAnimationFlags & (ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped)) == 0)
        {
            return false;
        }

        if (creature.ActionCount == 0)
        {
            return true;
        }

        if (creature.ActionCount == 1)
        {
            if ((creature.ActionAnimationFlags & ActionAnimationFlags.Complete) != 0)
            {
                creature.ActionCount = byte.MaxValue;
            }
        }
        else
        {
            creature.ActionCount--;
            if (creature.ActionCount == 1)
            {
                creature.ActionAnimationFlags &= ~ActionAnimationFlags.Loop;
            }
            else
            {
                creature.ActionAnimationFlags &= ~(ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped);
            }
        }
        return false;
    }

    /// <summary>The clip the creature is playing: its slot's, or the alternate swapped in at install.</summary>
    public static CreatureAnimationTiming ArtOf(CreatureState creature, CreatureDef definition)
    {
        return (creature.ActionAnimationFlags & ActionAnimationFlags.Alternate) != 0
            ? definition.AlternateArt
            : definition.ArtSlot(AnimationTimingRules.ResolveArtSlot(definition, creature.ActionArtSlot));
    }

    /// <summary>Whether a beginning action's own sound plays (<c>0x00496700</c>, <c>0x00496865</c>-<c>0x004968AC</c>):
    /// when the clip's current phase (<c>+0xD8</c>) is 0 or not ahead of its previous phase (<c>+0xD4</c>), so a
    /// fresh or just-wrapped clip sounds and one already part-way through a retained play does not.</summary>
    public static bool BeginSoundDue(CreatureState creature)
    {
        return creature.ActionAnimationPhase == 0 || creature.ActionAnimationPreviousPhase >= creature.ActionAnimationPhase;
    }

    /// <summary>Whether <paramref name="slot"/> has the data the clock needs.</summary>
    public static bool CanPlay(CreatureDef definition, int slot)
    {
        CreatureAnimationTiming art = definition.ArtSlot(slot);
        return art.ResourceType != 0 && art.FrameCount != 0 && art.FramesPerSecond != 0;
    }

    /// <summary>No action plays: the chooser puts the standing or walking clip on, which clears
    /// every action flag (<c>0x0048BE50</c>).</summary>
    public static void Clear(CreatureState creature)
    {
        creature.LateChooserOwnsArt = false;
        creature.ActionArtSlot = 0;
        creature.ActionAnimationPhase = 0;
        creature.ActionAnimationPreviousPhase = 0;
        creature.ActionAnimationRate = 0;
        creature.ActionAnimationFlags = ActionAnimationFlags.None;
        creature.ActionHandlerDone = false;
        creature.ActionCount = 0;
    }

    /// <summary>The animation half of the runner's completion test (<c>0x00496AA0</c>).</summary>
    public static bool AnimationDone(CreatureState creature)
    {
        return creature.ActionAnimationRate == 0
        || (creature.ActionAnimationFlags & (ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped)) != 0;
    }

    /// <summary>One turn of <c>0x004B3C10</c>; its caller <c>0x004B3AD0</c> skips nonanimated resources.</summary>
    public static void Advance(CreatureState creature, CreatureDef definition)
    {
        if (creature.ActionArtSlot == 0)
        {
            return;
        }

        CreatureAnimationTiming currentArt = ArtOf(creature, definition);
        if (currentArt.ResourceType != AnimatedResourceType)
        {
            return;
        }

        CreatureAnimationTiming art = creature.ActionAnimationRate == 0
            || (creature.ActionAnimationFlags & ActionAnimationFlags.Complete) != 0
            ? default : currentArt;
        AdvanceResolved(creature, art);
    }

    internal static void AdvanceResolved(CreatureState creature, CreatureAnimationTiming art)
    {
        ActionAnimationFlags flags = creature.ActionAnimationFlags;
        if ((flags & ActionAnimationFlags.Complete) != 0)
        {
            creature.ActionAnimationPhase = One;
            creature.ActionAnimationPreviousPhase = One;
            creature.ActionAnimationRate = 0;
            return;
        }
        if (creature.ActionAnimationRate == 0)
        {
            return;
        }

        creature.ActionAnimationPreviousPhase = creature.ActionAnimationPhase;
        int phase = creature.ActionAnimationPhase + creature.ActionAnimationRate;
        if (phase < One)
        {
            creature.ActionAnimationPhase = phase;
            return;
        }

        int main = AnimationTimingRules.Duration(art.FrameCount, art.FramesPerSecond);
        bool hasEnd = (art.Flags & CreatureAnimationFlags.EndSegment) != 0 && art.EndSegmentFrames != 0;
        int end = hasEnd ? AnimationTimingRules.Duration(art.EndSegmentFrames, art.FramesPerSecond) : 0;

        if ((flags & ActionAnimationFlags.InEnd) != 0)
        {
            Finish(creature, flags);
            return;
        }

        if ((flags & ActionAnimationFlags.InStart) != 0)
        {
            int start = AnimationTimingRules.Duration(art.StartSegmentFrames, art.FramesPerSecond);
            flags &= ~ActionAnimationFlags.InStart;
            phase = AnimationTimingRules.Carry(phase - One, start, main);
            creature.ActionAnimationRate = AnimationTimingRules.AdvanceRate(main);
            if (phase > One && hasEnd)
            {
                flags |= ActionAnimationFlags.InEnd;
                phase = AnimationTimingRules.Carry(phase - One, main, end);
                creature.ActionAnimationRate = AnimationTimingRules.AdvanceRate(end);
            }
            creature.ActionAnimationPhase = Math.Min(phase, One);
            creature.ActionAnimationFlags = flags;
            return;
        }

        if ((flags & ActionAnimationFlags.Loop) != 0 && (flags & ActionAnimationFlags.Stop) == 0)
        {
            creature.ActionAnimationPhase = phase - One;
            creature.ActionAnimationFlags = flags | ActionAnimationFlags.Wrapped;
            return;
        }

        if (hasEnd)
        {
            creature.ActionAnimationPhase = Math.Min(One, AnimationTimingRules.Carry(phase - One, main, end));
            creature.ActionAnimationRate = AnimationTimingRules.AdvanceRate(end);
            creature.ActionAnimationFlags = flags | ActionAnimationFlags.InEnd;
            return;
        }

        Finish(creature, flags);
    }

    private static void Finish(CreatureState creature, ActionAnimationFlags flags)
    {
        creature.ActionAnimationPhase = One;
        creature.ActionAnimationFlags = flags | ActionAnimationFlags.Complete;
    }

    /// <summary>The late chooser keeps the installed slot or replaces completed art (0x0048BE50).
    /// An unfinished different slot remains until completion; the general pending-resource queue is not modelled.</summary>
    internal static void ChooseCompletedArt(CreatureState creature, CreatureDef definition, byte slot, SimRandom rng)
    {
        if (creature.ActionArtSlot != slot
            && (creature.ActionArtSlot == 0 || (creature.ActionAnimationFlags & ActionAnimationFlags.Complete) != 0))
        {
            Install(creature, definition, slot, rng);
        }
    }

    /// <summary>The ordinary chooser installs a different requested slot immediately (0x0048BE50).</summary>
    internal static void ChooseImmediateArt(CreatureState creature, CreatureDef definition, byte slot, SimRandom rng)
    {
        if (creature.ActionArtSlot != slot)
        {
            Install(creature, definition, slot, rng);
        }
    }

    private static void Install(CreatureState creature, CreatureDef definition, byte slot, SimRandom rng)
    {
        CreatureAnimationTiming art = definition.ArtSlot(AnimationTimingRules.ResolveArtSlot(definition, slot));
        bool alternate = false;
        if (((uint)art.Flags & DrawFlags) != 0 && rng.NextInt(2) == 1 && ((uint)art.Flags & AlternateFlag) != 0)
        {
            art = definition.AlternateArt;
            alternate = true;
        }
        bool hasStart = (art.Flags & CreatureAnimationFlags.StartSegment) != 0 && art.StartSegmentFrames != 0;
        int frames = hasStart ? art.StartSegmentFrames : art.FrameCount;
        creature.ActionArtSlot = slot;
        creature.ActionAnimationPhase = 0;
        creature.ActionAnimationPreviousPhase = 0;
        // Missing/non-type-6 art keeps rate zero; the action runner observes completion at its next poll.
        creature.ActionAnimationRate = art.ResourceType != AnimatedResourceType || frames == 0 || art.FramesPerSecond == 0
            ? 0
            : AnimationTimingRules.AdvanceRate(AnimationTimingRules.Duration(frames, art.FramesPerSecond));
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop
            | (art.ResourceType != AnimatedResourceType ? ActionAnimationFlags.Complete : ActionAnimationFlags.None)
            | (hasStart ? ActionAnimationFlags.InStart : ActionAnimationFlags.None)
            | (alternate ? ActionAnimationFlags.Alternate : ActionAnimationFlags.None);
    }
}
