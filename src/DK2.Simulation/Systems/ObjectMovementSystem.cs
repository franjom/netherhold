// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Chicken, Rat, Egg, Coop and struck-object handlers share the object's newest-first update order, each
/// followed by the object's physical pass (<see cref="ObjectPhysicsRules"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/prison-rats.md")]
public sealed class ObjectMovementSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "ObjectMovement";
        }
    }

    public void Execute(SimulationContext context)
    {
        if (context.World.Objects.Any(o => o.ObjectTypeId is RatRules.RatObjectId or BatRules.BatObjectId))
        {
            context.Navigation.Refresh();
        }

        for (int i = context.World.Objects.Count - 1; i >= 0; i--)
        {
            ObjectState thing = context.World.Objects[i];
            Process(context, thing);
            // 0x0049BD20: the physical pass follows the process (0x0049BD67), for an object the process left in the world.
            if (thing.LinkWorld is not null && ObjectPhysicsRules.Applies(thing))
            {
                ObjectPhysicsRules.Step(context, thing);
            }
        }
    }

    /// <summary>A Call to Arms flag put down from the hand (<c>0x0049EF90</c>): on open ground it goes back to its recall
    /// (state 13, <c>0x0049F373</c>); on a room with an object state it takes that state (<c>0x004E6CD0</c>), which ends in 0,
    /// and 0 picks the start state 12 again (<c>0x0049EED0</c>). State 4 offers it in a Temple's pool, whoever owns the
    /// Temple; our own takes it at the drop. State 52 would remove it on its owner's Portal centre, where no hand puts it
    /// down (<see cref="HandRules.CanDrop"/>); 3, 5 and 6 pass a flag by.</summary>
    private static bool StepFlag(SimulationContext context, ObjectState flag)
    {
        if (flag.InHand)
        {
            return false;
        }

        byte next;
        switch (flag.ProcessState)
        {
            case HandSystem.FallingObjectProcess:
                TileState tile = context.World.TileAtIndex(flag.TileIndex);
                byte room = LandingProcess(context.Database.RoomByTerrain(tile.TerrainId)?.TypeId);
                next = room != 0 ? room : CallToArmsRules.Activated;
                break;
            case 4 when OfferInPool(context, flag): return true;
            case 3 or 4 or 5 or 6 or 52: next = 0; break;
            case 0: next = context.Database.ObjectById(flag.ObjectTypeId)?.StartState ?? 0; break;
            default: return false;
        }

        flag.ProcessState = next;
        flag.ProcessAgeTicks = 0;
        return true;
    }

    /// <summary>Object state 4 on a pool tile (<c>0x0049F621</c>-<c>0x0049F6AA</c>): the Temple takes the object and answers
    /// its own keeper. No owner is asked.</summary>
    private static bool OfferInPool(SimulationContext context, ObjectState thing)
    {
        WorldState world = context.World;
        int tile = thing.TileIndex;
        if (RoomIndex.RoomAt(world, context.Database, tile) is not { } temple || !TempleStep.InThePool(world, temple, tile))
        {
            return false;
        }

        byte type = thing.ObjectTypeId;
        TempleSacrificeRules.Reconcile(world, context.Database);
        SacrificeResult result = TempleSacrificeRules.OfferObject(world, context.Database, temple, thing, tile);
        HandSystem.EmitSacrifice(context, temple.OwnerPlayerId, "object", type,
            new TilePos(tile % world.Width, tile / world.Width), 0, result);
        return true;
    }

    /// <summary>The object state a room gives what lands in it, 0 for none (room record <c>+0x21</c>, <c>0x004E6CD0</c>).</summary>
    private static byte LandingProcess(RoomTypeId? room)
    {
        return room switch
        {
            RoomTypeId.Treasury or RoomTypeId.DungeonHeart => 5,
            RoomTypeId.Portal or RoomTypeId.HeroPortal => 52,
            RoomTypeId.Hatchery => 6,
            RoomTypeId.Prison => 3,
            RoomTypeId.Temple => 4,
            _ => 0,
        };
    }

    private static void Process(SimulationContext context, ObjectState thing)
    {
        if (thing.ObjectTypeId == CallToArmsRules.ObjectTypeId && StepFlag(context, thing))
        {
            return;
        }

        // Falling process 1 (0x0049EF90) with the fall collapsed: the object has landed. The gold and
        // Chicken arms already ran at the drop; the default arm returns 0, which the dispatcher
        // (0x0049EED0) turns into state 0, so the start state is picked again on the next update.
        if (thing.ProcessState == HandSystem.FallingObjectProcess && !thing.InHand && thing.CarriedByCreatureId < 0)
        {
            thing.ProcessAgeTicks++;
            thing.ProcessState = 0;
            return;
        }
        if (thing.ProcessState == 0 && context.Database.ObjectById(thing.ObjectTypeId) is ObjectDef { IsSpecial: true } definition)
        {
            thing.ProcessState = definition.StartState;
            thing.ProcessAgeTicks = 0;
            return;
        }
        if (thing.ProcessState == SpecialIdleRules.Process)
        {
            SpecialIdleRules.Tick(context, thing);
            return;
        }
        // State 18 (0x004A13F0) is an object process like the others, dispatched by state whatever the type
        // and run in the same pass in thing order (0x0049BD20): its first random(2) falls among the birds' draws (Q803).
        if (thing.ProcessState == ObjectReactionRules.StruckProcess && !thing.InHand && thing.CarriedByCreatureId < 0)
        {
            ObjectReactionRules.Step(context, thing);
        }
        else if (thing.ObjectTypeId is RatRules.RatObjectId or BatRules.BatObjectId)
        {
            RatRules.Tick(context, thing);
        }
        else if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
        {
            ChickenMovementRules.Tick(context, thing);
        }
        else if (thing.ObjectTypeId is HatcheryRules.EggObjectId or HatcheryRules.CoopObjectId)
        {
            HatcherySystem.StepObject(context, thing);
        }
    }
}
