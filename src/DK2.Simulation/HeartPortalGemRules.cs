// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The campaign Portal Gem arm of 004DA560, after destruction bookkeeping and before
/// the room and player updates. The level flag supplies it; the ordinary finale finds it.</summary>
internal static class HeartPortalGemRules
{
    private const ushort GemFromLastHeartLevelFlag = 0x200;
    private const ushort AppearanceEffectId = 0x15A;
    private static readonly TilePos GemTileFromFirstSlab = new TilePos(1, 1);

    public static void OnHeartDestroyed(SimulationContext context, PlayerId fallen)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (world.GameMode != GameMode.Campaign || fallen == world.LocalPlayerId
            || ((database.Level?.Flags ?? 0) & GemFromLastHeartLevelFlag) == 0)
        {
            return;
        }

        int remaining = 0;
        foreach (PlayerId id in world.ActivePlayerOrder)
        {
            if (id != fallen && PlayerIds.IsKeeper(id.Value)
                && world.Player(id).Status is PlayerStatus.Playing or PlayerStatus.Won)
            {
                remaining++;
            }
        }
        if (remaining > 1)
        {
            return;
        }

        RoomInstance? heart = RoomIndex.Build(world, database)
            .FirstOrDefault(r => r.Definition.TypeId == RoomTypeId.DungeonHeart && r.OwnerPlayerId == fallen.Value);
        if (heart is null)
        {
            return;
        }

        TilePos tile = world.TilePosition(SlabChain.FirstSlab(world, heart)) + GemTileFromFirstSlab;
        var owner = new PlayerId(PlayerIds.Good);
        context.RequestEffect("heart destruction", ViewEffectRequest.AtTileCentre(
            new EffectId(AppearanceEffectId), owner, tile, new Fp32(0)));
        ObjectState gem = world.SpawnObject(database, TriggerExecutor.PortalGemObjectId, owner, world.TileIndex(tile));
        gem.PosX = CreatureState.CentreOf(tile.X);
        gem.PosY = CreatureState.CentreOf(tile.Y);
        gem.PosZ = 0;
        foreach (int index in heart.TileIndices)
        {
            world.TileAtIndex(index).HeartPortalGemCreated = true;
        }
    }
}
