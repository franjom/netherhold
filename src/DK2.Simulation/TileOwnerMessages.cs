// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The messages <c>Tile_SetTerrain</c> (<c>0x0044FC40</c>) ends with when the tile's owner changed.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/computer-keeper-messages.md")]
internal static class TileOwnerMessages
{
    /// <summary>The Mana Vault and the claimed one (<c>0x0044FEAC</c>, <c>0x0044FEB5</c>).</summary>
    private const byte ManaVaultTerrainId = 31, ClaimedVaultTerrainId = 32;

    /// <summary>The variant of 32 and 35 that names a Mana Vault, where a room's is its type.</summary>
    private const int ManaVaultVariant = 287;

    /// <summary>A vault laid under a new owner posts 32 to that owner and 35 to the old one; then each Special on
    /// the tile posts 48 to the new owner. Not modelled: DK2 skips both while it loads a level
    /// (<c>0x0050E658</c>) or restores a save (world <c>+0x7239</c> bit 6), which ours does without this call.</summary>
    public static void Post(WorldState world, GameDatabase database, int tileIndex, PlayerId ownerBefore)
    {
        TileState tile = world.TileAtIndex(tileIndex);
        PlayerId owner = tile.OwnerPlayerId;
        if (owner == ownerBefore)
        {
            return;
        }

        if (tile.TerrainId is ManaVaultTerrainId or ClaimedVaultTerrainId)
        {
            Post(world, owner, PlayerMessageKind.RoomCaptured, ManaVaultVariant);
            Post(world, ownerBefore, PlayerMessageKind.RoomLost, ManaVaultVariant);
        }

        if (!world.HasPlayer(owner))
        {
            return;
        }

        EntityList<ObjectState> objects = world.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            ObjectState thing = objects[i];
            if (thing.TileIndex == tileIndex && !thing.InHand && thing.CarriedByCreatureId < 0
                && database.ObjectById(thing.ObjectTypeId)?.IsSpecial == true)
            {
                Post(world, owner, PlayerMessageKind.SpecialClaimed, thing.Id);
            }
        }
    }

    private static void Post(WorldState world, PlayerId recipient, PlayerMessageKind kind, int data)
    {
        if (world.HasPlayer(recipient))
        {
            world.Messages.Post(world, recipient.Value, kind, data, 0);
        }
    }
}
