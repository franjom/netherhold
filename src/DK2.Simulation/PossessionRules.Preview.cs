// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
namespace DK2.Simulation;

/// <summary>One thing chosen for first-person hover feedback, with its class-local id and owning tile. A store's
/// pile (<c>StoreGold</c>) is an object without an id of its own: its tile names it.</summary>
public readonly record struct PossessionTarget(FightTargetKind Kind, int Id, TilePos Tile, bool StoreGold = false)
{
    public static PossessionTarget None
    {
        get
        {
            return default;
        }
    }
}

public static partial class PossessionRules
{
    /// <summary>The per-frame client pick of 0x0040BBE0. Reads the action's target without stamping, attacking or recruiting.</summary>
    public static PossessionTarget PreviewTarget(WorldState world, GameDatabase database, ISightBlocker sight,
        CreatureState me, ActPossessedCreatureCommand action, HeartSites? hearts = null)
    {
        CreatureDef definition = database.CreatureById(me.CreatureTypeId);
        if (action.Melee)
        {
            ChainThing? picked = PickMeleeTarget(world, database, me, definition, action.Aim, hearts);
            return picked?.Thing switch
            {
                CreatureState creature => new PossessionTarget(CreatureDeathRules.IsCorpse(creature) ? FightTargetKind.Body : FightTargetKind.Creature,
                    creature.Id, creature.Tile),
                ObjectState thing => new PossessionTarget(FightTargetKind.Object, thing.Id, new TilePos(thing.TileIndex % world.Width, thing.TileIndex / world.Width)),
                StoreGoldPile pile => new PossessionTarget(FightTargetKind.Object, -1,
                    new TilePos(pile.TileIndex % world.Width, pile.TileIndex / world.Width), StoreGold: true),
                DoorState door => new PossessionTarget(FightTargetKind.Door, door.Id, new TilePos(door.X, door.Y)),
                TrapState trap => new PossessionTarget(FightTargetKind.Trap, trap.Id, new TilePos(trap.TileLink.TileIndex % world.Width, trap.TileLink.TileIndex / world.Width)),
                ShotState shot => new PossessionTarget(FightTargetKind.Shot, shot.Id, new TilePos(shot.PosX >> 12, shot.PosY >> 12)),
                PillarThing pillar => new PossessionTarget(FightTargetKind.Heart, pillar.Id.Value, pillar.Target.Tile),
                _ => PossessionTarget.None,
            };
        }
        if (action.Slot.Value == PossessedSlot.FollowerArm)
        {
            return PickFollower(world, database, sight, me, action.Aim) is { } follower
                ? new PossessionTarget(FightTargetKind.Creature, follower.Id, follower.Tile) : PossessionTarget.None;
        }

        if (action.Slot.Value >= definition.Spells.Count)
        {
            return PossessionTarget.None;
        }

        if (!database.CreatureSpells.TryGetValue(definition.Spells[action.Slot.Value].CreatureSpellId, out CreatureSpellDef? spell))
        {
            return PossessionTarget.None;
        }

        SpellTarget target = PickSpellTarget(world, database, sight, me, action.Aim, SpellRules.IsFriendly(spell), hearts);
        TilePos? tile = target.Kind switch
        {
            FightTargetKind.Creature => world.CreatureById(target.Id)?.Tile,
            FightTargetKind.Door => world.DoorById(target.Id) is { } door ? new TilePos(door.X, door.Y) : null,
            FightTargetKind.Trap => world.TrapById(target.Id) is { } trap
                ? new TilePos(trap.TileLink.TileIndex % world.Width, trap.TileLink.TileIndex / world.Width) : null,
            FightTargetKind.Heart => hearts?.SiteOf(target.Player)?.Pillars.FirstOrDefault(p => HeartPillarId.For(world, p).Value == target.Id).Tile,
            _ => null,
        };
        return tile is { } at ? new PossessionTarget(target.Kind, target.Id, at) : PossessionTarget.None;
    }
}
