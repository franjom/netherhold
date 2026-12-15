// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>One row of a lobby list: a type, and its pool count or availability.</summary>
public readonly record struct SkirmishListRow(byte TypeId, int Value);

/// <summary>Two keepers on one team (<c>0x0055DD40</c>, tested in both orders).</summary>
public readonly record struct SkirmishTeam(PlayerId First, PlayerId Second);

/// <summary>What a skirmish or multiplayer lobby hands the level start <c>0x0050C800</c>. Immutable, and without
/// front-end types; a new instance holds the lobby's own defaults (<c>0x0055CCA0</c>), except the five lists,
/// which come from the map (<see cref="ForMap"/>).</summary>
/// <remarks>Left out: the game speed, as ours runs at a fixed four turns a second; <c>MaxCreatures</c>, which no
/// rule was found to read; and <c>ManaRegeneration</c>, read in multiplayer only and not built
/// (docs/research/skirmish-startup.md section 1).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/skirmish-startup.md")]
public sealed record SkirmishSettings
{
    private const int Unavailable = 1, Researchable = 2, Available = 3, WithheldByLevel = 4;
    private const int EveryPlayer = 0;
    private const byte SpellNotListed = 14;
    private const uint TrapNotListedFlags = 0x2000u | 0x8000u;

    private const CreatureFlags CreatureNotListed =
        CreatureFlags.IsWorker | CreatureFlags.IsGood | CreatureFlags.IsHorny | CreatureFlags.IsUnique;

    /// <summary>Off explores the whole map at the start; on seeds the local player's own land.</summary>
    public bool FogOfWar { get; init; } = true;

    public SessionRules Rules { get; init; } = SessionRules.Unchanged;

    /// <summary><c>LoseHeartType</c>. <see cref="HeartDefeatDisposition.RandomSpecials"/> is carried and does
    /// nothing yet.</summary>
    public HeartDefeatDisposition LoseHeart { get; init; }

    /// <summary>The time limit in minutes; 0 is none.</summary>
    public ushort DurationMinutes { get; init; }

    public IReadOnlyList<SkirmishListRow> CreaturePools { get; init; } = [];
    public IReadOnlyList<SkirmishListRow> Rooms { get; init; } = [];
    public IReadOnlyList<SkirmishListRow> Doors { get; init; } = [];
    public IReadOnlyList<SkirmishListRow> Traps { get; init; } = [];
    public IReadOnlyList<SkirmishListRow> Spells { get; init; } = [];

    /// <summary>The slots of the players from 4 up. One not named is empty. Player 3 is the human and has none.</summary>
    public IReadOnlyDictionary<PlayerId, SkirmishSlot> Slots { get; init; } = UntouchedSlots;

    /// <summary>Only a multiplayer start writes teams; a skirmish has none.</summary>
    public IReadOnlyList<SkirmishTeam> Teams { get; init; } = [];

    /// <summary>The lobby as it opens: the human against one Master Keeper (<c>0x00545FC0</c>).</summary>
    private static IReadOnlyDictionary<PlayerId, SkirmishSlot> UntouchedSlots { get; } =
        new Dictionary<PlayerId, SkirmishSlot> { [new PlayerId(PlayerIds.FirstKeeper + 1)] = SkirmishSlot.Computer(0) };

    /// <summary>The player's slot, or <see cref="SkirmishSlot.Human"/> for one the start leaves alone (3 and below).</summary>
    public SkirmishSlot SlotOf(PlayerId player)
    {
        if (!HasSlot(player))
        {
            return SkirmishSlot.Human;
        }

        return Slots.TryGetValue(player, out SkirmishSlot slot) ? slot : SkirmishSlot.Empty;
    }

    private static bool HasSlot(PlayerId player)
    {
        return player.Value > PlayerIds.FirstKeeper;
    }

    /// <summary>The settings an untouched lobby hands over for one map. <paramref name="database"/> is the map's own
    /// (global variables, then the map's): each list takes its types from the definitions and its values from the
    /// entries for player 3 and, for availability, everyone (<c>0x0053F600</c>).</summary>
    public static SkirmishSettings ForMap(GameDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        return new SkirmishSettings
        {
            CreaturePools = Pools(database),
            Rooms = Availability(database, AvailabilityKind.Room, database.Rooms.Values
                .Where(r => (r.Flags & RoomFlags.Buildable) != 0 && (r.Flags & RoomFlags.IsGood) == 0).Select(r => r.RoomId)),
            Doors = Availability(database, AvailabilityKind.Door, database.Doors.Values
                .Where(d => (d.Flags & DoorFlags.Hero) == 0).Select(d => d.DoorId)),
            Traps = Availability(database, AvailabilityKind.Trap, database.Traps.Values
                .Where(t => (t.Flags & TrapNotListedFlags) == 0).Select(t => t.TrapId)),
            Spells = Availability(database, AvailabilityKind.Spell, database.KeeperSpells.Values
                .Where(s => s.KeeperSpellId != SpellNotListed).Select(s => s.KeeperSpellId)),
        };
    }

    private static SkirmishListRow[] Pools(GameDatabase database)
    {
        return [.. database.Creatures.Values
            .Where(c => (c.Flags & CreatureFlags.AvailableViaPortal) != 0 && (c.Flags & CreatureNotListed) == 0)
            .Select(c => c.CreatureId).Order()
            .Select(id => new SkirmishListRow(id, PoolCount(database, id)))];
    }

    /// <summary>A later record replaces an earlier one, and only the low byte is kept (<c>0x00548E70</c>).</summary>
    private static int PoolCount(GameDatabase database, byte creatureTypeId)
    {
        int count = 0;
        foreach (CreaturePoolEntry entry in database.Variables.CreaturePool)
        {
            if (entry.CreatureId == creatureTypeId && entry.PlayerId == PlayerIds.FirstKeeper)
            {
                count = unchecked((byte)entry.Value);
            }
        }

        return count;
    }

    private static SkirmishListRow[] Availability(GameDatabase database, AvailabilityKind kind, IEnumerable<byte> types)
    {
        return [.. types.Order().Select(id => new SkirmishListRow(id, AvailabilityOf(database, kind, id)))];
    }

    private static int AvailabilityOf(GameDatabase database, AvailabilityKind kind, byte typeId)
    {
        int value = Unavailable;
        foreach (AvailabilityEntry entry in database.Variables.Availabilities)
        {
            if ((AvailabilityKind)entry.Kind != kind || entry.TypeId != typeId
                || entry.PlayerId is not (EveryPlayer or PlayerIds.FirstKeeper))
            {
                continue;
            }

            value = entry.Value switch
            {
                WithheldByLevel => Unavailable,
                Researchable when kind != AvailabilityKind.Spell => Available,
                _ => entry.Value,
            };
        }

        return value;
    }
}
