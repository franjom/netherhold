// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-reaper.md")]
public static partial class ReaperRules
{
    public const byte SpellId = 5;
    public const byte OneShotSpellId = 14;
    public const byte ProcessType = 33;
    public const int ArrivingState = 235;
    public const int MaterializingState = 236;
    public const int GreetingState = 237;
    public const int DepartingState = 242;
    /// <summary>Action 46's art, the roar (keeper-spell-reaper.md §1); a creature without it plays art 8.</summary>
    public const int RoarArt = 35;
    /// <summary>Effect 122, Horny Smoke, made as state 242 starts (<c>0x00474D5D</c>).</summary>
    public const ushort DepartSmokeEffect = 122;

    public static CreatureState? OwnedReaper(WorldState world, GameDatabase database, in PlayerState player)
    {
        foreach (CreatureState creature in world.CreatureOwnershipOrder)
        {
            if (CreatureStateMachine.HasState(creature) && creature.OwnerPlayerId == player.PlayerId
                && ((database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny))
            {
                return creature;
            }
        }

        return null;
    }

    public static int UpkeepPerSecond(WorldState world, GameDatabase database, in PlayerState player)
    {
        CreatureState? reaper = OwnedReaper(world, database, player);
        uint turn = unchecked((uint)(world.CurrentTick.Value + 1));
        if (player.Status != PlayerStatus.Playing || reaper is null || reaper.IsOneShotReaper
            || reaper.Dk2StateId is 235 or 237 or 242 || reaper.HornyTick >= turn)
        {
            return 0;
        }

        return database.KeeperSpellById(SpellId)?.ManaUpkeepPerSecond ?? 0;
    }

    public static bool AfterPayment(SimulationContext context, in PlayerState player)
    {
        int upkeep = UpkeepPerSecond(context.World, context.Database, player);
        if (upkeep == 0 || player.Mana >= upkeep)
        {
            return false;
        }

        Depart(context, OwnedReaper(context.World, context.Database, player)!);
        context.Emit("reaper", "unaffordable", $"player={player.PlayerId} upkeep={upkeep} mana={player.Mana}");
        return true;
    }

    public static void Depart(SimulationContext context, CreatureState reaper)
    {
        EnterState(context, reaper, ReaperState.Departing);
        reaper.ReaperCanAcquireFight = reaper.ReaperIsAttackable = false;
        reaper.StopMoving();
    }

    public static void AdvanceTimer(SimulationContext context, CreatureState reaper, CreatureDef definition)
    {
        if (CreatureStateMachine.HasState(reaper) && ((definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny)
            && reaper.ReaperTicks != 0 && --reaper.ReaperTicks == 0)
        {
            Depart(context, reaper);
        }
    }

    /// <summary>One creature's Reaper states 235-237 and 242, in its update.</summary>
    public static void RunLifecycle(SimulationContext context, CreatureState reaper)
    {
        if (reaper.Dk2StateId is not (ArrivingState or MaterializingState or GreetingState or DepartingState))
        {
            return;
        }

        uint age = ++reaper.ReaperStateAgeTicks;
        switch (reaper.Dk2StateId)
        {
            case ArrivingState:
                reaper.ReaperComplete = false;
                if (age == 1 || age >= 12)
                {
                    // 0x004747BA: the arrival sound, in the update that enters 236.
                    ThingSoundRules.Request(context, "reaper", reaper, ThingSoundEvent.ReaperArrived);
                    EnterState(context, reaper, ReaperState.Materializing);
                }
                break;
            case MaterializingState:
                if (age == 1)
                {
                    reaper.ReaperAlpha = 0;
                }

                if (reaper.ReaperAlpha == byte.MaxValue)
                {
                    EnterState(context, reaper, ReaperState.Greeting);
                }
                else
                {
                    reaper.ReaperAlpha = (byte)Math.Min(byte.MaxValue, reaper.ReaperAlpha + 32);
                }

                break;
            case GreetingState:
                if (age == 1)
                {
                    BeginAction(context, reaper);
                }
                else if (context.Tick.Value >= reaper.ActionUntilTick)
                {
                    reaper.ReaperActionId = 0;
                    reaper.ReaperCanAcquireFight = reaper.ReaperIsAttackable = true;
                    EnterState(context, reaper, ReaperState.Idle);
                }
                break;
            case DepartingState:
                if (age == 1 && reaper.ReaperActionId != 47)
                {
                    BeginAction(context, reaper);
                }

                // 0x00474D3B-0x00474D5F: at age 1, whether or not the pickup's action 47 still runs, effect 122 (Horny Smoke,
                // then 125's sparkles) at the Reaper's point, its owner's, heading 0: the smoke it leaves in.
                if (age == 1)
                {
                    context.RequestEffect("reaper", new ViewEffectRequest(new EffectId(DepartSmokeEffect), reaper.OwnerPlayerId,
                        new FpPosition3(new Fp32(reaper.PosX), new Fp32(reaper.PosY), new Fp32(0)), default));
                }

                if (age >= 6 * SimulationTiming.OriginalTicksPerGameSecond)
                {
                    reaper.ReaperAlpha = (byte)Math.Max(0, reaper.ReaperAlpha - 32);
                    if (reaper.ReaperAlpha == 0)
                    {
                        reaper.Health = 0;
                    }
                }
                break;
        }
    }

    public static void RemoveDeparted(SimulationContext context)
    {
        for (int i = context.World.Creatures.Count - 1; i >= 0; i--)
        {
            CreatureState reaper = context.World.Creatures[i];
            if (reaper.Dk2StateId == DepartingState && reaper.ReaperAlpha == 0 && reaper.Health == 0)
            {
                context.Emit("reaper", "departed", $"creature={reaper.Id} player={reaper.OwnerPlayerId}");
                CreatureHealthSystem.EndWithoutBody(context, "reaper", reaper); // 0x00474DB3, 0x00474DBF
            }
        }
    }

    private static void BeginAction(SimulationContext context, CreatureState reaper)
    {
        CreatureDef definition = context.Database.CreatureById(reaper.CreatureTypeId);
        CreatureAnimationTiming animation = AnimationTimingRules.SlotOrFallback(
            definition.ReaperSummonAnimation, definition.ReaperSummonFallbackAnimation);
        reaper.ReaperActionId = 46;
        reaper.ActionUntilTick = context.Tick.Value + AnimationTimingRules.FirstCycleHoldTicks(animation);
        if (animation.ResourceType is not (1 or 3))
        {
            reaper.ReaperAlpha = byte.MaxValue;
        }
    }

    /// <summary>How long action 46, the roar, holds: one first cycle of art 35 or its fallback 8.</summary>
    internal static int SummonHoldTicks(CreatureDef definition)
    {
        return AnimationTimingRules.FirstCycleHoldTicks(
        AnimationTimingRules.SlotOrFallback(definition.ReaperSummonAnimation, definition.ReaperSummonFallbackAnimation));
    }

    public static void Create(SimulationContext context, ShotState shot)
    {
        int targetLevel = shot.Data1 == 0 ? 10 : context.Database.Level?.OneShotReaperLevel ?? -1;
        if (targetLevel < 0)
        {
            return;
        }

        WorldState world = context.World;
        var at = new TilePos(shot.PosX >> 12, shot.PosY >> 12);
        context.Navigation.Refresh();
        if (!world.Contains(at) || (context.Navigation.NavByte(at.X, at.Y) & 8) != 0)
        {
            return;
        }

        CreatureDef? definition = ReaperDefinition(context.Database);
        if (definition is null || !world.HasPlayer(shot.OwnerPlayerId))
        {
            return;
        }

        CreatureState? reaper = world.TrySpawnCreature(context.Database, definition.CreatureId, shot.OwnerPlayerId, at);
        if (reaper is null)
        {
            return;
        }

        reaper.PosX = reaper.LastPosX = shot.PosX;
        reaper.PosY = reaper.LastPosY = shot.PosY;
        EnterState(context, reaper, ReaperState.Arriving);
        if (shot.Data1 != 0)
        {
            reaper.ReaperTicks = unchecked((ushort)(shot.Data1 * SimulationTiming.OriginalTicksPerGameSecond));
            reaper.IsOneShotReaper = true;
        }
        for (int level = 1; level < targetLevel; level++)
        {
            CreatureLevelRules.LevelUp(context.Hooks, definition, reaper);
        }

        reaper.ReaperCanAcquireFight = reaper.ReaperIsAttackable = false;
        reaper.HornyTick = unchecked((uint)(context.Tick.Value + 1 + 50 * SimulationTiming.OriginalTicksPerGameSecond));
        context.Emit("reaper", "created", $"creature={reaper.Id} player={reaper.OwnerPlayerId} level={reaper.Level}");
    }

    private static void EnterState(SimulationContext context, CreatureState reaper, ReaperState state)
    {
        if (reaper.InHand)
        {
            return;
        }

        if (CreatureStateMachine.TrySetState(context.Hooks, reaper, (int)state, context.Tick.Value))
        {
            reaper.ReaperStateAgeTicks = 0;
        }
    }

    internal static CreatureDef? ReaperDefinition(GameDatabase database)
    {
        foreach (CreatureDef candidate in database.Creatures.Values)
        {
            byte id = ((candidate.Flags & CreatureFlags.IsUnique) == CreatureFlags.IsUnique)
                ? checked((byte)candidate.UniqueBaseCreatureId) : candidate.CreatureId;
            if (database.Creatures.TryGetValue(id, out CreatureDef? definition)
                && ((definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny))
            {
                return definition;
            }
        }
        return null;
    }

    private enum ReaperState : ushort
    {
        Arriving = ArrivingState, Materializing = MaterializingState, Greeting = GreetingState,
        Idle = Systems.CreatureJobSystem.HornyIdleState, Departing = DepartingState,
    }
}
