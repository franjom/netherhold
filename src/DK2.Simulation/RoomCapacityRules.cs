// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Navigation;

namespace DK2.Simulation;

/// <summary>Room places: DK2's capacity test <c>0x004E53B0</c>, the claim
/// <c>0x004E5A70</c> a work category's enter hook makes and the release <c>0x004E5E00</c> its
/// leave hook makes (ADR-0205, ADR-0309, <c>state-category-hooks.md</c> §3.5).</summary>
/// <remarks>The test admits while <c>UsedCapacity + units ≤ TotalCapacity</c>. <c>UsedCapacity</c>
/// is the sum of the <see cref="CreatureState.HeldPlace"/>s in the room, so it moves only when a
/// place is claimed or released. Only the rooms whose
/// <see cref="AutoFurnitureRules.TryTotalCapacity"/> is read are limited; a Guard Room's cap is its
/// tile count (ADR-0440). Workshop and Library extras are built (ADR-0214, ADR-0704); the Guard
/// Room additionally counts its owner's remembered Guard assignments, including guards away from it.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/state-category-hooks.md")]
public static class RoomCapacityRules
{
    /// <summary>The places one creature takes, the definition's <c>+0x672</c> byte (creature
    /// file <c>0xF4D</c>): 1 for all 46 shipped creatures.</summary>
    public const int Units = 1;

    /// <summary>The categories whose enter hook claims a place: Research and Guard Post
    /// (<c>0x0047AFB0</c>), Manufacture, Temple, Training, Prison, Torture, Combat Pit, Casino
    /// and Spectating.</summary>
    public static bool Claims(CreatureStateCategory category)
    {
        return category is CreatureStateCategory.Research or CreatureStateCategory.Manufacture
            or CreatureStateCategory.GuardPost or CreatureStateCategory.Temple
            or CreatureStateCategory.Training or CreatureStateCategory.Prison
            or CreatureStateCategory.Torture or CreatureStateCategory.CombatPit
            or CreatureStateCategory.Casino or CreatureStateCategory.Spectating;
    }

    /// <summary>The room's <c>UsedCapacity</c> (<c>+0x6B</c>): the units of the places held in
    /// <paramref name="room"/>, leaving out <paramref name="exceptId"/>'s.</summary>
    public static int Occupants(WorldState world, RoomInstance room, int exceptId = -1)
    {
        int used = 0;
        foreach (CreatureState c in world.Creatures)
        {
            if (c.Id != exceptId && c.HeldPlace.In(room))
            {
                used += c.HeldPlace.Units;
            }
        }

        return used;
    }

    /// <summary>The numeric/Workshop/Guard subset of <c>0x004E53B0</c>: true while <paramref name="units"/> places are free, and
    /// always for a room whose capacity is not read. A Workshop must also have space for its
    /// crates (<c>0x004F6140</c>, <see cref="CrateRules.WorkshopHasRoom"/>). This pure query omits the
    /// Library shelf gate; execution uses the state-hook overload (ADR-0704).</summary>
    public static bool HasRoom(
        WorldState world, GameDatabase database, RoomInstance room, int exceptId = -1, int units = Units)
    {
        if (room.Definition.TypeId == RoomTypeId.Workshop && !CrateRules.WorkshopHasRoom(world, database, room))
        {
            return false;
        }

        if (!AutoFurnitureRules.TryTotalCapacity(world, room, out int capacity))
        {
            return true;
        }

        int rememberedGuards = 0;
        if (room.Definition.TypeId == RoomTypeId.GuardRoom)
        {
            foreach (CreatureState creature in world.OwnedCreatures(room.OwnerPlayerId))
            {
                if (creature.ReturnToJob == JobType.Guard
                    && creature.ReturnRoom.RefersTo(world, room))
                {
                    rememberedGuards++;
                }
            }
        }

        int storedUnits = room.Definition.TypeId == RoomTypeId.Library
            ? RoomStoredObjects.UsedCapacity(world, database, room) : 0;
        return Occupants(world, room, exceptId) + rememberedGuards + storedUnits + units <= capacity;
    }

