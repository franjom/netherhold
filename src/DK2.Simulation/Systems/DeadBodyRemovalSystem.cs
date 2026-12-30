// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The thing pass's second walk over the body list (class 6, <c>0x004B787D</c>-<c>0x004B78B9</c>), after every class's
/// updates and the removals of the classes before it: a body Raise Dead ran out this turn goes through its destruction
/// (<c>0x004B1070</c>, Q2466), the newest first as in <see cref="DeadBodySystem"/>. A body that rots away ends in
/// <see cref="CreatureHealthSystem"/> instead (Q1310).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004B7830.md")]
public sealed class DeadBodyRemovalSystem : ISimulationSystem
{
    private const string SystemName = "DeadBodyRemoval";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        if (context.HealthZeroedThisTick.Count == 0)
        {
            return;
        }

        // Gather first: a destruction removes the body, and a burial can add a Vampire.
        List<CreatureState>? bodies = null;
        foreach (CreatureState creature in context.World.Creatures)
        {
            if (CreatureDeathRules.IsCorpse(creature) && context.HealthZeroedThisTick.Contains(creature)
                && CreatureDeathRules.BodyWindowElapsed(context.Database, creature))
            {
                (bodies ??= []).Add(creature);
            }
        }

        if (bodies is null)
        {
            return;
        }

        bodies.Sort(DeadBodySystem.NewestFirst);
        foreach (CreatureState body in bodies)
        {
            CreatureHealthSystem.DestroyBody(context, SystemName, body, "raised_body_gone");
        }
    }
}
