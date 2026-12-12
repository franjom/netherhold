// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The modeled arms of Object_ReactToSlap (0x0049C2A0). The Hero Lair selector's
/// creature walk is unbuilt: its creature runtime eligibility flag is not represented.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/call-to-arms.md")]
public static class ObjectSlapRules
{
    private const int KnockbackForce = 4 * Fp32.One;
    private const byte BoulderType = 74, HeroLevelSelectorType = 130;
    private const byte FallingState = 1, SlappedState = 2, SelectorSlappedState = 55;

    public static void React(SimulationContext context, ObjectState thing, Dk2Angle angle)
    {
        const string system = "Hand";
        ThingSoundRules.Request(context, system, thing, ThingSoundEvent.ObjectSlapped);
        context.World.Player(thing.OwnerPlayerId).SlapCount++;
        if (thing.ProcessState == FallingState)
        {
            return;
        }

        if (thing.ObjectTypeId == CallToArmsRules.ObjectTypeId)
        {
            if (thing.ProcessState is CallToArmsRules.Releasing or CallToArmsRules.Activating
                or CallToArmsRules.Faded or CallToArmsRules.Fading || thing.ProcessEnding)
            {
                return;
            }
            AddImpulse(thing, angle);
            thing.Heading = (angle.Value - 1024) & 2047;
            thing.ProcessEnding = true;
            CallToArmsRules.RemoveSlapped(context, system, thing);
            return;
        }
        if (thing.ObjectTypeId == BoulderType)
        {
            thing.RollX = AlongHeading(TrapRules.Sine(angle.Value), Fp32.One);
            thing.RollY = -AlongHeading(TrapRules.Cosine(angle.Value), Fp32.One);
            thing.Heading = angle.Value;
            context.Database.Variables.TryGet(VariableTypeId.BoulderSlapDamage, out int damage);
            if (context.Database.ObjectById(thing.ObjectTypeId) is ObjectDef boulder
                && (boulder.Flags & ObjectFlags.Damageable) != 0)
            {
                thing.Health -= (ushort)damage;
            }
            return;
        }
        if (thing.ObjectTypeId == HeroLevelSelectorType)
        {
            thing.ProcessState = SelectorSlappedState;
            return;
        }

        AddImpulse(thing, angle);
        thing.ProcessState = SlappedState;
        ObjectDef? definition = context.Database.ObjectById(thing.ObjectTypeId);
        if (definition is null)
        {
            return;
        }
        if (definition.ReaperEncounterEffectId != 0)
        {
            context.RequestEffect(system, new ViewEffectRequest(new EffectId(definition.ReaperEncounterEffectId),
                thing.OwnerPlayerId, ThingSoundRules.PointOf(context, thing), new Dk2Angle((ushort)thing.Heading)));
        }
        if ((definition.Flags & ObjectFlags.DieWhenSlapped) != 0)
        {
            context.World.RemoveObject(thing.Id);
        }
    }

    private static void AddImpulse(ObjectState thing, Dk2Angle angle)
    {
        thing.PhysicalVelocityX += AlongHeading(TrapRules.Sine(angle.Value), KnockbackForce);
        thing.PhysicalVelocityY -= AlongHeading(TrapRules.Cosine(angle.Value), KnockbackForce);
    }

    private static int AlongHeading(int component, int magnitude)
    {
        return (int)(((long)component * magnitude) >> TrapRules.SineFractionBits);
    }
}
