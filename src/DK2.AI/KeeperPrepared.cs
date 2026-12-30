// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Simulation;

namespace DK2.AI;

/// <summary>A creature as DK2 sees it after an earlier step of the same turn lifted it. DK2's moves happen at
/// once; ours are commands for the next tick, and the view still shows the creature where it stood.</summary>
internal static class KeeperPrepared
{
    /// <summary>The state an earlier step left it in: landing (76) when the hand took and dropped it, still 75
    /// when the hand refused it; its own when no step lifted it.</summary>
    public static int StateOf(KeeperCreatureView creature, HashSet<int> prepared)
    {
        return !prepared.Contains(creature.Id) ? creature.StateId
            : creature.CanPickUp ? DropLandingRules.LandingState : KeeperTrainingStep.PreparedState;
    }

    /// <summary>The creature with that state. One landing is refused by the permission
    /// (<c>0x0048E6F6</c>) and has just been put down.</summary>
    public static KeeperCreatureView Seen(KeeperCreatureView creature, HashSet<int> prepared)
    {
        if (!prepared.Contains(creature.Id))
        {
            return creature;
        }

        int state = StateOf(creature, prepared);
        creature = creature with { StateId = state, ResolvedStateId = state };
        return state == DropLandingRules.LandingState
            ? creature with { PickupPermitted = false, LastDroppedCounter = 0 }
            : creature;
    }
}
