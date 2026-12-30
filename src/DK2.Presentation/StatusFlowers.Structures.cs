// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Runtime.InteropServices;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The flowers of doors and traps (0x005953D0): the owner's petal ring for their own health and the record's icon,
/// with no blink and no centre cycle.</summary>
public sealed partial class StatusFlowers
{
    /// <summary>The lifts 0x005955C0 adds to the definition's height, raw 12.12: a trap, a door, and an open door besides.</summary>
    private const int TrapLift = 0x200, DoorLift = 0x800, OpenDoorLift = 0x898;

    /// <summary>The Jack In The Box, the one trap the overlay leaves out (0x005954AF).</summary>
    private const byte JackInTheBoxTrapId = 16;

    private readonly Dictionary<StructureId, StructureWatch> _structures = new Dictionary<StructureId, StructureWatch>();
    private readonly List<StructureId> _staleStructures = new List<StructureId>();
    private readonly Dictionary<string, string> _structureIcons = new Dictionary<string, string>(StringComparer.Ordinal);

    private struct StructureWatch
    {
        public int Health;
        public GameTick Until;
        public int SeenAt;
    }

    private void CaptureStructures(WorldState world, GameTick turn, GameTick until, bool possessing, StructureId? hovered)
    {
        IReadOnlyList<DoorState> doors = world.Doors;
        for (int i = 0; i < doors.Count; i++)
        {
            DoorState door = doors[i];
            if (!_database.Doors.TryGetValue(door.DoorId, out DoorDef? definition))
            {
                continue;
            }

            var id = new StructureId(StructureKind.Door, door.Id);
            bool window = Watch(id, door.Health, turn, until, id == hovered);
            bool own = door.PlayerId == _viewer.Value;
            // 0x004A6E10: another keeper's plan is not drawn, nor, outside possession, a Secret Door nobody has uncovered.
            if (ShowsStructure(own, !own && door.UnderConstruction, !own && world.Tile(door.X, door.Y).SecretDoor, possessing, id == hovered, window))
            {
                AddStructure(id, door.PlayerId, door.Health, definition.Health, definition.StatusIcon,
                    definition.Height + DoorLift + (door.Open ? OpenDoorLift : 0));
            }
        }

        IReadOnlyList<TrapState> traps = world.Traps;
        for (int i = 0; i < traps.Count; i++)
        {
            TrapState trap = traps[i];
            if (trap.TrapId == JackInTheBoxTrapId || !_database.Traps.TryGetValue(trap.TrapId, out TrapDef? definition))
            {
                continue;
            }

            var id = new StructureId(StructureKind.Trap, trap.Id);
            bool window = Watch(id, trap.Health, turn, until, id == hovered);
            bool own = trap.PlayerId == _viewer.Value;
            // Another keeper's hidden trap is not drawn (0x004A9F2B). 0x004AA0CD asks the hidden bit after the possession
            // test and before the owner, so one's own hidden trap shows only to a possessor aiming at it.
            if (ShowsStructure(own, !own && (trap.Hidden || trap.UnderConstruction), trap.Hidden, possessing, id == hovered, window))
            {
                AddStructure(id, trap.PlayerId, trap.Health, definition.Health, definition.StatusIcon, definition.Height + TrapLift);
            }
        }

        PruneStructures();
    }

    /// <summary>0x004A6E10 and 0x004AA050: while possessing only the thing aimed at; otherwise another player's always and
    /// one's own inside its window (0x004B34F0).</summary>
    /// <param name="undrawn">The viewer's scene leaves the thing out (draw bit +0xF3 bit 0).</param>
    /// <param name="concealed">The test asked only outside possession.</param>
    private static bool ShowsStructure(bool own, bool undrawn, bool concealed, bool possessing, bool hovered, bool window)
    {
        return !undrawn && (possessing ? hovered : !concealed && (!own || window));
    }

    /// <summary>Stamps a door's or trap's window, when it is hovered or its health changed since the last capture, and
    /// returns whether the turn is inside it.</summary>
    private bool Watch(StructureId id, int health, GameTick turn, GameTick until, bool hovered)
    {
        ref StructureWatch watch = ref CollectionsMarshal.GetValueRefOrAddDefault(_structures, id, out bool known);
        if (hovered || (known && watch.Health != health))
        {
            watch.Until = until;
        }

        watch.Health = health;
        watch.SeenAt = _capture;
        return turn < watch.Until;
    }

    private void AddStructure(StructureId id, byte owner, int health, int maxHealth, string icon, int lift)
    {
        // 0x005958AB: the owner's palette entry as it is; the neutral cycle and the blink are a creature's.
        (byte red, byte green, byte blue) = ClassicKeeperPalette.Colour(new PlayerId(owner));
        _shown.Add(new StatusFlower(0, 0, new PlayerId(owner), new StatusFlowerColour(red, green, blue), new Fp32(lift), Blink: false,
            StatusFlowerRules.Ring(false, health, maxHealth), StructureIcon(icon), ExperienceArcs: false, 0, Structure: id));
    }

    /// <summary>The icon's name under <see cref="StatusFlowerLayers.Folder"/>, one string per record.</summary>
    private string StructureIcon(string picture)
    {
        if (!_structureIcons.TryGetValue(picture, out string? name))
        {
            name = picture.StartsWith(StatusFlowerLayers.Folder, StringComparison.OrdinalIgnoreCase)
                ? picture[StatusFlowerLayers.Folder.Length..] : picture;
            _structureIcons.Add(picture, name);
        }

        return name;
    }

    private void PruneStructures()
    {
        _staleStructures.Clear();
        foreach (KeyValuePair<StructureId, StructureWatch> entry in _structures)
        {
            if (entry.Value.SeenAt != _capture)
            {
                _staleStructures.Add(entry.Key);
            }
        }

        foreach (StructureId id in _staleStructures)
        {
            _structures.Remove(id);
        }
    }
}
