// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>Book subset of004B7830's second class2 walk: health-zero books survive updates, then leave.
/// Other object kinds retain their existing cleanup paths; this is not the complete generic sweep.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/specials.md#library-storage-hashsave608")]
public sealed class LibraryBookRemovalSystem : ISimulationSystem
{
    private readonly List<int> _dead;

    public LibraryBookRemovalSystem()
    {
        _dead = [];
    }

    public string Name { get { return "LibraryBookRemoval"; } }

    public void Execute(SimulationContext context)
    {
        _dead.Clear();
        for (int i = context.World.Objects.Count - 1; i >= 0; i--)
        {
            ObjectState thing = context.World.Objects[i];
            if (thing.ObjectTypeId == ResearchTreeRules.BookObjectTypeId && thing.Health <= 0)
            {
                _dead.Add(thing.Id);
            }
        }
        foreach (int id in _dead)
        {
            context.World.RemoveObject(id);
        }
    }
}
