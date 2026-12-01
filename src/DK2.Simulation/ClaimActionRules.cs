// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

public enum ClaimActionKind : byte { None = 0, Claim = 4, AttackFloor = 5, PossessedAttackFloor = 6, RepairWall = 8, AttackWall = 9, ConvertRoom = 10, AttackRoom = 11 }

/// <summary>The independent action point and completion state of actions 4, 5, 6, 8, 9, 10 and 11.</summary>
public struct ClaimActionState
{
    public ClaimActionKind Kind;
    public TilePos Target;
    public bool AnimationComplete;
    public bool OwnsClip;
}

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/imp-claim-action-clock.md")]
internal static class ClaimActionRules
{
    private const byte ArtSlot = 13;
    private const byte RoomAttackArtSlot = 5;
    private const byte RepairArtSlot = 12;
    private const int RoomAttackAction = 11;
    private static readonly TileWorkSystem Work = new TileWorkSystem();

    internal static bool UsesClock(CreatureState creature, CreatureDef definition)
    {
        return creature.TargetTileIndex >= 0 && IsFamily(creature.TargetWork)
        && creature.Dk2StateId == ImpStates.For(creature.TargetWork).Work
        && (creature.TargetWork == TileWorkKind.RepairWall || ActionAnimationClock.CanPlay(definition, ArtSlot));
    }

    internal static bool IsFamily(TileWorkKind kind)
    {
        return kind is TileWorkKind.Claim or TileWorkKind.AttackTile or TileWorkKind.ConvertRoom or TileWorkKind.RepairWall;
    }

