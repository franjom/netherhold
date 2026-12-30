// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>What a <see cref="HeroSlot"/> names. DK2 tells them apart by the value byte: 0 is a keeper
/// (<c>0x0041E385</c>), as action 42 stores no creature with it.</summary>
public enum HeroSlotKind : byte
{
    Free,
    Creature,
    Keeper,
}

/// <summary>One of the world's six marked-target records (world <c>+0x72BD + 7i</c>,
/// <c>0x005096A0</c>/<c>0x005096C0</c>): a creature's tag and a byte value, or a keeper's tag and 0.
/// Trigger action 42 fills and clears them; the renderer draws the Objective ring over a creature
/// that holds one (<c>0x00596770</c>) and, for a hero, picks its centre icon by the value
/// (<c>0x00597270</c>); the minimap rings both kinds (<c>0x0041E32F</c>). The record's dword at <c>+3</c>, which
/// Creature_Update sets with the seen flag (<c>0x0048A1FB</c>), has no reader and is not kept (Q1972).</summary>
public record struct HeroSlot
{
    public HeroSlotKind Kind;
    /// <summary>The creature's id, standing in for its tag; 0 unless the slot names a creature.</summary>
    public int CreatureId;
    /// <summary>The marked keeper; 0 unless the slot names one.</summary>
    public byte KeeperId;
    public byte Value;

    public readonly bool IsFree
    {
        get
        {
            return Kind == HeroSlotKind.Free;
        }
    }

    public static HeroSlot OfCreature(int creatureId, byte value)
    {
        return new HeroSlot { Kind = HeroSlotKind.Creature, CreatureId = creatureId, Value = value };
    }

    public static HeroSlot OfKeeper(PlayerId keeper)
    {
        return new HeroSlot { Kind = HeroSlotKind.Keeper, KeeperId = keeper.Value };
    }

    internal readonly void HashInto(ref Hash64 hash)
    {
        hash.Add((byte)Kind);
        hash.Add(CreatureId);
        hash.Add(KeeperId);
        hash.Add(Value);
    }
}

public static class HeroSlotRules
{
    /// <summary>Trigger action 42 in a creature's tree (<c>0x0049AC80</c> arm <c>0x2A</c>, byte 0): a non-zero value puts
    /// the creature in the first free slot with that value, without checking whether it holds one
    /// already, and does nothing when all six are taken (<c>0x0049B07A..0x0049B0C5</c>); zero frees
    /// the first slot holding it (<c>0x0049B004..0x0049B05B</c>) and, when it found one, forgets that the creature
    /// was seen (<see cref="CreatureState.SeenOnExploredGround"/>), whatever other slot still holds it.</summary>
    public static void Mark(WorldState world, CreatureState creature, byte value)
    {
        if (value != 0)
        {
            Fill(world, HeroSlot.OfCreature(creature.Id, value));
        }
        else if (Free(world, HeroSlotKind.Creature, creature.Id))
        {
            creature.SeenOnExploredGround = false;
        }
    }

    /// <summary>Action 42 in a player's tree (<c>0x004C89E4</c>-<c>0x004C8A1E</c>): the tree's player goes in the first free
    /// slot, whatever the record's byte says; nothing when all six are taken. No action takes it out again.</summary>
    public static void MarkKeeper(WorldState world, PlayerId keeper)
    {
        Fill(world, HeroSlot.OfKeeper(keeper));
    }

    /// <summary>A beaten keeper's frame frees the first slot naming it (<c>0x004BB2CB</c>-<c>0x004BB301</c>).</summary>
    public static void FreeKeeper(WorldState world, PlayerId keeper)
    {
        Free(world, HeroSlotKind.Keeper, keeper.Value);
    }

    /// <summary>The death bookkeeping frees the first slot holding the creature (<c>0x00488396</c>-<c>0x004883CC</c>).</summary>
    public static void FreeCreature(WorldState world, int creatureId)
    {
        Free(world, HeroSlotKind.Creature, creatureId);
    }

    private static void Fill(WorldState world, HeroSlot target)
    {
        HeroSlot[] slots = world.HeroSlotArray;
        int free = Array.FindIndex(slots, slot => slot.IsFree);
        if (free >= 0)
        {
            slots[free] = target;
        }
    }

    private static bool Free(WorldState world, HeroSlotKind kind, int id)
    {
        HeroSlot[] slots = world.HeroSlotArray;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].Kind == kind && (kind == HeroSlotKind.Keeper ? slots[i].KeeperId : slots[i].CreatureId) == id)
            {
                slots[i] = default;
                return true;
            }
        }

        return false;
    }
}
