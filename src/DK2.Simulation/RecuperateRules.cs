// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>A hurt hero's way out of a fight (Q372): a placed hero the level marks may withdraw to an
/// action point the level marks too (<c>0x004611FB</c>-<c>0x004612A2</c>), and there it walks about its owner's ground in
/// state 266 until its health is whole (<c>0x00461B50</c>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/combat-fear.md")]
public static class RecuperateRules
{
    /// <summary>State 266, recuperating.</summary>
    public const int RecuperatingState = 266;

    /// <summary>The creature <c>Flags</c> bit (<c>+0x46F</c>) that lets a hero withdraw. Only a level's creature
    /// records and trigger action 1 set it (<c>0x0048E060</c>).</summary>
    public const byte WithdrawsFlag = 0x10;

    /// <summary>The action point flag (<c>+0x32</c> bit 0) the withdrawal looks for. "Hero Lair point" is our
    /// name: Level 16's and Level 15a's lie on Hero Lair ground, Level 6b's does not.</summary>
    public const byte HeroLairPointFlag = 0x01;

    private const int Radius = 10;

    /// <summary>The square's sides, twenty tiles each (<c>0x00461BE2</c>).</summary>
    private const int Perimeter = Radius * 8;

    /// <summary>The first marked action point whose first tile the hero can reach, as a world point, newest action
    /// point first (the kind's list, world <c>+0x12</c>, <c>0x004B4A10</c>). Null when there is none.</summary>
    public static (int X, int Y)? LairPoint(SimulationContext context, CreatureState me, CreatureDef mine, List<Fixed16Vector> scratch)
    {
        IReadOnlyList<ActionPointState> points = context.World.ActionPoints;
        for (int i = points.Count - 1; i >= 0; i--)
        {
            ActionPointState point = points[i];
            if ((point.Flags & HeroLairPointFlag) == 0)
            {
                continue;
            }

            int x = CreatureState.CentreOf(point.StartX), y = CreatureState.CentreOf(point.StartY);
            if (Combat.CombatTargetRules.CanReach(context.Navigation, me, mine, x, y, int.MaxValue, scratch, MoveOptions.Plain))
            {
                return (x, y);
            }
        }

        return null;
    }

    /// <summary>State 266's handler (<c>0x00461B50</c>): false, idle, at exactly full health; else a walk to
    /// <see cref="Point"/> resuming 266, options 0x80. With no point, or no way to it, the hero stays and asks again
    /// next turn.</summary>
    public static bool Turn(SimulationContext context, CreatureState creature)
    {
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if (creature.Health == CreatureLevelRules.MaxHealth(context.Database, definition, creature.Level))
        {
            return false;
        }

        if (Point(context, creature) is TilePos tile)
        {
            TunnelRules.RouteOrTunnel(context, "Recuperate", creature, CreatureState.CentreOf(tile.X), CreatureState.CentreOf(tile.Y),
                StateShadow.TravelToPoint, RecuperatingState, MoveOptions.Loose, tile.X, tile.Y);
        }

        return true;
    }

    /// <summary><c>0x00461BB0</c>: a tile on the square ten tiles round the creature that is on the map, not solid, its
    /// owner's and free of an obstacle. The search starts at <c>random(80)</c> and goes on along the north, east, south
    /// and west sides to the end of the last.</summary>
    /// <remarks>Suspected DK2 defect DK2-282, kept (ADR-0783): the tiles before the drawn start are never tried, because the
    /// second pass (<c>0x00461D20</c>-<c>0x00461DC2</c>) runs only when the last tile tried is the map's corner (0, 0),
    /// which the end of the west side cannot be.</remarks>
    public static TilePos? Point(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        TilePos at = creature.Tile;
        for (int i = context.Rng.NextInt(Perimeter); i < Perimeter; i++)
        {
            int along = (i % (Perimeter / 4)) - Radius;
            (int x, int y) = (i / (Perimeter / 4)) switch
            {
                0 => (at.X + along, at.Y - Radius),
                1 => (at.X + Radius, at.Y + along),
                2 => (at.X + along, at.Y + Radius),
                _ => (at.X - Radius, at.Y + along),
            };
            if (world.Contains(x, y) && !NavBytes.IsSolid(context.Navigation.NavByte(x, y))
                && world.Tile(x, y).OwnerPlayerId == creature.OwnerPlayerId
                && !CasinoStep.HasObstacle(world, context.Database, (y * world.Width) + x))
            {
                return new TilePos(x, y);
            }
        }

        return null;
    }
}
