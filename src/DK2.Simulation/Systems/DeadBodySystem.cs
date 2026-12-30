// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The dead bodies' turn in the thing pass: the body list (class 6) is walked after the action points (5) and before the
/// effect generators (7). Only the sink arms of <c>DeadBody_Update</c> (<c>0x004B12D0</c>) run here, because one of them draws the
/// world stream (<c>0x004E8430</c>); the flies, the buzz and the lifetime stay in <see cref="CreatureHealthSystem"/>. The linker
/// (<c>0x004B4A10</c>) puts each new body at the list's head, so the newest body updates first: ours orders by
/// <see cref="CreatureState.CorpseSequence"/>, not by creature id.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004B12D0.md")]
public sealed class DeadBodySystem : ISimulationSystem
{
    private const string SystemName = "DeadBody";

    [ThreadStatic] private static List<CreatureState>? s_bodies;

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        List<CreatureState> bodies = s_bodies ??= [];
        bodies.Clear();
        foreach (CreatureState creature in context.World.Creatures)
        {
            if (CreatureDeathRules.IsCorpse(creature))
            {
                bodies.Add(creature);
            }
        }

        if (bodies.Count > 1)
        {
            bodies.Sort(NewestFirst);
        }

        foreach (CreatureState body in bodies)
        {
            CorpseSinkRules.Update(context, body);
        }

        bodies.Clear();
    }

    internal static int NewestFirst(CreatureState a, CreatureState b)
    {
        return b.CorpseSequence != a.CorpseSequence ? b.CorpseSequence.CompareTo(a.CorpseSequence) : b.Id.CompareTo(a.Id);
    }
}
