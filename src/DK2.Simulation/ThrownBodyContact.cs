// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Navigation;

namespace DK2.Simulation;

/// <summary>What a thrown body touches: the overlap finder <c>0x00451570</c> as state 248 calls it (<c>0x004835CE</c>,
/// <c>0x004835EE</c>), first with a shot's enemies predicate (<c>0x004B5800</c>), then, when that finds nothing, with its
/// friends one (<c>0x004B58E0</c>). The first thing in tile and chain order counts, not the nearest.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/possession-carry-and-throw.md")]
internal static class ThrownBodyContact
{
    public static PossessionRules.ChainThing? Find(WorldState world, GameDatabase database, HeartSites hearts, CreatureState body, CreatureDef definition)
    {
        return Walk(world, database, hearts, body, definition, enemies: true) ?? Walk(world, database, hearts, body, definition, enemies: false);
    }

    private static PossessionRules.ChainThing? Walk(WorldState world, GameDatabase database, HeartSites hearts, CreatureState body, CreatureDef definition, bool enemies)
    {
        int reach = definition.FootprintRadius.Raw >> 1;
        int x1 = Math.Min(world.Width - 1, (body.PosX + reach) >> 12), y1 = Math.Min(world.Height - 1, (body.PosY + reach) >> 12);
        List<PossessionRules.ChainThing> chain = [];
        for (int y = Math.Max(0, (body.PosY - reach) >> 12); y <= y1; y++)
        {
            for (int x = Math.Max(0, (body.PosX - reach) >> 12); x <= x1; x++)
            {
                PossessionRules.ThingsOnTile(world, (y * world.Width) + x, chain, hearts);
                foreach (PossessionRules.ChainThing thing in chain)
                {
                    if (thing.Thing != body && Admits(world, database, body, thing, enemies) && Overlaps(world, database, body, definition, thing))
                    {
                        return thing;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>A closed built door but a Barricade, whoever owns it; another keeper's Arch Pillar; a Boulder. Of traps, any
    /// completed one, to the enemies predicate alone.</summary>
    private static bool Admits(WorldState world, GameDatabase database, CreatureState body, PossessionRules.ChainThing thing, bool enemies)
    {
        switch (thing.Thing)
        {
            case CreatureState other when thing.Class == PossessionRules.ChainClass.Creature:
                if (other.InHand)
                {
                    return false;
                }

                bool standing = !CreatureDeathRules.IsDown(other);
                return enemies
                    ? (standing && CombatRules.IsHostile(world, body.OwnerPlayerId, other.OwnerPlayerId)) || TurncoatRules.IsActive(other)
                    : standing && other.OwnerPlayerId == body.OwnerPlayerId;
            case TrapState trap:
                return enemies && !trap.UnderConstruction;
            case DoorState door:
                return !door.UnderConstruction && !door.Open
                    && (database.Doors[door.DoorId].Flags & DoorFlags.Barricade) == 0;
            case PossessionRules.PillarThing pillar:
                return pillar.Owner != body.OwnerPlayerId;
            case ObjectState thingObject:
                return thingObject.ObjectTypeId == BoulderRules.ObjectId;
            default:
                return false;
        }
    }

    /// <summary><c>0x004B5590</c>: under half the summed widths on each axis and under the summed heights. Only a creature
    /// and an enemy's trap have a size; everything else is a point on the floor.</summary>
    private static bool Overlaps(WorldState world, GameDatabase database, CreatureState body, CreatureDef definition, PossessionRules.ChainThing thing)
    {
        int width = 0, height = 0;
        if (thing.Thing is CreatureState other)
        {
            CreatureDef otherDefinition = database.CreatureById(other.CreatureTypeId);
            width = otherDefinition.FootprintRadius.Raw;
            height = Height(database, otherDefinition, other);
        }
        else if (thing.Thing is TrapState trap && CombatRules.IsHostile(world, body.OwnerPlayerId, trap.PlayerId))
        {
            width = ShotRules.EnemyTrapWidth;
            height = database.Traps[trap.TrapId].Height;
        }

        int half = (definition.FootprintRadius.Raw + width) / 2;
        return Math.Abs(body.PosX - thing.At.X) < half && Math.Abs(body.PosY - thing.At.Y) < half
            && Math.Abs(PossessionRules.FloorHeight + body.PosZ - thing.At.Z) < Height(database, definition, body) + height;
    }

    private static int Height(GameDatabase database, CreatureDef definition, CreatureState creature)
    {
        return CreatureLevelRules.Scale((ushort)definition.Height.Raw,
            CreatureLevelRules.Percent(database, CreatureStatId.HeightTiles, creature.Level));
    }
}
