// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Action63: one play of art32 and an independent delayed effect callback (0x00499C20).</summary>
internal static class WhipActionRules
{
    internal const byte WhipArtSlot = 32;
    private const uint EffectDelayTicks = 5;
    private const byte StandingArtSlot = 39;
    private const byte WalkingArtSlot = 1;
    private const byte RunningArtSlot = 2;
    private const byte ShufflingArtSlot = 38;
    private const byte DrunkenArtSlot = 34;
    private const byte EnemyFloorArtSlot = 40;
    private static readonly EffectId WhipEffect = new EffectId(237);

    internal static void Begin(SimulationContext context, CreatureState creature, NativeCreatureTag victim)
    {
        CreatureStateMachine.EndActionKeepingArt(creature);
        ActionAnimationClock.BeginCounted(creature, context.Database.CreatureById(creature.CreatureTypeId),
            WhipArtSlot, ActionAnimationClock.SinglePlay, context.Rng);
        creature.IdleAction = IdleActionId.Whip;
        creature.WhipActionTargetTag = victim.Value;
        creature.WhipActionStartedTick = context.Tick;
        creature.WhipAnimationDone = false;
        creature.ActionHandlerDone = false;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, nameof(WhipActionRules), creature, (int)IdleActionId.Whip);
        }
        context.IdleActionsPolledThisTick.Add(creature);
    }

    internal static void Poll(SimulationContext context, CreatureState creature)
    {
        if (!creature.ActionHandlerDone && EffectIsDue(creature.WhipActionStartedTick, context.Tick))
        {
            CreatureState? victim = VictimInSlot(context.World, new NativeCreatureTag(creature.WhipActionTargetTag));
            if (victim is not null && CombatPitRules.IsOnTheMap(victim))
            {
                context.RequestEffect(nameof(WhipActionRules), new ViewEffectRequest(WhipEffect, creature.OwnerPlayerId,
                    new FpPosition3(new Fp32(victim.PosX), new Fp32(victim.PosY), new Fp32(victim.PosZ)),
                    new Dk2Angle((ushort)creature.Heading)));
                context.Emit(nameof(WhipActionRules), "whipped", $"creature={creature.Id} victim={victim.Id} effect=0xED");
            }
            creature.ActionHandlerDone = true;
        }
        if (!creature.WhipAnimationDone)
        {
            creature.WhipAnimationDone = ActionAnimationClock.PollMode3Animation(creature);
        }
        if (creature.ActionHandlerDone && creature.WhipAnimationDone)
        {
            IdleActionRules.Cancel(creature);
        }
    }

    /// <summary>The ordinary late chooser replaces orphaned whip art immediately. Movement rate scaling remains
    /// the shared clock's normal scalar, rather than the native virtual speed scalar (0x0048BE50).</summary>
    internal static bool ChooseArt(SimulationContext context, CreatureState creature)
    {
        if (creature.ActionArtSlot != WhipArtSlot || CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return false;
        }
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        bool stationary = creature.Body.Vel.X == 0 && creature.Body.Vel.Y == 0;
        bool drunken = creature.DrunkTicks > 0;
        byte slot;
        if (stationary && creature.SpeedMode != CreatureSpeedMode.Shuffle)
        {
            slot = StandingArtSlot;
        }
        else if (creature.SpeedMode == CreatureSpeedMode.Run)
        {
            slot = drunken ? DrunkenArtSlot : RunningArtSlot;
        }
        else if (creature.SpeedMode == CreatureSpeedMode.Shuffle)
        {
            slot = drunken ? DrunkenArtSlot : ShufflingArtSlot;
        }
        else
        {
            slot = drunken ? DrunkenArtSlot : WalkingArtSlot;
            if (AnimationTimingRules.HasArt(definition, EnemyFloorArtSlot)
                && context.World.Tile(creature.Tile).OwnerPlayerId != creature.OwnerPlayerId)
            {
                slot = EnemyFloorArtSlot;
            }
        }
        ActionAnimationClock.ChooseImmediateArt(creature, definition, slot, context.Rng);
        return true;
    }

    private static CreatureState? VictimInSlot(WorldState world, NativeCreatureTag target)
    {
        if (target == NativeCreatureTag.None)
        {
            return null;
        }
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.NativeSlotTag == target.Value)
            {
                return creature;
            }
        }
        return null;
    }

    /// <summary>DK2-056: the unsigned start+5 deadline wraps at turn2^32; preserve its early or never-due callback.</summary>
    private static bool EffectIsDue(GameTick started, GameTick now)
    {
        return unchecked((uint)now.Value) > unchecked((uint)started.Value + EffectDelayTicks);
    }
}
