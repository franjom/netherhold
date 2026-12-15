// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation;

/// <summary>How a player's game was cheated (ADR-0589). Never cleared. Only the console sets one so far;
/// 1, 4 and 8 are kept for that decision's DK2 cheat, memory edit and save edit.</summary>
[Flags]
public enum CheatFlags : byte
{
    None = 0,
    ConsoleCommand = 2,
}

/// <summary>DK2's handlers for the cheat actions nothing in the shipped game sends (cheats.md §8). Ours
/// come from the developer console.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/cheats.md")]
public static class DeveloperCheatRules
{
    /// <summary>The amount <c>0x00505830</c> puts in the gold and the mana action it issues.</summary>
    private const int GrantAmount = 10000;

    /// <summary>The trap definition flag whose traps the grant skips (<c>0x00505B30</c>, <c>+0x88</c>). The Hero
    /// Sentry Trap carries it, as <see cref="DoorFlags.Hero"/> marks the doors skipped (HYPOTHESIS).</summary>
    private const uint NotGrantedTrap = 0x8000;

    internal static void Apply(SimulationContext context, DeveloperCheatCommand command)
    {
        WorldState world = context.World;
        PlayerId player = command.PlayerId;
        switch (command.Cheat)
        {
            case DeveloperCheat.GrantEverything:
                GrantEverything(context, player);
                break;
            case DeveloperCheat.CompleteTraps:
                CompleteTraps(world, context.Database, player);
                break;
            case DeveloperCheat.CompleteDoors:
                CompleteDoors(world, player);
                break;
            case DeveloperCheat.HeartInvulnerable:
                world.Player(player).HeartInvulnerable = true;
                break;
            case DeveloperCheat.KillHeroes:
                ZeroCreatures(context, PlayerIds.Good);
                break;
            case DeveloperCheat.KillOthersCreatures:
                KillOthersCreatures(context, player);
                break;
            case DeveloperCheat.DestroyOtherHearts:
                DestroyOtherHearts(context, player);
                break;
            default:
                return;
        }

        world.Player(player).CheatFlags |= CheatFlags.ConsoleCommand;
        context.Emit("developer cheat", "developer_cheat", $"player={player} cheat={command.Cheat}");
    }

    /// <summary>Action 0x42 (<c>0x00505830</c>): issues 0x43 to 0x4B in order.</summary>
    private static void GrantEverything(SimulationContext context, PlayerId player)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        GrantGold(context, player, GrantAmount);
        ManaRules.Add(database, ref world.Player(player), new ManaAmount(GrantAmount));
        foreach (RoomTypeId room in database.Rooms.Keys)
        {
            world.SetAvailability(player, AvailabilityKind.Room, (int)room, RoomNeedRules.Available);
        }

        foreach ((byte id, TrapDef trap) in database.Traps)
        {
            if ((trap.Flags & NotGrantedTrap) == 0)
            {
                world.SetAvailability(player, AvailabilityKind.Trap, id, RoomNeedRules.Available);
            }
        }

        foreach ((byte id, DoorDef door) in database.Doors)
        {
            if ((door.Flags & DoorFlags.Hero) == 0)
            {
                world.SetAvailability(player, AvailabilityKind.Door, id, RoomNeedRules.Available);
            }
        }

        foreach (KeeperSpellDef spell in database.KeeperSpells.Values)
        {
            world.SetAvailability(player, AvailabilityKind.Spell, spell.KeeperSpellId, RoomNeedRules.Available);
        }

        CompleteTraps(world, database, player);
        CompleteDoors(world, player);
        FinaleRules.RevealMap(world, player);
    }

    /// <summary>Action 0x43 (<c>0x00505A10</c>): the player's Treasuries and unruined Heart in room-list
    /// order, each filled along its chain. A ruined room takes nothing (<c>0x004F4090</c>) and what does not
    /// fit is lost.</summary>
    private static void GrantGold(SimulationContext context, PlayerId player, int amount)
    {
        int left = amount;
        foreach (RoomInstance room in RoomLists.Of(context.World, context.Database, player))
        {
            if (left <= 0)
            {
                return;
            }

            if (room.Definition.TypeId is RoomTypeId.Treasury or RoomTypeId.DungeonHeart
                && !RoomRules.IsRuined(context.World, room))
            {
                left = GoldStore.FillAlongChain(context.World, context.Database, room, left, context.Rng, context);
            }
        }
    }

    /// <summary>Action 0x49 (<c>0x00505C90</c>): finishes each of the player's blueprint traps, newest first,
    /// and takes it off the blueprint list.</summary>
    private static void CompleteTraps(WorldState world, GameDatabase database, PlayerId player)
    {
        for (int i = world.Traps.Count - 1; i >= 0; i--)
        {
            TrapState trap = world.Traps[i];
            if (trap.PlayerId == player && trap.UnderConstruction)
            {
                TrapRules.Complete(world, database, trap);
                CrateRules.Unregister(world, player, new BlueprintRef(CrateRules.TrapKind, trap.Id));
            }
        }
    }

    /// <summary>Action 0x4A (<c>0x00505D00</c>): the same for doors, through <c>Door_SetConstruction(0)</c>
    /// alone, so a Secret Door finished this way does not hide its tile as a crate-built one does.</summary>
    private static void CompleteDoors(WorldState world, PlayerId player)
    {
        for (int i = world.Doors.Count - 1; i >= 0; i--)
        {
            DoorState door = world.Doors[i];
            if (door.PlayerId == player && door.UnderConstruction)
            {
                door.UnderConstruction = false;
                CrateRules.Unregister(world, player, new BlueprintRef(CrateRules.DoorKind, door.Id));
            }
        }
    }

    /// <summary>Action 0x52 (<c>0x00505F80</c>): issues 0x4F (heroes), 0x50 (the neutral player's) and 0x51
    /// (every other active keeper's, allies included).</summary>
    private static void KillOthersCreatures(SimulationContext context, PlayerId player)
    {
        ZeroCreatures(context, PlayerIds.Good);
        ZeroCreatures(context, PlayerIds.Neutral);
        foreach (PlayerId other in context.World.ActivePlayerOrder)
        {
            if (PlayerIds.IsKeeper(other.Value) && other != player)
            {
                ZeroCreatures(context, other);
            }
        }
    }

    /// <summary>Slot <c>+0x20</c> (<c>0x004B2AD0</c>) on a player's creature list: health 0 and nothing else.
    /// The thing pass's second walk removes them this turn, with no dying window
    /// (<see cref="Systems.CreatureRemovalSystem"/>). The creature's own update comes first, so one that
    /// regenerates on its own land (<c>0x00488A73</c>; the Imp and King Reginald) is above 0 again and lives.</summary>
    private static void ZeroCreatures(SimulationContext context, PlayerId owner)
    {
        foreach (CreatureState creature in context.World.Creatures)
        {
            if (creature.OwnerPlayerId == owner && !CreatureDeathRules.IsCorpse(creature))
            {
                creature.Health = 0;
                context.HealthZeroedThisTick.Add(creature);
            }
        }
    }

    /// <summary>Action 0x53 (<c>0x00506050</c>): slot <c>+0x20</c> on every other active keeper's Heart,
    /// allies included and whatever its invulnerability.</summary>
    private static void DestroyOtherHearts(SimulationContext context, PlayerId player)
    {
        foreach (PlayerId other in context.World.ActivePlayerOrder)
        {
            if (PlayerIds.IsKeeper(other.Value) && other != player)
            {
                HeartSoundRules.Zero(context, "developer cheat", other);
            }
        }
    }
}
