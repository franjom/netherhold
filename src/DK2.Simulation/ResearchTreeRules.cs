// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The research tree: what the points <see cref="ResearchRules"/> banks buy
/// (docs/research/research-tree.md).
/// <para>The list is the level's Variables id-17 records, in file order (<see
/// cref="GlobalVariables.Research"/>). The keeper researches the first item still
/// RESEARCHABLE; once nothing is, the first spell that is AVAILABLE, not yet upgraded and
/// has a bonus shot. A finished item becomes a book on a Library shelf, and <b>the book is
/// the availability</b>. A finished upgrade makes no book and sets the spell's
/// <see cref="AvailabilityState.Upgraded"/>, which switches its casts to the bonus shot.</para>
/// <para>The Library accept test includes stored-object capacity, shelf search and the place-holder
/// gate. Native independent capacity counters, full room re-registration, and the "no shelf"
/// message 0x19 and its timer remain unbuilt.</para></summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/research-tree.md")]
public static class ResearchTreeRules
{
    /// <summary>Research kinds, as the list uses them. Not availability kinds: see
    /// <see cref="AvailabilityKindOf"/>.</summary>
    public const int KindRoom = 1, KindDoor = 2, KindTrap = 3, KindSpell = 4;

    /// <summary>The Spell Book object, DK2's literal 4 in the grant functions and the shelf
    /// search (objects.md).</summary>
    public const byte BookObjectTypeId = 4;

    /// <summary>A shelf holds fewer than this many books and Specials (<c>0x004E1AC0</c>).</summary>
    public const int ShelfCapacity = LibraryStorageRules.ObjectsPerShelf;

    private const int Researchable = 2;

    /// <summary>The availability value a cast needs: AVAILABLE (3) in the keeper's table.</summary>
    public const int Available = 3;
    private const string SystemName = "Research";

    /// <summary>The availability kind that holds a research kind's items: room 1, door 4,
    /// trap 3, spell 5 — or 0 for a kind the original's switches have no arm for.</summary>
    public static AvailabilityKind AvailabilityKindOf(int researchKind)
    {
        return researchKind switch
        {
            KindRoom => AvailabilityKind.Room,
            KindDoor => AvailabilityKind.Door,
            KindTrap => AvailabilityKind.Trap,
            KindSpell => AvailabilityKind.Spell,
            _ => AvailabilityKind.None,
        };
    }

    /// <summary><c>0x004C30F0</c>: whether the entry's item is still RESEARCHABLE. A kind with no
    /// arm answers yes, as the original's switch falls through to <c>return 1</c>.</summary>
    public static bool IsResearchable(WorldState world, PlayerId playerId, ResearchEntry entry)
    {
        AvailabilityKind kind = AvailabilityKindOf(entry.Kind);
        return kind == AvailabilityKind.None || world.Availability(playerId, kind, entry.TypeId) == Researchable;
    }

    /// <summary>The upgrade phase's test (<c>0x004C3000</c>, second pass): a spell that is
    /// AVAILABLE, not yet upgraded, and whose record has a bonus shot.</summary>
    public static bool IsUpgradeTarget(
        WorldState world, GameDatabase database, PlayerId playerId, ResearchEntry entry)
    {
        if (entry.Kind != KindSpell)
        {
            return false;
        }

        AvailabilityKind kind = AvailabilityKindOf(KindSpell);
        return world.Availability(playerId, kind, entry.TypeId) == Available
            && !world.IsUpgraded(playerId, kind, entry.TypeId)
            && database.KeeperSpellById(entry.TypeId)?.CanBeUpgraded == true;
    }

    /// <summary><c>0x004C3000</c>: the first entry still RESEARCHABLE, else the first upgrade
    /// target, else none. Clearing a target that was set sends message 0x18.</summary>
    public static void ChooseTarget(SimulationContext context, PlayerId playerId)
    {
        WorldState world = context.World;
        List<ResearchEntry> list = context.Database.Variables.Research;
        ref PlayerState player = ref world.Player(playerId);

        for (int i = 0; i < list.Count; i++)
        {
            if (!IsResearchable(world, playerId, list[i]))
            {
                continue;
            }

            player.ResearchTarget = i + 1;
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            ResearchEntry entry = list[i];
            if (entry.Kind is >= KindRoom and < KindSpell)
            {
                continue;
            }

            if (entry.Kind == KindSpell && !IsUpgradeTarget(world, context.Database, playerId, entry))
            {
                continue;
            }

            player.ResearchTarget = i + 1;
            return;
        }

        if (player.ResearchTarget != 0)
        {
            world.Messages.Post(world, playerId.Value, PlayerMessageKind.ResearchFinished, 0, 0);
            context.Emit(SystemName, "research_finished", $"player={playerId}");
        }

        player.ResearchTarget = 0;
    }

