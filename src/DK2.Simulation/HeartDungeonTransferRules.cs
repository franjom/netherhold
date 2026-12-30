// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Heart_OnDestroyed's mode 2/3, setting 2 branch, before the later defeat tail.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/heart-destruction.md")]
public static class HeartDungeonTransferRules
{
    public static void Apply(SimulationContext context, PlayerId defeated, PlayerId receiver)
    {
        WorldState world = context.World;
        if (world.GameMode is not (GameMode.Skirmish or GameMode.Multiplayer)
            || world.HeartDefeatDisposition != HeartDefeatDisposition.TransferDungeon
            || receiver == defeated || receiver == PlayerIds.Unowned || !world.HasPlayer(receiver))
        {
            return;
        }
        foreach (RoomInstance room in RoomLists.Of(world, context.Database, defeated))
        {
            if (room.Definition.TypeId != RoomTypeId.DungeonHeart)
            {
                RoomHealthRules.TransferOwnership(world, context.Database, room, receiver, context);
            }
        }
        ReassignUnroomedTiles(world, context.Database, defeated, receiver);
    }

    /// <summary>0x004DA4E0: row-major inclusive rectangle; retain the terrain and use its setter.</summary>
    internal static void ReassignUnroomedTiles(WorldState world, GameDatabase database, PlayerId defeated, PlayerId receiver)
    {
        OwnedAreaBounds bounds = world.Player(defeated).OwnedArea;
        for (int y = bounds.Minimum.Y; y <= bounds.Maximum.Y; y++)
        {
            for (int x = bounds.Minimum.X; x <= bounds.Maximum.X; x++)
            {
                ref TileState tile = ref world.Tile(new TilePos(x, y));
                if (tile.OwnerPlayerId != defeated || database.TerrainById(tile.TerrainId).IsRoom)
                {
                    continue;
                }
                ManaRules.SetTerrain(world, database, ref tile, tile.TerrainId);
                TerrainDef terrain = database.TerrainById(tile.TerrainId);
                tile.Health = terrain.StartingHealth;
                ManaRules.SetOwner(world, database, ref tile, terrain.IsOwnable ? receiver : PlayerIds.Neutral);
                tile.KeptManaGain = 0;
                if ((terrain.Flags & TerrainFlags.UnexploreIfDugByAnotherPlayer) != 0 && receiver != world.LocalPlayerId)
                {
                    tile.ClearExploredBy(world.LocalPlayerId);
                }
                if (receiver == world.LocalPlayerId)
                {
                    tile.SetExploredBy(world.LocalPlayerId);
                }
                SlabChain.KickNeighbours(world, database, world.TileIndex(new TilePos(x, y)));
                TileOwnerMessages.Post(world, database, world.TileIndex(new TilePos(x, y)), defeated);
            }
        }
    }

    internal static void ExpandOwnedArea(WorldState world, PlayerId player, TilePos tile)
    {
        if (world.HasPlayer(player))
        {
            ref PlayerState owner = ref world.Player(player);
            owner.OwnedArea = owner.OwnedArea.Expand(tile, world.Width, world.Height);
        }
    }
}
