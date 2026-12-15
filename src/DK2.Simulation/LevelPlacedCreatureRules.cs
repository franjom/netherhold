// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hand-drop-landing.md")]
public static class LevelPlacedCreatureRules
{
    public const byte PlacedAsDropped = 0x40;

    /// <summary>The placed-creature loaders' tail (<c>0x0052040F</c>, <c>0x0052086C</c>, <c>0x00520B6B</c>):
    /// a creature whose record sets <see cref="CreatureDeathRules.ArrivesCollapsedFlag"/> is laid down as
    /// the level starts. DK2 does it as each is loaded; ours once the trigger roots are attached, so
    /// its "created" event comes first. HYPOTHESIS that the order shows nowhere: no shipped record sets the bit.</summary>
    internal static void LayDownCollapsed(SimulationContext context)
    {
        // A creature that dies instantly leaves the list here.
        foreach (CreatureState creature in context.World.Creatures.ToArray())
        {
            if ((creature.Flags & CreatureDeathRules.ArrivesCollapsedFlag) != 0 && !CreatureDeathRules.IsDying(creature))
            {
                CreatureHealthSystem.ArriveCollapsed(context, creature);
            }
        }
    }

    internal static void Land(SimulationContext context)
    {
        if (context.Tick.Value != 0)
        {
            return;
        }

        WorldState world = context.World;
        foreach (CreatureState creature in world.Creatures)
        {
            if ((creature.Flags & PlacedAsDropped) == 0 || creature.Dk2StateId != DropLandingRules.LandingState
                || HandRules.IsHeld(creature) || !world.Contains(creature.Tile))
            {
                continue;
            }

            int here = creature.Tile.Y * world.Width + creature.Tile.X;
            RoomInstance? room = RoomIndex.RoomAt(world, context.Database, here);
            CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle);
            if (CreatureDeathRules.IsDown(creature))
            {
                continue;
            }

            creature.DroppedOnARoom = room is not null;
            CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
            bool enemyRoom = room is not null && room.OwnerPlayerId != creature.OwnerPlayerId
                && room.OwnerPlayerId != PlayerIds.Neutral;
            bool keeperWorker = PlayerIds.IsKeeper(creature.OwnerPlayerId)
                && (definition.Flags & CreatureFlags.IsWorker) != 0;
            if ((enemyRoom || !keeperWorker) && room?.Definition.TypeId == RoomTypeId.Prison
                && AutoFurnitureRules.IsFloorSlot(world, room, here))
            {
                creature.PrisonOwnerPlayerId = room.OwnerPlayerId;
                CreatureStateMachine.TrySetState(context.Hooks, creature, PrisonRules.AdmittedState);
                CreatureStateMachine.TrySetState(context.Hooks, creature, PrisonRules.DecidingState);
            }
            else if ((!keeperWorker || enemyRoom) && room?.Definition.TypeId == RoomTypeId.TortureChamber
                && (room.OwnerPlayerId == creature.OwnerPlayerId
                    ? TortureRules.TryStrapOwn(context.Hooks, creature, here)
                    : TortureRules.TryStrap(context.Hooks, creature, room.OwnerPlayerId, here)))
            {
                continue;
            }
            else
            {
                if (keeperWorker && context.DropCombat.TryAcquire(context, creature, definition))
                {
                    continue;
                }

                if (keeperWorker && room?.Definition.TypeId == RoomTypeId.TortureChamber
                    && room.OwnerPlayerId == creature.OwnerPlayerId
                    && TortureRules.TryStrapOwn(context.Hooks, creature, here))
                {
                    continue;
                }

                if (!keeperWorker && room?.Definition.TypeId == RoomTypeId.Portal
                    && LeavingRules.IsDropCentre(world, context.Database, creature.Tile, creature.OwnerPlayerId))
                {
                    DropLandingRules.AfterGettingUp(context, "LevelStart", creature, definition);
                    continue;
                }
                if (keeperWorker && definition.CreatureId != CombatRules.ImpCreatureTypeId
                    && LeavingRules.IsDropCentre(world, context.Database, creature.Tile, creature.OwnerPlayerId))
                {
                    StateShadow.Move(context, "LevelStart", creature, LeavingRules.PortalDropState);
                    continue;
                }
                if (keeperWorker)
                {
                    CreatureStateMachine.TrySetState(context.Hooks, creature, ImpStates.AfterDrop);
                }
                else if (!Combat.StatusEffectRules.StunOnLanding(context, creature, definition))
                {
                    DropLandingRules.AfterGettingUp(context, "LevelStart", creature, definition);
                }
            }
        }
    }
}