    /// <summary>The adder's second half (<c>0x004C2DC0</c> after the credit): re-choose when the
    /// target has stopped qualifying, and when the points reach its cost, deliver it and start
    /// the next. Nothing is spent when no Library can take it; the next credit tries again.</summary>
    public static void Advance(SimulationContext context, PlayerId playerId)
    {
        WorldState world = context.World;
        List<ResearchEntry> list = context.Database.Variables.Research;
        ref PlayerState player = ref world.Player(playerId);
        if (player.ResearchTarget == 0)
        {
            return;
        }

        ResearchEntry entry = list[player.ResearchTarget - 1];
        if (!IsResearchable(world, playerId, entry) && !StillWanted(context, playerId, entry))
        {
            ChooseTarget(context, playerId);
        }

        if (player.ResearchTarget == 0)
        {
            return;
        }

        entry = list[player.ResearchTarget - 1];
        if (player.ResearchPoints < entry.Cost)
        {
            return;
        }

        if (!Deliver(context, playerId, entry))
        {
            return;
        }

        player.Statistics.ThingsResearched++; // 0x004C2FDC, beside the points reset
        player.ResearchPoints = 0;
        ChooseTarget(context, playerId);
    }

    /// <summary>Why a target that is no longer RESEARCHABLE is kept: it is a live upgrade
    /// target, or its kind is one the original's check does not branch on.</summary>
    private static bool StillWanted(SimulationContext context, PlayerId playerId, ResearchEntry entry)
    {
        return entry.Kind is < KindRoom or > KindSpell
        || (entry.Kind == KindSpell && IsUpgradeTarget(context.World, context.Database, playerId, entry));
    }

    /// <summary><c>0x004C6CF0</c> then <c>0x004E0870</c>: a random one of the keeper's taking
    /// Libraries (<see cref="ChooseLibrary"/>) takes the result if it has a shelf. False when
    /// none takes it or it has no shelf.</summary>
    private static bool Deliver(SimulationContext context, PlayerId playerId, ResearchEntry entry)
    {
        RoomInstance? library = ChooseLibrary(context, playerId);
        if (library is null || FindShelf(context, library) < 0)
        {
            context.Emit(SystemName, "research_no_shelf",
                $"player={playerId} kind={entry.Kind} type={entry.TypeId}");
            return false;
        }

        // 0x004E08B0: the Library's place-holders cheer before the item is granted (ADR-0402).
        ResearchStep.Cheer(context, SystemName, library);
        if (AvailabilityKindOf(entry.Kind) == AvailabilityKind.None)
        {
            return false;
        }

        Grant(context, library, entry);
        return true;
    }

    /// <summary><c>0x004C6CF0</c> (line <c>0x462</c>): counts the keeper's Libraries that take a
    /// book (<c>0x004E5480</c>, whose Library arm searches for a shelf, <c>0x004E1AC0</c>, a draw
    /// each) and have a place-holder (<c>room+0x0A</c>, the list's head, non-zero), draws
    /// <c>random(count)</c>, then walks the rooms again, testing each the same way, until the
    /// drawn one. No draw with none. Rooms are taken in the keeper's room order.</summary>
    private static RoomInstance? ChooseLibrary(SimulationContext context, PlayerId playerId)
    {
        WorldState world = context.World;
        var libraries = new List<RoomInstance>();
        foreach (RoomInstance room in RoomIndex.Build(world, context.Database))
        {
            if (room.OwnerPlayerId == playerId && room.Definition.TypeId == RoomTypeId.Library)
            {
                libraries.Add(room);
            }
        }

        int count = 0;
        foreach (RoomInstance library in libraries)
        {
            if (Takes(context, library))
            {
                count++;
            }
        }

        if (count == 0)
        {
            return null;
        }

        int pick = context.Rng.NextInt(count);
        foreach (RoomInstance library in libraries)
        {
            if (!Takes(context, library))
            {
                continue;
            }

            if (pick == 0)
            {
                return library;
            }

            pick--;
        }
        return null;
    }

