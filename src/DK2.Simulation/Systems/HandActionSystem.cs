// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Completes prepared pickups in the late keeper phase, after creatures and before construction.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hand-pickup-turn.md")]
public sealed class HandActionSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "HandAction";
        }
    }

    public void Execute(SimulationContext context)
    {
        WorldState world = context.World;
        IReadOnlyList<PlayerId> players = world.ActivePlayerOrder;
        for (int i = 0; i < players.Count; i++)
        {
            PlayerId id = players[i];
            if (!PlayerIds.IsKeeper(id.Value))
            {
                continue;
            }
            ref PlayerState keeper = ref world.Player(id);
            if (keeper.KilledByPlayerId == PlayerIds.Unowned || keeper.KeeperFrameAfterDefeat)
            {
                HandSystem.AdvanceTimedPickup(context, id);
            }
        }
    }
}
