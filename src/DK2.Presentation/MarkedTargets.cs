// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Combat;

namespace DK2.Presentation;

/// <summary>The places the world's six marked-target slots point the viewer to, read alike by the minimap's rings
/// (<c>0x0041E32F</c>-<c>0x0041E44D</c>) and the direction icons (<c>0x0041F600</c>). A keeper counts while it still plays and
/// the viewer has explored its Heart's middle tile; a creature counts once it has been seen
/// (<see cref="CreatureState.SeenOnExploredGround"/>), then wherever it goes, explored or not.</summary>
public static class MarkedTargets
{
    /// <summary>Fills <paramref name="output"/> with one point a slot, in slot order; a target in two slots comes twice.</summary>
    public static void Capture(WorldState world, GameDatabase database, PlayerId viewer, List<FpPosition3> output)
    {
        output.Clear();
        IReadOnlyList<HeroSlot> slots = world.HeroSlots;
        for (int i = 0; i < slots.Count; i++)
        {
            HeroSlot slot = slots[i];
            if (slot.Kind == HeroSlotKind.Creature)
            {
                // A second slot of a creature that died still names it, but not its body: DK2 wants thing kind 0 (0x0041E41E, 0x0041F7F1).
                if (world.CreatureById(slot.CreatureId) is CreatureState creature && creature.SeenOnExploredGround
                    && !CreatureDeathRules.IsCorpse(creature))
                {
                    output.Add(new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(creature.PosZ)));
                }
            }
            else if (slot.Kind == HeroSlotKind.Keeper)
            {
                AddHeart(world, database, viewer, new PlayerId(slot.KeeperId), output);
            }
        }
    }

    private static void AddHeart(WorldState world, GameDatabase database, PlayerId viewer, PlayerId keeper, List<FpPosition3> output)
    {
        if (!world.HasPlayer(keeper) || world.Player(keeper).Status != PlayerStatus.Playing)
        {
            return;
        }

        int heart = HeartSites.PositionOf(world, database, keeper);
        if (heart < 0 || (world.FogOfWarEnabled && !world.TileAtIndex(heart).IsExploredBy(viewer)))
        {
            return;
        }

        output.Add(new FpPosition3(new Fp32(CreatureState.CentreOf(heart % world.Width)),
            new Fp32(CreatureState.CentreOf(heart / world.Width)), new Fp32(0)));
    }
}
