// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>The personal-bed room job (0x00482EF0) and its standing handler (0x00482F80).</summary>
public static class SulkRules
{
    public const int SulkingState = 85;
    private const int WanderRadius = 2 * Fp32.One / 5;

    public static bool Arm(SimulationContext context, string system, CreatureState creature)
    {
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        CreatureStateCategory category = CreatureStateTable.Get(creature.Dk2StateId).Category;
        if (category == CreatureStateCategory.Movement)
        {
            category = CreatureStateTable.Get(creature.UtilityNewState).Category;
        }
        if (category == CreatureStateCategory.Combat || CallToArmsRules.IsOn(context.World, creature.OwnerPlayerId)
            || definition.TimeSleep == 0
            || LairRules.BedOf(context.World, context.Database, creature) is not ObjectState bed
            || RoomIndex.RoomAt(context.World, context.Database, bed.TileIndex) is not RoomInstance room)
        {
            return false;
        }
        if (!StealGoldRules.ToRoom(context, system, creature, room, SulkingState, MoveOptions.Spot))
        {
            RoomNeedRules.Post(context, new PlayerId(creature.OwnerPlayerId), PlayerMessageKind.RoomUnreachable, RoomTypeId.Lair);
            return false;
        }
        creature.CurrentJob = JobType.Sulk;
        return true;
    }

    public static bool Turn(SimulationContext context, CreatureState creature)
    {
        if (context.Tick.Value == creature.StateEnteredTick)
        {
            // The built job-15 callers are choosers or another state handler; their new
            // controller starts on the following turn, after native Age increments.
            return true;
        }
        bool firstTurn = context.Tick.Value - creature.StateEnteredTick == 1;
        if (firstTurn)
        {
            creature.SulkCountdownTicks = unchecked((byte)((context.Rng.NextInt(4) + 5) * SimulationTiming.OriginalTicksPerGameSecond));
            creature.SulkTargetHeading = 0;
        }
        if (!CreatureCurrentAction.IsRunning(creature, context.Tick)
            && (firstTurn || creature.SulkCountdownTicks % SimulationTiming.TicksFromSeconds(4) == 0))
        {
            IdleActionRules.BeginSulk(context, creature);
            ThingSoundRules.Request(context, nameof(SulkRules), creature, ThingSoundEvent.Sulking);
        }
        if (creature.SulkCountdownTicks % SimulationTiming.TicksFromSeconds(2) == 0 && creature.SulkTargetHeading == 0)
        {
            creature.SulkTargetHeading = (unchecked((ushort)creature.Heading) + context.Rng.NextInt(Bearing.Turn / 4)) & Bearing.Mask;
        }
        if (creature.SulkTargetHeading != 0)
        {
            int heading = unchecked((ushort)creature.Heading);
            int remaining = Bearing.TurnToward(ref heading, creature.SulkTargetHeading,
                SimulationTiming.TurnRatePerTick(context.Database.CreatureById(creature.CreatureTypeId)));
            creature.Heading = heading;
            if (remaining == 0)
            {
                creature.SulkTargetHeading = 0;
            }
        }
        if (creature.SulkCountdownTicks != 0)
        {
            creature.SulkCountdownTicks--;
            return true;
        }
        CreatureStateMachine.EndAction(creature);
        if (LairRules.BedOf(context.World, context.Database, creature) is not ObjectState bed)
        {
            return true;
        }
        int angle = context.Rng.NextInt(Bearing.Turn);
        FpPosition3 position = ThingSoundRules.PointOf(context, bed);
        int x = position.X.Raw + (int)(((long)TrapRules.Cosine(angle) * WanderRadius) >> 16);
        int y = position.Y.Raw + (int)(((long)TrapRules.Sine(angle) * WanderRadius) >> 16);
        if (!context.Navigation.TryRouteToStance(creature, x, y, MoveOptions.Spot))
        {
            return false;
        }
        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, SulkingState);
        return true;
    }

    /// <summary>Category 10's pre-dispatch arm (0x0047AC70): the absolute-second heal and
    /// treatment calm, then continue only while bucket 5 is nonzero.</summary>
    public static bool UpdateCategory(SimulationContext context, CreatureState creature)
    {
        if (context.Tick.Value % SimulationTiming.OriginalTicksPerGameSecond == 0)
        {
            CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
            if (creature.Health > 0)
            {
                int healing = unchecked((short)context.Database[VariableTypeId.ModifyHealthOfCreatureInLairPerSecond]);
                healing = Math.Min(healing, CreatureHealthRules.MaxHealth(context.Database, definition, creature) - creature.Health);
                CreatureHealthRules.Apply(context.Database, definition, creature, healing, creature.OwnerPlayerId);
            }
            CreatureAngerRules.Apply(context.World, definition, creature, AngerBucket.Treatment,
                unchecked((short)context.Database[VariableTypeId.ModifyAngerOfCreatureInLairPerSecond]), AngerComplaint.NoLair);
        }
        return creature.Anger.Treatment != 0;
    }
}
