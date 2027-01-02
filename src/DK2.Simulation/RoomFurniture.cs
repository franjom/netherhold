// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>A room's auto-placed furniture, deleted and made again as one act: <c>Room_DeleteAutoPlacedObjects</c>
/// (<c>0x004E6BC0</c>), then <c>Room_Rebuild</c> (<c>0x004EDFC0</c>). DK2 calls the pair from five places: a tile added
/// (<c>0x004ED2CF</c>), a tile taken away, once for each piece left (<c>0x004ED6ED</c>), a merge (<c>0x004ECAB0</c>), work
/// on a neighbouring tile (<c>0x004ECE78</c>) and the level start (<c>0x0050BC9D</c>). Nothing else moves a piece, and
/// every call makes all of them anew, with its draws.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/auto-placed-furniture.md")]
internal static class RoomFurniture
{
    private const byte TrainingTargetId = 29;
    private const int WheelOffset = 0x7D0;

    [ThreadStatic] private static List<(int TileIndex, byte ObjectTypeId)>? s_pieces;

    /// <summary>The room's pieces in the order DK2 makes them: its type's own (coops, crypts, the Hand, the lever), the
    /// floor pass and the wall pass, each down the slab chain. Three of them draw on the world stream: a coop
    /// <c>random(4)</c>, a crypt its place, a Training Target (a wall piece in every shipped room) <c>random(4096)</c> (<c>0x004EECCB</c>, its
    /// animation's phase, which ours does not keep). Without a stream, before a simulation has the world, nothing is
    /// drawn and no crypt is placed: the level start makes the room again.</summary>
    public static void Rebuild(WorldState world, GameDatabase database, RoomInstance room, SimRandom? rng)
    {
        Delete(world, room.TileIndices);
        if (room.Definition.TypeId == RoomTypeId.Graveyard && rng is not null)
        {
            GraveyardRules.PlaceCrypts(world, database, room, rng);
        }

        List<(int TileIndex, byte ObjectTypeId)> pieces = s_pieces ??= [];
        AutoFurnitureRules.DesiredFurniture(world, database, room, pieces);
        foreach ((int tile, byte type) in pieces)
        {
            if (type == AutoFurnitureRules.CryptObjectId || database.ObjectById(type) is null)
            {
                continue;
            }

            ObjectState placed = Place(world, database, room, tile, type);
            switch (type)
            {
                case HatcheryRules.CoopObjectId:
                    rng?.NextInt(4);   // into the coop's +0x14A (0x004DE4E4), which nothing reads
                    break;
                case TrainingTargetId:
                    rng?.NextInt(4096);
                    break;
                case AutoFurnitureRules.CasinoLeverObjectId:
                    placed.Setting = CasinoRules.SettingOf(world, room);
                    break;
                case CasinoStep.RouletteTableObjectId:
                    PlaceWheels(world, database, room, tile);
                    break;
            }
        }
    }

    /// <summary>Every piece a room placed on <paramref name="tiles"/> goes: a rebuild's first step, and a freed room's
    /// (<c>Room_OnFreed</c>, <c>0x004E39C0</c>).</summary>
    public static void Delete(WorldState world, IReadOnlyCollection<int> tiles)
    {
        HashSet<int>? set = null;
        for (int i = world.Objects.Count - 1; i >= 0; i--)
        {
            ObjectState thing = world.Objects[i];
            if (thing.AutoPlaced && !thing.InHand && (set ??= [.. tiles]).Contains(thing.TileIndex))
            {
                world.RemoveObject(thing.Id);
            }
        }
    }

    /// <summary>The level start's room walk (<c>0x0050BC5C</c>-<c>0x0050BCC2</c>): player by player, down each one's room
    /// list, every room whose type can be built. The tile-change slot does not run.</summary>
    public static void InitializeLevelStart(WorldState world, GameDatabase database, SimRandom? rng)
    {
        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            foreach (RoomInstance room in RoomLists.Of(world, database, player))
            {
                if ((room.Definition.Flags & RoomFlags.Buildable) == RoomFlags.Buildable)
                {
                    Rebuild(world, database, room, rng);
                }
            }
        }
    }

    /// <summary><c>Room_RefreshAfterNeighbourWork</c> (<c>0x004ECDB0</c>): the rooms north, east, south and west of a
    /// worked tile are made again when their type has pillars or special walls (<c>0x004ECE32</c>-<c>0x004ECE47</c>), a
    /// room on two sides twice (ADR-0672, ADR-0705). Work that changes terrain calls this, spontaneous wall
    /// decay included, and a successful dig calls it again. Not built: a moving thing's wall hit (training-target-rebuild.md).</summary>
    public static void AfterNeighbourWork(WorldState world, GameDatabase database, int tileIndex, SimRandom rng)
    {
        int x = tileIndex % world.Width, y = tileIndex / world.Width;
        ReadOnlySpan<(int Dx, int Dy)> sides = [(0, -1), (1, 0), (0, 1), (-1, 0)];
        foreach ((int dx, int dy) in sides)
        {
            if (!world.Contains(x + dx, y + dy))
            {
                continue;
            }

            int neighbour = ((y + dy) * world.Width) + x + dx;
            if (database.RoomByTerrain(world.TileAtIndex(neighbour).TerrainId) is { } type && RefreshesBesideWork(type)
                && RoomIndex.RoomAt(world, database, neighbour) is { } room)
            {
                Rebuild(world, database, room, rng);
            }
        }
    }

    /// <summary>The pillared types (<c>0x004E4300</c>) and those with special walls.</summary>
    private static bool RefreshesBesideWork(RoomDef type)
    {
        return (type.Flags & RoomFlags.SpecialWalls) == RoomFlags.SpecialWalls
            || type.TypeId is RoomTypeId.Treasury or RoomTypeId.Hatchery or RoomTypeId.TortureChamber or RoomTypeId.Graveyard
                or RoomTypeId.Casino or RoomTypeId.CombatPit or RoomTypeId.Crypt;
    }

    private static ObjectState Place(WorldState world, GameDatabase database, RoomInstance room, int tile, byte type)
    {
        ObjectState placed = world.SpawnObject(database, type, room.OwnerPlayerId, tile);
        placed.AutoPlaced = true;
        return placed;
    }

    /// <summary>A Roulette Table's two Roulette Wheels, <c>0x7D0</c> south of its centre and then as far north
    /// (<c>0x004EE366</c>-<c>0x004EE3F2</c>).</summary>
    private static void PlaceWheels(WorldState world, GameDatabase database, RoomInstance room, int tile)
    {
        if (database.ObjectById(CasinoStep.RouletteWheelObjectId) is null)
        {
            return;
        }

        TilePos at = world.TilePosition(tile);
        for (int i = 0; i < 2; i++)
        {
            ObjectState wheel = Place(world, database, room, tile, CasinoStep.RouletteWheelObjectId);
            wheel.PosX = CreatureState.CentreOf(at.X);
            wheel.PosY = CreatureState.CentreOf(at.Y) + (i == 0 ? WheelOffset : -WheelOffset);
        }
    }
}
