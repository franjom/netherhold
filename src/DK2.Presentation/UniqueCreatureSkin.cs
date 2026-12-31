// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Concurrent;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The second skin a creature's materials hold (kmf-materials.md section 9): texture row 1 of a material is its
/// texture names with <c>unique_</c> before them (<c>0x005924CC</c>, <c>0x0059A3CA</c>), and RenderInfo <c>+0xAC</c>
/// (creature <c>+0xF0</c>) picks the row (<c>0x00581B80</c>). A name the install lacks draws white, as DK2's
/// EngineTextureWhite row does (<c>0x0057C608</c>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/kmf-materials.md")]
public static class UniqueCreatureSkin
{
    public const string Prefix = "unique_";

    // One string a name, so a creature's looks stay free of allocations once it has been drawn.
    private static readonly ConcurrentDictionary<string, string> Names = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Whether a creature wears it: an IsUnique kind (<c>0x004879C1</c>), a placed hero or party member whose
    /// record has flag bit 3 (<c>0x00520844</c>, <c>0x0051A567</c>) and whoever came through a Hero Portal
    /// (<c>0x004DCC5B</c>), which our state tells by the entrance tile. A body is a new thing whose byte
    /// starts at 0 (<c>0x004B3728</c>) and wears the ordinary skin.</summary>
    public static bool Wears(WorldState world, GameDatabase database, CreatureState creature)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        if (creature is null)
        {
            throw new ArgumentNullException(nameof(creature));
        }

        return creature.Activity != CreatureActivity.Dead
            && (creature.IsMercenary
                || (database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsUnique) != 0
                || (creature.PortalEntranceTile >= 0
                    && database.RoomByTerrain(world.TileAtIndex(creature.PortalEntranceTile).TerrainId)?.TypeId == RoomTypeId.HeroPortal));
    }

    /// <summary>The unique row's name for a texture; an untextured surface stays untextured.</summary>
    public static string TextureName(string texture)
    {
        return string.IsNullOrEmpty(texture) ? "" : Names.GetOrAdd(texture, static name => Prefix + name);
    }
}