    internal static void Begin(SimulationContext context, CreatureState creature, CreatureDef definition, TilePos target)
    {
        CreatureStateMachine.EndAction(creature);
        ActionAnimationClock.Begin(creature, definition,
            creature.TargetWork == TileWorkKind.RepairWall ? RepairArtSlot : ArtSlot, context.Rng);
        ClaimActionKind kind = creature.TargetWork switch
        {
            TileWorkKind.Claim => ClaimActionKind.Claim,
            TileWorkKind.AttackTile => ClaimActionKind.AttackFloor,
            TileWorkKind.ConvertRoom => ClaimActionKind.ConvertRoom,
            TileWorkKind.RepairWall => ClaimActionKind.RepairWall,
            _ => throw new InvalidOperationException("Not a claim-family action."),
        };
        creature.ClaimAction = new ClaimActionState { Kind = kind, Target = target, OwnsClip = true };
        creature.ActionHandlerDone = false;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, "ImpTask", creature, (int)kind);
        }
    }

    internal static void BeginRoomAttack(SimulationContext context, CreatureState creature, bool counted)
    {
        CreatureStateMachine.EndAction(creature);
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if (counted)
        {
            ActionAnimationClock.BeginCounted(creature, definition, RoomAttackArtSlot, ActionAnimationClock.SinglePlay, context.Rng);
        }
        else
        {
            ActionAnimationClock.Begin(creature, definition, RoomAttackArtSlot, context.Rng);
        }
        creature.ClaimAction = new ClaimActionState { Kind = ClaimActionKind.AttackRoom, Target = creature.Tile, OwnsClip = true };
        creature.ActionHandlerDone = false;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, "Hero", creature, RoomAttackAction);
        }
    }

    /// <summary>Action 6 saves the packet's floor point and begins slot 13 even when its art is absent.
    /// Its mode-0 callback (0x004977F0) ends independently of the clip.</summary>
    internal static void BeginPossessedFloorAttack(SimulationContext context, CreatureState creature, TilePos target)
    {
        CreatureStateMachine.EndAction(creature);
        ActionAnimationClock.Begin(creature, context.Database.CreatureById(creature.CreatureTypeId), ArtSlot, context.Rng);
        creature.ClaimAction = new ClaimActionState { Kind = ClaimActionKind.PossessedAttackFloor, Target = target, OwnsClip = true };
        creature.ActionHandlerDone = false;
        creature.ActionUntilTick = 0;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, "possession", creature, (int)ClaimActionKind.PossessedAttackFloor);
        }
    }

    /// <summary>Action 9 begins through 0x00496980 and 0x00496700, which never refuse for absent art: a creature
    /// without slot 5 still starts the action, with a zero-rate Complete clip, and state 185 keeps its target.</summary>
    internal static void BeginWallAttack(SimulationContext context, CreatureState creature, TilePos target)
    {
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        CreatureStateMachine.EndAction(creature);
        ActionAnimationClock.Begin(creature, definition, RoomAttackArtSlot, context.Rng);
        creature.ClaimAction = new ClaimActionState { Kind = ClaimActionKind.AttackWall, Target = target, OwnsClip = true };
        creature.ActionHandlerDone = false;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, "WallAttack", creature, (int)ClaimActionKind.AttackWall);
        }
    }

    internal static void Poll(SimulationContext context, CreatureState creature)
    {
        if (creature.ClaimAction.Kind == ClaimActionKind.None || !context.ClaimActionsPolledThisTick.Add(creature))
        {
            return;
        }

        ClaimActionState action = creature.ClaimAction;
        if (action.Kind == ClaimActionKind.PossessedAttackFloor)
        {
            // The callback rechecks the saved target, including its failure cleanup, once.
            if (context.World.Contains(action.Target))
            {
                context.World.QueueWork(new TileWorkOrder(context.World.TileIndex(action.Target), TileWorkKind.AttackTile,
                    creature.OwnerPlayerId, creature.Id, Strike: TileWorkStrike.NoExperience | TileWorkStrike.ClearsWorkerTile));
                Work.Execute(context);
            }
            Cancel(creature);
            return;
        }
        if (!creature.ActionHandlerDone && action.Kind == ClaimActionKind.RepairWall)
        {
            RepairStrikeRules.Poll(context, creature, action.Target);
        }
        else if (!creature.ActionHandlerDone && action.Kind == ClaimActionKind.AttackWall)
        {
            PollWallAttack(context, creature, action.Target);
        }
        else if (!creature.ActionHandlerDone)
        {
            if (action.Kind == ClaimActionKind.AttackRoom && creature.OwnerPlayerId == PlayerIds.Good)
            {
                CreatureExperienceSystem.AwardWork(context, creature);
            }
            if (Workable(context, creature, action))
            {
                int multiplier = action.Kind is ClaimActionKind.ConvertRoom or ClaimActionKind.AttackRoom ? 1
                    : PossessionRules.PossessedMultiplier(context.Database, creature,
                        context.Database.CreatureById(creature.CreatureTypeId));
                context.World.QueueWork(new TileWorkOrder(action.Target.Y * context.World.Width + action.Target.X,
                    WorkKind(action.Kind), creature.OwnerPlayerId, creature.Id, multiplier,
                    action.Kind == ClaimActionKind.AttackRoom ? TileWorkStrike.NoExperience : default));
                Work.Execute(context);
            }
            if (Workable(context, creature, action)
                || (action.Kind == ClaimActionKind.AttackRoom
                    && context.Database.RoomByTerrain(context.World.Tile(action.Target).TerrainId) is not null))
            {
                creature.ActionHandlerDone = action.Kind != ClaimActionKind.Claim;
            }
            else
            {
                creature.ActionAnimationFlags |= ActionAnimationFlags.Stop;
                ActionAnimationFlags terminal = ActionAnimationFlags.Complete;
                if (action.Kind is ClaimActionKind.ConvertRoom or ClaimActionKind.AttackRoom)
                {
                    terminal |= ActionAnimationFlags.Wrapped;
                }

                creature.ActionHandlerDone = (creature.ActionAnimationFlags & terminal) != 0;
            }
        }
        PollAnimation(creature);
        if (creature.ActionHandlerDone && creature.ClaimAction.AnimationComplete)
        {
            Cancel(creature);
        }
    }

    /// <summary>Action 9 (0x00498BB0) applies one strike while its animation runs independently.
    /// A vanished target stops the clip and keeps the handler busy until either cycle flag is set.</summary>
    private static void PollWallAttack(SimulationContext context, CreatureState creature, TilePos target)
    {
        if (!WallAttackRules.IsAttackableWall(context, target))
        {
            const ActionAnimationFlags cycle = ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped;
            bool beforeCycle = (creature.ActionAnimationFlags & cycle) == 0;
            creature.ActionAnimationFlags |= ActionAnimationFlags.Stop;
            creature.ActionHandlerDone = !beforeCycle;
            return;
        }
        context.World.QueueWork(new TileWorkOrder(context.World.TileIndex(target), TileWorkKind.DigEnemyWall,
            creature.OwnerPlayerId, creature.Id, Strike: TileWorkStrike.WallAttack | TileWorkStrike.NoExperience));
        Work.Execute(context);
        creature.ActionHandlerDone = true;
    }

    private static void PollAnimation(CreatureState creature)
    {
        if (creature.ClaimAction.AnimationComplete)
        {
            return;
        }

        if (creature.ActionAnimationRate == 0)
        {
            creature.ClaimAction.AnimationComplete = true;
        }

        const ActionAnimationFlags cycle = ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped;
        if ((creature.ActionAnimationFlags & cycle) == 0)
        {
            return;
        }

        if (creature.ActionCount == 0)
        {
            creature.ClaimAction.AnimationComplete = true;
        }
        else if (creature.ActionCount == 1)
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
                creature.ActionAnimationFlags &= ~cycle;
            }
        }
    }

    private static TileWorkKind WorkKind(ClaimActionKind kind)
    {
        return kind switch
        {
            ClaimActionKind.Claim => TileWorkKind.Claim,
            ClaimActionKind.AttackFloor => TileWorkKind.AttackTile,
            ClaimActionKind.ConvertRoom => TileWorkKind.ConvertRoom,
            ClaimActionKind.AttackRoom => TileWorkKind.AttackRoom,
            _ => throw new InvalidOperationException("No claim action is running."),
        };
    }

    private static bool Workable(SimulationContext context, CreatureState creature, ClaimActionState action)
    {
        return context.World.Contains(action.Target)
        && (action.Kind == ClaimActionKind.Claim
            ? TileWorkRules.IsClaimablePath(context.Database, context.World.Tile(action.Target))
            : TileWorkRules.Applies(context.World, context.Database, context.World.Tile(action.Target),
                WorkKind(action.Kind), creature.OwnerPlayerId));
    }

    internal static void Advance(SimulationContext context, CreatureState creature)
    {
        if (!creature.ClaimAction.OwnsClip || !context.ClaimActionsAdvancedThisTick.Add(creature))
        {
            return;
        }
        // Unpossessed work states can retain the clip between actions. Possession's late chooser
        // replaces art after the action ends even when an old AI work state remains (0x0048BE50).
        // A floor attack followed by the claim entry also gets a fresh clip (ADR-0746).
        bool sameJob = !creature.Possessed && creature.TargetTileIndex >= 0 && IsFamily(creature.TargetWork)
            && creature.Dk2StateId == ImpStates.For(creature.TargetWork).Work;
        if (creature.ClaimAction.Kind == ClaimActionKind.None && !sameJob)
        {
            if (creature.ActionArtSlot == ArtSlot || creature.ActionArtSlot == RoomAttackArtSlot
                || creature.ActionArtSlot == RepairArtSlot)
            {
                ActionAnimationClock.Clear(creature);
            }

            creature.ClaimAction = default;
        }
        else if (!StatusEffectRules.IsFrozen(creature))
        {
            ActionAnimationClock.Advance(creature, context.Database.CreatureById(creature.CreatureTypeId));
        }
    }

    internal static void Cancel(CreatureState creature)
    {
        if (!creature.ClaimAction.OwnsClip)
        {
            return;
        }

        creature.ClaimAction = new ClaimActionState { OwnsClip = true };
        creature.ActionHandlerDone = false;
        creature.ActionCount = 0;
    }
}
