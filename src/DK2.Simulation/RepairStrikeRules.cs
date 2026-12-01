// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>Action 8's callback (0x00497AC0), polled before the fight scan independently of state 24.
/// It awards experience before one strike; a finished or invalid target stops the clip and waits
/// for a cycle flag. Its owner/health test (0x004540D0) deliberately differs from the job's test.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00497AC0.md")]
internal static class RepairStrikeRules
{
    private static readonly TileWorkSystem Work = new TileWorkSystem();

    internal static void Poll(SimulationContext context, CreatureState creature, TilePos target)
    {
        if (NeedsRepair(context, creature, target))
        {
            CreatureExperienceSystem.AwardWork(context, creature);
            context.World.QueueWork(new TileWorkOrder(context.World.TileIndex(target), TileWorkKind.RepairWall,
                creature.OwnerPlayerId, creature.Id, Strike: TileWorkStrike.RepairAction | TileWorkStrike.NoExperience));
            Work.Execute(context);
        }
        if (NeedsRepair(context, creature, target))
        {
            creature.ActionHandlerDone = true;
            return;
        }
        const ActionAnimationFlags cycle = ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped;
        creature.ActionHandlerDone = (creature.ActionAnimationFlags & cycle) != 0;
        creature.ActionAnimationFlags |= ActionAnimationFlags.Stop;
    }

    private static bool NeedsRepair(SimulationContext context, CreatureState creature, TilePos target)
    {
        return context.World.Contains(target)
            && TileWorkRules.NeedsRepair(context.Database, context.World.Tile(target), creature.OwnerPlayerId);
    }
}