    /// <summary>0x004E5480: shelf search, stored-object units within total capacity,
    /// then the research chooser's place-holder requirement.</summary>
    private static bool Takes(SimulationContext context, RoomInstance library)
    {
        if (FindShelf(context, library) < 0)
        {
            return false;
        }

        int units = context.Database.ObjectById(BookObjectTypeId)!.RoomCapacity;
        if (AutoFurnitureRules.TryTotalCapacity(context.World, library, out int capacity)
            && RoomStoredObjects.UsedCapacity(context.World, context.Database, library) + units > capacity)
        {
            return false;
        }
        EntityList<CreatureState> creatures = context.World.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            if (creatures[i].HeldPlace.In(library))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The grant functions (<c>0x004E0F00</c> for spells, <c>0x004E0BE0</c> doors,
    /// <c>0x004E0A50</c> traps, <c>0x004E0D70</c> rooms): an item already AVAILABLE and not
    /// upgraded is upgraded; anything else becomes a book on a shelf.</summary>
    private static void Grant(SimulationContext context, RoomInstance library, ResearchEntry entry)
    {
        WorldState world = context.World;
        PlayerId owner = library.OwnerPlayerId;
        AvailabilityKind kind = AvailabilityKindOf(entry.Kind);

        if (world.Availability(owner, kind, entry.TypeId) == Available
            && !world.IsUpgraded(owner, kind, entry.TypeId))
        {
            world.SetUpgraded(owner, kind, entry.TypeId, true);
            if (entry.Kind == KindSpell)
            {
                world.Messages.Post(world, owner.Value, PlayerMessageKind.SpellUpgraded, entry.TypeId, 0);   // 0x004E0F60
            }

            context.Emit(SystemName, "research_upgraded",
                $"player={owner} kind={entry.Kind} type={entry.TypeId}");
            return;
        }

        int shelf = FindShelf(context, library);
        if (shelf < 0)
        {
            return;
        }

        ObjectState book = world.SpawnObject(context.Database, BookObjectTypeId, PlayerIds.Neutral, shelf);
        book.ResearchKind = (byte)entry.Kind;
        book.ResearchTypeId = (byte)entry.TypeId;
        bool kept = Shelve(context, owner, book);
        if (kept && entry.Kind == KindSpell)
        {
            world.Messages.Post(world, owner.Value, PlayerMessageKind.SpellResearched, book.Id, 0);   // 0x004E1032
        }

        context.Emit(SystemName, "research_completed",
            $"player={owner} kind={entry.Kind} type={entry.TypeId} book={(kept ? book.Id : -1)}");
    }

    /// <summary><c>0x004E12A0</c>: a Library takes a book. It becomes the room owner's, and
    /// unless it is a Special its item becomes AVAILABLE. A spell book for a spell the keeper
    /// already has is marked health0 for the later removal sweep. Returns whether it was kept.</summary>
    public static bool Shelve(WorldState world, GameDatabase database, PlayerId ownerPlayerId, ObjectState book)
    {
        return Shelve(new StateHookContext(world, database), ownerPlayerId, book);
    }

    public static bool Shelve(SimulationContext context, PlayerId ownerPlayerId, ObjectState book)
    {
        return Shelve(context.Hooks, ownerPlayerId, book);
    }

    private static bool Shelve(in StateHookContext hooks, PlayerId ownerPlayerId, ObjectState book)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        RoomInstance? library = RoomIndex.RoomAt(world, database, book.TileIndex);
        if (library?.Definition.TypeId != RoomTypeId.Library
            || library.OwnerPlayerId != ownerPlayerId
            || !LibraryStorageRules.HasFurnitureSpace(world, database, library))
        {
            return false;
        }
        book.OwnerPlayerId = ownerPlayerId.Value;
        int units = database.ObjectById(book.ObjectTypeId)!.RoomCapacity;
        if (!RoomCapacityRules.HasRoom(hooks, library, units: units))
        {
            return false;
        }
        RoomStoredObjects.Link(book, library);
        AvailabilityKind kind = AvailabilityKindOf(book.ResearchKind);

        if (book.ObjectTypeId == BookObjectTypeId && book.ResearchKind == KindSpell
            && world.Availability(ownerPlayerId, kind, book.ResearchTypeId) == Available)
        {
            RoomStoredObjects.Unlink(book);
            book.Health = 0;
            return false;
        }

        ObjectAppearanceRules.StoreLibraryItem(database.ObjectById(book.ObjectTypeId)!, book);
        LibraryStorageRules.PositionPair(world, database, library, world.TilePosition(book.TileIndex));
        if (kind != 0 && database.ObjectById(book.ObjectTypeId)?.IsSpecial != true)
        {
            world.SetAvailability(ownerPlayerId, kind, book.ResearchTypeId, Available);
        }

        return true;
    }

    /// <summary><c>0x004E1590</c>: a book has left <paramref name="ownerPlayerId"/>'s
    /// possession. With no other book of the same kind and type, the item goes back to
    /// RESEARCHABLE. <see cref="AvailabilityState.Upgraded"/> is left alone.</summary>
    /// <remarks>Called by <see cref="ReleaseShelvedOn"/>. The binary's other callers are not built: a
    /// Library's owner change (<c>0x004E1830</c>), its after-tiles pass (<c>0x004E10D0</c>), which
    /// removes every shelved object and re-shelves the ones still on its floor, and state 162
    /// "stealing booty" (<c>0x004828FE</c>).</remarks>
    public static void Unshelved(WorldState world, GameDatabase database, PlayerId ownerPlayerId, ObjectState book)
    {
        RoomStoredObjects.Unlink(book);
        if (database.ObjectById(book.ObjectTypeId) is ObjectDef definition)
        {
            ObjectAppearanceRules.ReleaseLibrary(definition, book);
        }
        book.OwnerPlayerId = PlayerIds.Neutral;
        AvailabilityKind kind = AvailabilityKindOf(book.ResearchKind);
        if (kind == 0)
        {
            return;
        }

        foreach (ObjectState other in world.Objects)
        {
            if (other.Id == book.Id || other.OwnerPlayerId != ownerPlayerId)
            {
                continue;
            }

            if (other.ObjectTypeId == BookObjectTypeId && other.ResearchKind == book.ResearchKind
                && other.ResearchTypeId == book.ResearchTypeId)
            {
                return;
            }
        }

        world.SetAvailability(ownerPlayerId, kind, book.ResearchTypeId, Researchable);
    }

    /// <summary>A Library tile has left the room: its shelved books and Specials are taken out of the
    /// room's object list. The old room is freed (<c>0x004E17E0</c>, Room_OnFreed), which hands each
    /// object to <c>0x004E1590</c>: the object becomes the neutral player's and a book's item goes back
    /// to researchable unless the keeper holds another of its kind (<see cref="Unshelved"/>).
    /// <para>Only the objects lying on <paramref name="tileIndex"/>, the tile that left, are released.
    /// DK2 releases every object of the old room and each new piece re-shelves those on its own floor
    /// (<c>0x004E1890</c> through <c>0x004E10D0</c>, with a <c>0x004E1AC0</c> draw when a slot is
    /// taken); that re-shelving is not built, so the objects on the surviving tiles stay shelved.</para>
    /// <para>Not built either: <c>0x004E1590</c>'s field resets (+0x99 = 0x2AA, +0x95 and +0x97 zeroed), a
    /// type-4 object's process state 0x35 (<c>0x0049EF60</c>; what it does to a released book is unread),
    /// and a Special's (definition +0xF4 value 0x4) +0x48 = +0x4C = 0x1000 with +0x58 and +0x5C zeroed.</para></summary>
    public static void ReleaseShelvedOn(WorldState world, GameDatabase database, int tileIndex, PlayerId ownerPlayerId)
    {
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileIndex != tileIndex || thing.InHand || thing.CarriedByCreatureId >= 0
                || thing.OwnerPlayerId != ownerPlayerId)
            {
                continue;
            }

            if (thing.ObjectTypeId == BookObjectTypeId || database.ObjectById(thing.ObjectTypeId)?.IsSpecial == true)
            {
                Unshelved(world, database, ownerPlayerId, thing);
            }
        }
    }

    /// <summary><c>0x004E1AC0</c>: a shelf in <paramref name="library"/> — a floor slot holding
    /// fewer than <see cref="ShelfCapacity"/> books and Specials — searched along the room's
    /// chain from a random slab and wrapping once, or -1. One draw per call.</summary>
    public static int FindShelf(SimulationContext context, RoomInstance library)
    {
        return FindShelf(context.Hooks, library);
    }

    // Detached hooks ask only whether a shelf exists; execution starts at a world-random slab.
    internal static int FindShelf(in StateHookContext hooks, RoomInstance library)
    {
        WorldState world = hooks.World;
        int[] chain = SlabChain.Order(world, library);
        int start = hooks.Rng?.NextInt(library.TileCount) ?? 0;
        HashSet<int> slots = AutoFurnitureRules.FloorSlotSet(world, library);

        for (int i = start; i < chain.Length; i++)
        {
            if (HasShelfSpace(world, hooks.Database, library, slots, chain[i]))
            {
                return chain[i];
            }
        }

        for (int i = 0; i < start && i < chain.Length; i++)
        {
            if (HasShelfSpace(world, hooks.Database, library, slots, chain[i]))
            {
                return chain[i];
            }
        }

        return -1;
    }

    private static bool HasShelfSpace(
        WorldState world, GameDatabase database, RoomInstance library, HashSet<int> slots, int tile)
    {
        return LibraryStorageRules.HasCapacityPoint(world, database, library, world.TilePosition(tile), slots);
    }
}
