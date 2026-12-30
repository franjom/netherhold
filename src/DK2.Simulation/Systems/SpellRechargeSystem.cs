// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Every turn of a keeper's frame, after its mana (<c>0x004BB586</c>) and before its hand (<c>0x004BB60D</c>): a spell
/// it cannot pay for does not recharge (<see cref="KeeperSpellRules.HoldUnaffordableRecharges"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004BB2A0.md")]
public sealed class SpellRechargeSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "SpellRecharge";
        }
    }

    public void Execute(SimulationContext context)
    {
        uint turn = ManaRemovalLifecycle.Turn(context.Tick);
        foreach (PlayerId id in context.World.ActivePlayerOrder)
        {
            ref PlayerState player = ref context.World.Player(id);
            if (PlayerIds.IsKeeper(id.Value) && KeeperServiceRules.CanRun(player))
            {
                KeeperSpellRules.HoldUnaffordableRecharges(context.Database, player, turn);
            }
        }
    }
}
