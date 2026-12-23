// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>The creature update's terrain block (<c>0x0048A674..0x0048A789</c>), every turn, after the mover and
/// the carrying steps: lava, water and the Hero Lair change a creature's health
/// (<see cref="CreatureHealthRules.TerrainHealthPerTurn"/>).</summary>
/// <remarks>The terrain is the one the creature stood on when its update began (read once at <c>0x00488989</c>),
/// so a step onto lava is first charged a turn later and a step off it is charged once more; height and flight
/// are read after the move, and the source is that first tile's owner now (<c>+8 &amp; 0xFFF</c>). Ours alone
/// skips a Prison inmate, whose health is PrisonSystem's (ADR-0064).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-needs.md")]
public sealed class TerrainHealthStep : ICreatureUpdateStep
{
    private const string SystemName = "TerrainHealth";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        TilePos at = context.UpdateStartTile;
        if (!world.Contains(at))
        {
            return;
        }

        GameDatabase database = context.Database;
        TerrainDef terrain = database.TerrainById(context.UpdateStartTerrainId);
        if (terrain.Damage == 0 || CreatureDeathRules.IsCorpse(creature) || PrisonRules.IsPrisonInmate(creature))
        {
            return;
        }

        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        int delta = CreatureHealthRules.TerrainHealthPerTurn(world, database, definition, creature, terrain);
        if (delta == 0)
        {
            return;
        }

        int landed = CreatureHealthRules.ApplyOrdinary(
            world, database, definition, creature, delta, world.Tile(at.X, at.Y).OwnerPlayerId);
        if (landed != 0 && !ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            context.Emit(SystemName, "creature_terrain_health",
                $"creature={creature.Id} type={definition.Name} player={creature.OwnerPlayerId} delta={landed} " +
                $"health={creature.Health}/{CreatureHealthRules.MaxHealth(database, definition, creature)} at=({at.X},{at.Y})");
        }

        // DK2 collapses inside the damage call (0x004B2FB5), so the fall's draws and its gold come before
        // the rest of this update and before the next creature's.
        CollapseSystem.Now(context, creature);
    }
}
