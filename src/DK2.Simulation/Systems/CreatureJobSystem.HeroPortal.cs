// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

public sealed partial class CreatureJobSystem
{
    private const int RawPositionHeightLimit = 3 * Fp32.One - FloorHeightRules.Ordinary;
    private const int RawPositionOverflowHeight = 2 * Fp32.One - FloorHeightRules.Ordinary;

    /// <summary>Hero Portal handlers 0x00462730, 0x004627E0 and 0x00462840: rise, step out,
    /// then attempt the shared lair path. Raw steps retain the steering body.</summary>
    private void HeroPortalArrival(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        switch (creature.Dk2StateId)
        {
            case PortalRules.HeroPortalRisingState:
                int nextZ = creature.PosZ + PortalRules.HeroPortalStep;
                if (nextZ < 0)
                {
                    creature.PosZ = nextZ;
                    return;
                }
                CreaturePhysicsRules.SetHeight(context.World, context.Database, creature, 0);
                if (CreatureStateMachine.TrySetState(context.Hooks, creature, PortalRules.HeroPortalExitingState, context.Tick.Value))
                {
                    creature.HeroPortalExitY = creature.Tile.Y * Fp32.One + Fp32.One + Fp32.One / 2;
                    creature.OverlayStateScratch(0xA7, sizeof(int), creature.HeroPortalExitY);
                }
                else
                {
                    StateShadow.ToIdle(context, SystemName, creature);
                }
                return;
            case PortalRules.HeroPortalExitingState:
                int nextY = creature.PosY + PortalRules.HeroPortalStep;
                if (nextY < creature.HeroPortalExitY)
                {
                    creature.PosY = nextY;
                    // The raw setter's upper cap, without its normal counterpart's floor clamp (0x004B5350).
                    if (creature.PosZ > RawPositionHeightLimit)
                    {
                        creature.PosZ = RawPositionOverflowHeight;
                    }
                    return;
                }
                if (!CreatureStateMachine.TrySetState(context.Hooks, creature, PortalRules.HeroPortalLairState, context.Tick.Value))
                {
                    StateShadow.ToIdle(context, SystemName, creature);
                }
                return;
            case PortalRules.HeroPortalLairState:
                if (!_seeker.TryGoForALair(context, SystemName, creature, definition))
                {
                    StateShadow.ToIdle(context, SystemName, creature);
                }
                return;
        }
    }
}
