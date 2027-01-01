// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Navigation;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>A creature that cannot walk on lava leaves it: the creature update asks for state 243
/// (<c>0x00489887</c>-<c>0x004898AB</c>), 243 (<c>0x004819E0</c>) walks to the nearest tile off the lava,
/// and 244 (<c>0x00481C90</c>) ends the walk.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004819E0.md")]
public static class LavaEscapeRules
{
    /// <summary>State 243: looks for a tile off the lava.</summary>
    public const int LeavingState = 243;

    /// <summary>State 244, resumed at the end of 243's walk.</summary>
    public const int OffLavaState = 244;

    /// <summary>The creature update's request, every turn its update began on lava. A flyer is asked too: the
    /// block tests <c>CanWalkOnLava</c> alone. <c>SetState</c> refuses a creature in the hand
    /// (<c>0x00476D5A</c>) and one whose state does not admit the move (a prisoner, one carried by a possessor).</summary>
    /// <remarks>A suspected DK2 defect, DK2-281, kept (ADR-0783): only state 244 clears <see cref="CreatureState.LeavingLava"/>, so a
    /// creature whose walk was broken off on the way is never asked again, until some later walk ends in 244.</remarks>
    public static void Ask(SimulationContext context, CreatureState creature)
    {
        if (!context.World.Contains(context.UpdateStartTile))
        {
            return;
        }

        TerrainDef terrain = context.Database.TerrainById(context.UpdateStartTerrainId);
        if (creature.LeavingLava || creature.InHand || !CreatureStateMachine.HasState(creature)
            || !terrain.IsLava || terrain.IsWater)   // 0x00489714, 0x0048984C: bit 8 set and bit 7 clear
        {
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if ((definition.Flags & CreatureFlags.CanWalkOnLava) != 0
            || CreatureDeathRules.HasDyingBit(context.World, context.Database, definition, creature))
        {
            return;
        }

        CreatureStateMachine.TrySetState(context.Hooks, creature, LeavingState, context.Tick.Value);
    }

    /// <summary>The dispatcher's turn for 243, 244 and the walk between them. False when the creature is in
    /// none of them.</summary>
    public static bool Dispatch(SimulationContext context, string system, CreatureState creature)
    {
        if (StateShadow.IsTravelling(creature))
        {
            if (creature.UtilityNewState != OffLavaState)
            {
                return false;
            }

            if (!creature.HasRoute)
            {
                creature.StopMoving();
                StateShadow.Arrive(context, system, creature);
            }

            return true;
        }

        bool stays;
        switch (creature.Dk2StateId)
        {
            case LeavingState: stays = Leave(context, system, creature); break;
            case OffLavaState: stays = Arrived(context, creature); break;
            default: return false;
        }

        if (!stays)
        {
            StateShadow.ToIdle(context, system, creature);
        }

        return true;
    }

    /// <summary>State 243: the walk to the centre of the tile found, resuming 244 with options 0. False with no
    /// tile, one on the map's row or column 0 (<c>0x00481C15</c>-<c>0x00481C1F</c>), or a refused walk.</summary>
    private static bool Leave(SimulationContext context, string system, CreatureState creature)
    {
        if (Nearest(context, creature.Tile) is not { X: not 0, Y: not 0 } tile
            || !TunnelRules.RouteOrTunnel(context, system, creature, (tile.X << 12) + 0x800, (tile.Y << 12) + 0x800,
                StateShadow.TravelToPoint, OffLavaState, MoveOptions.Plain, tile.X, tile.Y))
        {
            return false;
        }

        creature.LeavingLava = true;
        return true;
    }

    /// <summary>State 244: back to 243 while still on lava, whatever <c>SetState</c> answers; else done.</summary>
    private static bool Arrived(SimulationContext context, CreatureState creature)
    {
        if (context.World.Contains(creature.Tile) && IsLava(context, creature.Tile))
        {
            CreatureStateMachine.TrySetState(context.Hooks, creature, LeavingState, context.Tick.Value);
            return true;
        }

        creature.LeavingLava = false;
        return false;
    }

    /// <summary>The creature's own tile, then a square spiral around it from the tile to its east: one step south,
    /// two west, two north, three east, three south and so on. Given up once a leg is twice the map's longer side
    /// (<c>0x00481BEB</c>).</summary>
    public static TilePos? Nearest(SimulationContext context, TilePos at)
    {
        if (Passes(context, at))
        {
            return at;
        }

        int limit = 2 * Math.Max(context.World.Width, context.World.Height);
        int x = at.X + 1, y = at.Y;
        int step = 1;
        for (int leg = 1; ; leg++)
        {
            for (int i = 0; i < leg; i++, y += step)
            {
                if (Passes(context, new TilePos(x, y)))
                {
                    return new TilePos(x, y);
                }
            }

            step = -step;
            for (int i = 0; i <= leg; i++, x += step)
            {
                if (Passes(context, new TilePos(x, y)))
                {
                    return new TilePos(x, y);
                }
            }

            if (leg + 1 >= limit)
            {
                return null;
            }
        }
    }

    private static bool Passes(SimulationContext context, TilePos tile)
    {
        return context.World.Contains(tile) && !IsLava(context, tile)
            && !context.Database.TerrainById(context.World.Tile(tile).TerrainId).IsSolid;
    }

    private static bool IsLava(SimulationContext context, TilePos tile)
    {
        return context.World.Tile(tile).TerrainId == context.Database.LavaTerrain?.TerrainId;
    }
}
