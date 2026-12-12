// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Heart object removal's hand cleanup (0x0049B5E0, 0x004DA715), after the creature
/// removal walk and before the rooms and keeper verdict. The killing blow already stamped the turn.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/heart-destruction.md")]
public sealed class HeartDestructionSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "heart destruction";
        }
    }

    public void Execute(SimulationContext context)
    {
        IReadOnlyList<PlayerId> order = context.World.ActivePlayerOrder;
        for (int i = 0; i < order.Count; i++)
        {
            PlayerId id = order[i];
            ref PlayerState player = ref context.World.Player(id);
            if (PlayerIds.IsKeeper(id.Value) && !player.HeartRuined && player.HeartHealth == 0
                && player.HeartDiedTick == context.Tick)
            {
                HandSystem.DropAllOnHeartLoss(context, id);
                LevelStatisticsRules.CreditHeartDestroyed(context.World, id, new PlayerId(player.KilledByPlayerId));
            }
        }
    }

    internal static bool KilledInHand(WorldState world, CreatureState creature)
    {
        var dropper = new PlayerId(creature.LandingDropperPlayerId);
        return creature.Health <= 0 && creature.CorpseSuppressed && PlayerIds.IsKeeper(dropper.Value)
            && world.HasPlayer(dropper)
            && world.Player(dropper).HeartHealth == 0
            && world.Player(dropper).HeartDiedTick.Value == creature.DroppedTick;
    }
}
