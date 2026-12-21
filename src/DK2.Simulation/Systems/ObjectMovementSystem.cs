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
        if (context.World.Objects.Any(o => o.ObjectTypeId == RatRules.RatObjectId))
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

    private static void Process(SimulationContext context, ObjectState thing)
    {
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
        else if (thing.ObjectTypeId == RatRules.RatObjectId)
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
