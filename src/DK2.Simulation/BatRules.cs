// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>A keeper's Graveyard bats, the first half of <c>0x004BA0D0</c>: one bat to nine Graveyard tiles, sixteen at
/// most; below that a draw a turn, 95 or more of 100 making one on a tile of a drawn Graveyard. A Bat is an object like
/// the Rat, on the same process 11 and with the same decay (<see cref="RatRules.Tick"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/prison-rats.md")]
public static class BatRules
{
    public const byte BatObjectId = 12;

    /// <summary>Where one is made, <c>0x004BA219</c>; it has mass, so its first update lands it (<see cref="ObjectPhysicsRules"/>).</summary>
    private const int StartHeight = 0x1C00;

    private const int TilesPerBat = 9, MostBats = 16, ChanceRange = 100, ChanceFrom = 0x5F;

    public static void Spawn(SimulationContext context, PlayerId owner)
    {
        WorldState world = context.World;
        if (context.Database.ObjectById(BatObjectId) is null)
        {
            return;
        }

        int tiles = 0;
        foreach (RoomInstance room in RoomIndex.Build(world, context.Database))
        {
            if (room.OwnerPlayerId == owner.Value && room.Definition.TypeId == RoomTypeId.Graveyard)
            {
                tiles += room.TileCount;
            }
        }

        int population = 0;
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.ObjectTypeId == BatObjectId && thing.OwnerPlayerId == owner.Value)
            {
                population++;
            }
        }

        if (population >= Math.Min(MostBats, tiles / TilesPerBat) || context.Rng.NextInt(ChanceRange) < ChanceFrom)
        {
            return;
        }

        // The keeper's list, newest first (0x004C6460), then steps along the room's slab chain (0x004E4D90).
        RoomInstance[] graveyards = [.. RoomLists.Of(world, context.Database, owner).Where(r => r.Definition.TypeId == RoomTypeId.Graveyard)];
        RoomInstance graveyard = graveyards[context.Rng.NextInt(graveyards.Length)];
        int tile = SlabChain.Order(world, graveyard)[context.Rng.NextInt(graveyard.TileCount)];
        ObjectState bat = world.SpawnObject(context.Database, BatObjectId, owner, tile);
        bat.PosZ = StartHeight;
        context.Emit("RatSpawn", "bat_spawned", $"player={owner.Value} bat={bat.Id} tile={tile}");
    }
}