    /// <summary>The execution capacity test: Library shelf search before numeric fullness.
    /// Detached setup hooks check the same shelf gate without drawing (ADR-0704).</summary>
    internal static bool HasRoom(in StateHookContext hooks, RoomInstance room, CreatureState? except = null, int units = Units)
    {
        if (room.Definition.TypeId == RoomTypeId.Library && ResearchTreeRules.FindShelf(hooks, room) < 0)
        {
            return false;
        }

        return HasRoom(hooks.World, hooks.Database, room, except?.Id ?? -1, units);
    }

    /// <summary>The holder of a place in <paramref name="room"/> with the lowest id, or null.
    /// DK2 takes the head of the room's list, the latest claimant (the claim inserts at the head).</summary>
    public static CreatureState? FirstOccupant(WorldState world, RoomInstance room)
    {
        foreach (CreatureState c in world.Creatures)
        {
            if (c.HeldPlace.In(room))
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>A claiming enter hook's room lookup and claim (<c>0x0047AFB0</c>,
    /// <c>0x004E7F80</c>, <c>0x004E5A70</c>). False refuses the enter, which leaves the creature
    /// in state 1: no room underfoot, another keeper's room of a type 0x004E7F80 does not admit,
    /// or no place free. Only the last raises message 42 (<c>0x2A</c>) to the room's owner, and only
    /// when <see cref="AnotherHasRoom"/> finds none; a Guard Room skips that search unless every
    /// creature holding a place in it stands in it. A Prison over its <see cref="PrisonRules.Capacity"/>
    /// after a claim also raises 42 (<c>0x004E5C72</c>) and rolls a jail break. DK2
    /// compares unit sums (<c>+0x4B &lt; +0x6B</c>); ours counts occupants, the same while every
    /// claim takes one <see cref="Units"/>.</summary>
    internal static bool Claim(in StateHookContext hooks, CreatureState creature)
    {
        WorldState world = hooks.World;
        if (!world.Contains(creature.Tile))
        {
            return false;
        }

        int tile = (creature.Tile.Y * world.Width) + creature.Tile.X;
        RoomInstance? room = RoomIndex.RoomAt(world, hooks.Database, tile);
        if (room is null || !Admits(room, creature))
        {
            return false;
        }

        // A Combat Pit fighter links in without the test or the units. The Prison's position
        // tests (0x00453A20(11), 0x00454110) are not built here (Q504);
        // its callers test the interior first (ADR-0775).
        if (room.Definition.TypeId == RoomTypeId.CombatPit && creature.CombatPitFighter)
        {
            creature.HeldPlace = new RoomPlace(tile, 0);
            creature.HeldPlaceStamp = SlabChain.HoldersStamp(world, room);
            creature.HeldPlaceSerial = world.NextPlaceClaim++;
            return true;
        }

        if (!HasRoom(hooks, room, creature))
        {
            if (!SearchesElsewhere(world, room) || !AnotherHasRoom(hooks, room, creature))
            {
                PostFull(hooks, room, (RoomTypeId)room.Definition.RoomId);
            }

            return false;
        }
        creature.HeldPlace = new RoomPlace(tile, Units);
        creature.HeldPlaceStamp = SlabChain.HoldersStamp(world, room);
        creature.HeldPlaceSerial = world.NextPlaceClaim++;
        int over = room.Definition.TypeId == RoomTypeId.Prison ? Occupants(world, room) - PrisonRules.Capacity(room) : 0;
        if (over > 0)
        {
            PostFull(hooks, room, RoomTypeId.Prison);
            RollJailBreak(hooks, room, over);
        }

        return true;
    }

    /// <summary><c>0x004E5C77</c>-<c>0x004E5CBB</c>: one <c>random(100)</c>, below the percentage for each captive too
    /// many everyone on the cell's floor walks out (<c>0x004E2E60</c>). The claimant is in state 1 inside its own
    /// <c>SetState</c>, which then writes its 114 over the walk: the captive that tips the balance stays.
    /// Detached hooks have no draws, so no roll.</summary>
    private static void RollJailBreak(in StateHookContext hooks, RoomInstance room, int over)
    {
        if (hooks.Rng is not { } rng || rng.NextInt(100) >= PrisonRules.JailBreakPercent(hooks.Database, over))
        {
            return;
        }

        hooks.Emit("Prison", "jail_break", $"player={room.OwnerPlayerId} over={over} capacity={PrisonRules.Capacity(room)}");
        hooks.BreakJail?.Invoke(room);
    }

    /// <summary>Whether a refused claim raises 42: a Guard Room with a place-holder standing outside
    /// it raises it at once; otherwise only when <see cref="AnotherHasRoom"/> finds nothing.</summary>
    internal static bool RaisesFull(WorldState world, GameDatabase database, RoomInstance room, CreatureState creature)
    {
        return !SearchesElsewhere(world, room) || !AnotherHasRoom(world, database, room, creature);
    }

    /// <summary>The failure tail's Guard Room test in <c>0x004E5A70</c>: it searches other rooms only
    /// when every creature holding a place in it stands on one of its tiles.</summary>
    private static bool SearchesElsewhere(WorldState world, RoomInstance room)
    {
        if (room.Definition.TypeId != RoomTypeId.GuardRoom)
        {
            return true;
        }

        foreach (CreatureState c in world.Creatures)
        {
            if (c.HeldPlace.In(room) && !(world.Contains(c.Tile) && room.Contains((c.Tile.Y * world.Width) + c.Tile.X)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The 42 itself; a new record is reported as <see cref="RoomNeedRules"/>' posts are (Q757).
    /// Hooks built without the simulation's event sink (triggers, setup, projection) post it unreported.</summary>
    private static void PostFull(in StateHookContext hooks, RoomInstance room, RoomTypeId type)
    {
        WorldState world = hooks.World;
        if (!world.HasPlayer(room.OwnerPlayerId))
        {
            return;
        }

        RoomNeedRules.PostReported(world, room.OwnerPlayerId, PlayerMessageKind.RoomFull, type, 0,
            nameof(RoomCapacityRules), hooks.EmitEvent ?? NoEvent);
    }

    private static void NoEvent(string system, string kind, string detail) { }

    /// <summary>The release <c>0x004E5E00</c>, behind the leave hooks' <c>+0x3B9</c> test.</summary>
    /// <remarks>DK2 subtracts the definition's units only while the room's count holds them, so a
    /// fighter's release takes a spectator's unit; ours frees what the place added (Q504).</remarks>
    internal static void Release(CreatureState creature)
    {
        creature.HeldPlace = RoomPlace.None;
    }

    /// <summary><c>0x004E7F80</c>: the creature's own keeper's room, or any keeper's Prison,
    /// Torture Chamber, Temple, Combat Pit or Crypt.</summary>
    private static bool Admits(RoomInstance room, CreatureState creature)
    {
        return room.OwnerPlayerId == creature.OwnerPlayerId
        || room.Definition.TypeId is RoomTypeId.Prison or RoomTypeId.TortureChamber or RoomTypeId.Temple
            or RoomTypeId.CombatPit or RoomTypeId.Crypt;
    }

    /// <summary>The claim's fallback <c>0x004C6AE0</c>: whether another of the keeper's rooms
    /// of <paramref name="full"/>'s type has a place the creature can route to (<c>0x004D0E60</c>,
    /// options <c>0x80</c>); <paramref name="full"/> itself fails the place test, so it need not be
    /// skipped. It only decides whether message 42 is raised; either way the creature goes to
    /// state 1. Its preference among rooms by the alignment objection test <c>0x0045C640</c> does
    /// not change the answer. Routes to the navigation point <c>+0x2B</c> produced by
    /// <see cref="RoomNavigationRules"/> and completes every matching capacity check.</summary>
    public static bool AnotherHasRoom(
        WorldState world, GameDatabase database, RoomInstance full, CreatureState creature)
    {
        return AnotherHasRoom(new StateHookContext(world, database), full, creature);
    }

    private static bool AnotherHasRoom(in StateHookContext hooks, RoomInstance full, CreatureState creature)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        WorldSteering? steering = null;
        bool found = false;
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        foreach (RoomInstance room in RoomLists.Of(world, database, full.OwnerPlayerId))
        {
            if (room.OwnerPlayerId != full.OwnerPlayerId || room.Definition.TypeId != full.Definition.TypeId)
            {
                continue;
            }

            if (room.TileIndices.Count == 0 || !HasRoom(hooks, room))
            {
                continue;
            }
            // Native scans every matching capacity candidate, even after selecting a room.
            if (found)
            {
                continue;
            }

            TilePos to = RoomNavigationRules.Position(world, room);
            if (creature.Tile == to) { found = true; continue; }
            steering ??= new WorldSteering(database, world);
            if (steering.Route(new Steering.Fixed16Vector(creature.PosX << 4, creature.PosY << 4),
                    new Steering.Fixed16Vector(CreatureState.CentreOf(to.X) << 4, CreatureState.CentreOf(to.Y) << 4),
                    WorldSteering.ProfileOf(definition, creature.OwnerPlayerId, MoveOptions.Loose), [], refresh: false))
            {
                found = true;
            }
        }

        return found;
    }

    /// <summary><c>0x004C6AE0</c>: the keeper's room of <paramref name="type"/> with a place for the creature
    /// that it can route to, nearest, preferring one whose place-holders it does not object to; null with
    /// none. Measures to the room's centre <c>+0x27</c>, and routes to its navigation point <c>+0x2B</c>.
    /// Equal ranks keep the first candidate in the player's newest-first room list. The creature's own place
    /// counts, as in DK2's test <c>0x004E53B0</c>; a Library also checks shelf space before the
    /// numeric comparison, consuming one world draw (ADR-0704).</summary>
    public static RoomInstance? FindRoomWithPlace(SimulationContext context, RoomTypeId type, CreatureState creature)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        CreatureFlags against = ((definition.Flags & CreatureFlags.IsGood) == CreatureFlags.IsGood) ? CreatureFlags.IsEvil : CreatureFlags.IsGood;
        RoomInstance? nearestObjecting = null, nearestFriendly = null;
        long bestObjecting = long.MaxValue, bestFriendly = long.MaxValue;
        foreach (RoomInstance room in RoomLists.Of(world, database, creature.OwnerPlayerId))
        {
            if (room.OwnerPlayerId != creature.OwnerPlayerId || room.Definition.TypeId != type || room.TileIndices.Count == 0)
            {
                continue;
            }

            if (!HasRoom(context.Hooks, room))
            {
                continue;
            }

            (int mx, int my) = CombatPitSpectatorRules.Middle(room);
            long dx = Math.Abs((long)CreatureState.CentreOf(mx) - creature.PosX), dy = Math.Abs((long)CreatureState.CentreOf(my) - creature.PosY);
            long distance = ((dx * dx) >> 12) + ((dy * dy) >> 12);
            bool objects = false;
            foreach (CreatureState c in world.Creatures)
            {
                if (c.HeldPlace.In(room) && ((database.CreatureById(c.CreatureTypeId).Flags & against) == against))
                {
                    objects = true;
                    break;
                }
            }

            // 0x004C6BC2: the objection test picks the bucket first, and only a room nearer than that
            // bucket's best is routed to.
            if (distance >= (objects ? bestObjecting : bestFriendly))
            {
                continue;
            }

            TilePos target = RoomNavigationRules.Position(world, room);
            if (!Combat.CombatTargetRules.CanReach(context.Navigation, creature, definition, CreatureState.CentreOf(target.X),
                    CreatureState.CentreOf(target.Y), int.MaxValue, [], MoveOptions.Loose))
            {
                continue;
            }

            if (objects)
            {
                (nearestObjecting, bestObjecting) = (room, distance);
            }
            else
            {
                (nearestFriendly, bestFriendly) = (room, distance);
            }
        }

        return nearestFriendly ?? nearestObjecting;
    }
}
