// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Systems;

/// <summary>The creature update's seen flag (<c>0x0048A17D</c>-<c>0x0048A19A</c>): a creature whose update began on
/// another tile than its previous position's (<c>0x00488F61</c>), when the tile it began on is explored, is marked
/// seen, whether or not a slot names it. After the state handlers and before the mover and the creature's own sight.
/// DK2's explored bit (tile <c>+9</c> bit <c>0x20</c>) belongs to the machine's local player alone
/// (fog-reveal-sources.md), so ours asks <see cref="WorldState.LocalPlayerId"/>, not every keeper.</summary>
/// <remarks>DK2 has no test for a held creature or a corpse here. Ours skips both: neither walks, a corpse has left its slot,
/// and a dropped creature starts with its previous position on the drop point.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00488930.md")]
public sealed class SeenOnExploredGroundStep : ICreatureUpdateStep
{
    public string Name
    {
        get
        {
            return "seen on explored ground";
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        if (creature.SeenOnExploredGround || HandRules.IsHeld(creature) || CreatureDeathRules.IsCorpse(creature))
        {
            return;
        }

        // The copy taken this update is the position it began at.
        (int lastX, int lastY) = creature.TileEntryLastPos;
        var tile = new TilePos(creature.LastPosX >> 12, creature.LastPosY >> 12);
        if (tile == new TilePos(lastX >> 12, lastY >> 12))
        {
            return;
        }

        WorldState world = context.World;
        creature.SeenOnExploredGround = world.Contains(tile)
            && (!world.FogOfWarEnabled || world.Tile(tile).IsExploredBy(world.LocalPlayerId));
    }
}
