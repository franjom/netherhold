// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Steering;

namespace DK2.Simulation;

public enum ChickenProcess : byte { None = 0, Prison = 3, Temple = 4, Store = 5, Hatchery = 6, Reaction = 8, Moving = 9, Loose = 10, Portal = 52 }

[Flags]
public enum ObjectMoveFlags : byte { None = 0, Turning = 1, Interruptible = 2 }

public readonly record struct ObjectMovePoint(Fp32 X, Fp32 Y);

/// <summary>The Chicken object's processes: the owned-room loop (6, 8, 9) and the loose roam (10,
/// <c>0x004A26D0</c>, ADR-0647), and the Prison's process 3.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hatchery-roaming.md")]
public static class ChickenMovementRules
{
    /// <summary>The eight neighbours clockwise from north (table <c>0x006BC370</c>); bit i of a
    /// <see cref="NeighbourMask"/> is entry i, as in a room tile's byte <c>+0x0C</c> (<c>0x004EFF00</c>).</summary>
    private static readonly TilePos[] Neighbours =
    [
        new TilePos(0, -1), new TilePos(1, -1), new TilePos(1, 0), new TilePos(1, 1),
        new TilePos(0, 1), new TilePos(-1, 1), new TilePos(-1, 0), new TilePos(-1, -1),
    ];

    /// <summary>The four sides a walk tries in turn: north, east, south, west (table <c>0x006BC350</c>).</summary>
    private static readonly TilePos[] Sides = [new TilePos(0, -1), new TilePos(1, 0), new TilePos(0, 1), new TilePos(-1, 0)];

    /// <summary>The tiles <c>0x0049CEC0</c> looks on for a creature to flee: the eight neighbours, then its own
    /// (the nine entries of table <c>0x006BC3B0</c>).</summary>
    private static readonly TilePos[] AvoidanceTiles = [.. Neighbours, new TilePos(0, 0)];

    private static readonly HeartPillar[] HeartPillars = [HeartPillar.First, HeartPillar.Second, HeartPillar.Third];

    /// <summary>A Hatchery point keeps a sixteenth of a tile from every edge of its tile, and a quarter more
    /// from an edge beside a neighbour of another room (hatchery-roaming.md §1).</summary>
    private const int RoomPointInset = Fp32.One / 16;

    /// <inheritdoc cref="RoomPointInset"/>
    private const int RoomPointEdgeMargin = Fp32.One / 4;

    private const NeighbourMask WestEdge = NeighbourMask.SouthWest | NeighbourMask.West | NeighbourMask.NorthWest;
    private const NeighbourMask EastEdge = NeighbourMask.NorthEast | NeighbourMask.East | NeighbourMask.SouthEast;
    private const NeighbourMask SouthEdge = NeighbourMask.SouthEast | NeighbourMask.South | NeighbourMask.SouthWest;

    /// <summary>The north edge's set as DK2 tests it (<c>0xC1</c> at <c>0x004A1F30</c>): north, west and
    /// north-west. Every other edge tests its own three neighbours, so the mirror would be <c>0x83</c> (north-west,
    /// north, north-east); a west-only gap widens the north margin too. Built as DK2 has it (ADR-0783).</summary>
    private const NeighbourMask NorthEdge = NeighbourMask.North | NeighbourMask.West | NeighbourMask.NorthWest;

    /// <summary>A loose walk's point lies in the middle third of the tile on each axis (<c>0x555 + random(0x555)</c>).</summary>
    private const int RoamPointThird = Fp32.One / 3;

    /// <summary>Process 8 waits <c>random(16) + 8</c> updates; a scared food bird waits 32.</summary>
    private const int ReactionBaseTicks = 8;

    /// <inheritdoc cref="ReactionBaseTicks"/>
    private const int ReactionRandomTicks = 16;

    /// <inheritdoc cref="ReactionBaseTicks"/>
    private const int ScaredFoodReactionTicks = 32;

    /// <summary>While it waits, the bird turns by its definition's reaction turn every fourth update.</summary>
    private const int ReactionTurnIntervalTicks = 4;

    /// <summary>The flight from a creature is half a tile straight away from it.</summary>
    private const int EscapeDistance = Fp32.One / 2;

    [Flags]
    private enum NeighbourMask : byte
    {
        None = 0,
        North = 1 << 0,
        NorthEast = 1 << 1,
        East = 1 << 2,
        SouthEast = 1 << 3,
        South = 1 << 4,
        SouthWest = 1 << 5,
        West = 1 << 6,
        NorthWest = 1 << 7,
    }

    public static void Tick(SimulationContext context, ObjectState chicken)
    {
        if (chicken.InHand || chicken.CarriedByCreatureId >= 0)
        {
            return;
        }

        ReconcileMembership(context, chicken);
        if ((ChickenProcess)chicken.ProcessState == ChickenProcess.None)
        {
            SetProcess(chicken, (ChickenProcess)context.Database.ObjectById(chicken.ObjectTypeId)!.StartState);
            Decay(context, chicken);
            return;
        }
        chicken.ProcessAgeTicks = unchecked(chicken.ProcessAgeTicks + 1);
        switch ((ChickenProcess)chicken.ProcessState)
        {
            case ChickenProcess.Hatchery:
                ChooseRoomPoint(context, chicken);
                break;
            case ChickenProcess.Moving:
                Move(context, chicken);
                break;
            case ChickenProcess.Reaction:
                React(context, chicken);
                break;
            case ChickenProcess.Prison:
                if (!EnterCage(context, chicken))
                {
                    SetProcess(chicken, ChickenProcess.None);
                }

                break;
            case ChickenProcess.Loose:
                // A process that returns 0 is cleared, and the next update restarts it (0x0049EED0).
                if (!Roam(context, chicken))
                {
                    SetProcess(chicken, ChickenProcess.None);
                }

                break;
        }
        Decay(context, chicken);
    }

    /// <summary>The object update's tail after the process (<c>0x0049BD20</c>): a definition with
    /// <c>DieOverTime</c>, or <c>DieOverTimeIfNotInRoom</c> while no room holds the bird (<c>+0x138</c>,
    /// ours the Hatchery anchor), loses one health a turn; at none it asks for its definition's death
    /// effect (<c>+0x119</c>; <c>Object_Init</c> sets the <c>+0x146</c> bit that allows it, and a meal clears it:
    /// <see cref="ObjectState.DeathEffectCleared"/>) at its point, heading and owner, and the thing pass's second
    /// walk removes it the same turn (ADR-0650). A creature's meal zeroes the bird's health in its own update,
    /// before the objects', so the eaten bird's process still runs this turn first (Q796).</summary>
    public static void Decay(SimulationContext context, ObjectState chicken)
    {
        ObjectDef definition = context.Database.ObjectById(chicken.ObjectTypeId)!;
        bool decays = ((definition.Flags & ObjectFlags.DieOverTime) == ObjectFlags.DieOverTime)
            || (((definition.Flags & ObjectFlags.DieOverTimeIfNotInRoom) == ObjectFlags.DieOverTimeIfNotInRoom) && chicken.HatcheryRoomAnchorTileIndex < 0);
        if (decays && chicken.Health > 0)
        {
            chicken.Health--;
        }

        if (chicken.Health > 0)
        {
            return;
        }

        if (definition.DeathEffectId != 0 && !chicken.DeathEffectCleared)
        {
            context.RequestEffect("chicken", new ViewEffectRequest(new EffectId(definition.DeathEffectId), new PlayerId(chicken.OwnerPlayerId),
                new FpPosition3(new Fp32(chicken.PosX), new Fp32(chicken.PosY), new Fp32(chicken.PosZ)), new Dk2Angle((ushort)chicken.Heading)));
        }

        context.Emit("chicken", "chicken_died", $"object={chicken.Id}");
        context.World.RemoveObject(chicken.Id);
    }

    public static void SetProcess(ObjectState chicken, ChickenProcess process)
    {
        chicken.ProcessState = (byte)process;
        chicken.ProcessAgeTicks = 0;
    }

    public static void Land(SimulationContext context, ObjectState chicken)
    {
        RoomTypeId? room = context.Database.RoomByTerrain(
            context.World.TileAtIndex(chicken.TileIndex).TerrainId)?.TypeId;
        // FallAndLand selects the room handler without checking the object's owner.
        SetProcess(chicken, room switch
        {
            RoomTypeId.Hatchery => ChickenProcess.Hatchery,
            RoomTypeId.Prison => ChickenProcess.Prison,
            RoomTypeId.Temple => ChickenProcess.Temple,
            RoomTypeId.Treasury or RoomTypeId.DungeonHeart => ChickenProcess.Store,
            RoomTypeId.Portal or RoomTypeId.HeroPortal => ChickenProcess.Portal,
            _ => ChickenProcess.Loose,
        });
    }

    public static void UnlinkHatchery(ObjectState chicken)
    {
        if (chicken.HatcheryRoomAnchorTileIndex < 0)
        {
            return;
        }

        chicken.HatcheryRoomAnchorTileIndex = -1;
        chicken.StoredRoomAnchorTileIndex = -1;
        chicken.ChickenCanEscape = true;
    }

    private static void ReconcileMembership(SimulationContext context, ObjectState chicken)
    {
        int anchor = chicken.HatcheryRoomAnchorTileIndex;
        if (anchor < 0)
        {
            return;
        }

        if (anchor >= context.World.Width * context.World.Height
            || context.World.TileAtIndex(anchor).OwnerPlayerId != chicken.OwnerPlayerId
            || context.Database.RoomByTerrain(context.World.TileAtIndex(anchor).TerrainId)?.TypeId != RoomTypeId.Hatchery)
        {
            UnlinkHatchery(chicken);
        }
    }

    private static void RegisterHatchery(SimulationContext context, ObjectState chicken, TilePos tile)
    {
        if (chicken.HatcheryRoomAnchorTileIndex >= 0)
        {
            return;
        }

        Admit(context.World, context.Database, chicken,
            RoomIndex.RoomAt(context.World, context.Database, context.World.TileIndex(tile))!);
    }

    /// <summary><c>Room_AddObject</c> (<c>0x004E5FF0</c>) for a Chicken: admitted when the room's used capacity
    /// plus the bird's definition capacity fits, which clears its escape eligibility (<c>0x004C0010</c>).</summary>
    private static void Admit(WorldState world, GameDatabase database, ObjectState chicken, RoomInstance room)
    {
        int used = RoomStoredObjects.UsedCapacity(world, database, room);
        int required = database.ObjectById(chicken.ObjectTypeId)!.RoomCapacity;
        if (used + required > HatcheryRules.FlockCapacity(database, room))
        {
            return;
        }

        RoomStoredObjects.Link(chicken, room);
    }

    /// <summary><c>Room_OnFreed</c> (<c>0x004E39C0</c>) unlinks every object of a freed room: each bird whose
    /// membership anchor is one of <paramref name="tiles"/> leaves its Hatchery.</summary>
    internal static void ReleaseHatcheryBirds(WorldState world, IReadOnlyCollection<int> tiles)
    {
        if (tiles.Count == 0)
        {
            return;
        }

        ISet<int> set = tiles as ISet<int> ?? new HashSet<int>(tiles);
        foreach (ObjectState bird in world.Objects)
        {
            if (bird.ObjectTypeId == HatcheryRules.ChickenObjectId && set.Contains(bird.HatcheryRoomAnchorTileIndex))
            {
                UnlinkHatchery(bird);
            }
        }
    }

    /// <summary>A Hatchery's slot <c>+0x0D</c> (<c>0x004DE5D0</c>), run by <c>Room_TransferOwnership</c> once the tiles
    /// are the new owner's: the room lets go of every bird it held, then takes in those on its tiles for that owner.</summary>
    internal static void ChangeHands(WorldState world, GameDatabase database, RoomInstance room)
    {
        if (room.Definition.TypeId != RoomTypeId.Hatchery)
        {
            return;
        }

        IReadOnlyList<int> chain = SlabChain.Order(world, room);
        ReleaseHatcheryBirds(world, chain);
        AdoptOnChain(world, database, chain);
    }

    /// <summary><c>Hatchery_AdoptChickens</c> (<c>0x004DEB70</c>), the tail of the Hatchery's slot +0x09
    /// (<c>0x004DE560</c>) that <c>Room_OnTilesChanged</c> (<c>0x004E4480</c>) runs after a tile is added,
    /// rooms are merged or a room is cut. It walks the room's slab chain and each tile's thing list head
    /// first; a Chicken of another owner takes the room's owner (<c>Object_SetOwner</c>, <c>0x0049C850</c>,
    /// which first releases its room), and one in no room is admitted when capacity allows (ADR-0652).</summary>
    internal static void AdoptOnChain(WorldState world, GameDatabase database, IReadOnlyList<int> chain)
    {
        if (chain.Count == 0 || RoomIndex.RoomAt(world, database, chain[0]) is not { } room
            || room.Definition.TypeId != RoomTypeId.Hatchery)
        {
            return;
        }

        var birds = new List<ObjectState>();
        foreach (ObjectState o in world.Objects)
        {
            if (o.ObjectTypeId == HatcheryRules.ChickenObjectId && o.TileLink.IsLinked && room.Contains(o.TileLink.TileIndex))
            {
                birds.Add(o);
            }
        }

        if (birds.Count == 0)
        {
            return;
        }
        // A tile's thing list is newest first: the higher link order first.
        birds.Sort((a, b) => b.TileLink.Order.CompareTo(a.TileLink.Order));
        foreach (int tile in chain)
        {
            foreach (ObjectState bird in birds)
            {
                if (bird.TileLink.TileIndex != tile)
                {
                    continue;
                }

                if (bird.OwnerPlayerId != room.OwnerPlayerId)
                {
                    UnlinkHatchery(bird);
                    bird.OwnerPlayerId = room.OwnerPlayerId;
                }
                if (bird.HatcheryRoomAnchorTileIndex < 0)
                {
                    Admit(world, database, bird, room);
                }
            }
        }
    }

    private static bool IsOwnedHatchery(SimulationContext context, ObjectState chicken, TilePos tile)
    {
        return context.World.Contains(tile)
        && context.World.Tile(tile).OwnerPlayerId == chicken.OwnerPlayerId
        && context.Database.RoomByTerrain(context.World.Tile(tile).TerrainId)?.TypeId == RoomTypeId.Hatchery;
    }

    private static void ChooseRoomPoint(SimulationContext context, ObjectState chicken)
    {
        WorldState world = context.World;
        TilePos current = TileOf(chicken);
        if (!world.Contains(current))
        {
            throw new InvalidOperationException("Chicken movement position is outside the map.");
        }

        if (!IsOwnedHatchery(context, chicken, current))
        {
            SetProcess(chicken, context.Database.RoomByTerrain(world.Tile(current).TerrainId) is null
                ? ChickenProcess.None : ChickenProcess.Loose);
            return;
        }
        RegisterHatchery(context, chicken, current);
        TilePos target = current;
        int start = context.Rng.NextInt(Sides.Length);
        for (int i = 0; i < Sides.Length; i++)
        {
            TilePos neighbour = current + Sides[(start + i) % Sides.Length];
            if (!IsOwnedHatchery(context, chicken, neighbour)
                || CasinoStep.HasObstacle(world, context.Database, world.TileIndex(neighbour))
                || HasHatcheryPillar(context, neighbour))
            {
                continue;
            }

            target = neighbour;
            break;
        }
        NeighbourMask otherRoom = ~SameRoomMask(context, target);
        int lowerX = RoomPointInset + EdgeMargin(otherRoom, WestEdge);
        int upperX = Fp32.One - RoomPointInset - EdgeMargin(otherRoom, EastEdge);
        int lowerY = RoomPointInset + EdgeMargin(otherRoom, NorthEdge);
        int upperY = Fp32.One - RoomPointInset - EdgeMargin(otherRoom, SouthEdge);
        var destination = new ObjectMovePoint(
            new Fp32((target.X * Fp32.One) + lowerX + context.Rng.NextInt(upperX - lowerX)),
            new Fp32((target.Y * Fp32.One) + lowerY + context.Rng.NextInt(upperY - lowerY)));
        if (!StartMove(context, chicken, destination, ChickenProcess.Reaction, default, interruptible: true))
        {
            SetProcess(chicken, ChickenProcess.None);
        }
    }

    /// <summary>Process 3 (<c>0x0049F550</c>): on a cage tile of a Prison, whoever owns it, the bird calls the
    /// captives (<see cref="PrisonRules.CallToFood"/>) and sets off for the middle of a random tile of the room,
    /// its rim included (<c>0x004E4D90(room, 1, 0)</c>, one draw). False on the rim or with nowhere to go.</summary>
    private static bool EnterCage(SimulationContext context, ObjectState chicken)
    {
        WorldState world = context.World;
        int here = world.TileIndex(TileOf(chicken));
        if (RoomIndex.RoomAt(world, context.Database, here) is not { Definition.TypeId: RoomTypeId.Prison } prison
            || !AutoFurnitureRules.IsFloorSlot(world, prison, here))
        {
            return false;
        }

        PrisonRules.CallToFood(context, prison);
        int tile = SlabChain.Order(world, prison)[context.Rng.NextInt(prison.TileCount)];
        var middle = new ObjectMovePoint(new Fp32(CreatureState.CentreOf(tile % world.Width)), new Fp32(CreatureState.CentreOf(tile / world.Width)));
        return StartMove(context, chicken, middle, ChickenProcess.Reaction, default, interruptible: true);
    }

    private static int EdgeMargin(NeighbourMask otherRoom, NeighbourMask edge)
    {
        return (otherRoom & edge) != 0 ? RoomPointEdgeMargin : 0;
    }

    /// <summary>Process 10, <c>0x004A26D0</c>. A bird a Hatchery holds (<c>+0x14A</c> clear) off any Hatchery
    /// tile, one whose owner has fallen (<c>+0x132</c>) or one on a terrain with any Damage, harmful or healing
    /// (terrain <c>+0x1A9</c>) dies (vtable <c>+0x20</c>); a scared one does nothing. Otherwise <c>random(4)</c> picks the first
    /// of the four sides tried in turn: a neighbour on the map whose navigation byte is not solid and equals
    /// the bird's own tile's (<c>0x00455000</c> reads the raw byte, so a Heart centre's 3 refuses floor; ADR-0649),
    /// owned by its owner, not a room on the first three tries, with no door, trap or obstacle (a store
    /// tile's gold pile among them). The point is
    /// <c>random(0x555) + 0x555</c> into it on each axis, x first, and the walk resumes 10; a walk that cannot
    /// start tries the next side. Returns false when no side takes it.</summary>
    private static bool Roam(SimulationContext context, ObjectState chicken)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        TilePos current = TileOf(chicken);
        if (!world.Contains(current))
        {
            throw new InvalidOperationException("Chicken movement position is outside the map.");
        }

        TileState here = world.Tile(current);
        if (!chicken.ChickenCanEscape && database.RoomByTerrain(here.TerrainId)?.TypeId != RoomTypeId.Hatchery)
        {
            Kill(context, chicken, "held_off_hatchery");
            return true;
        }
        if (chicken.ChickenScared)
        {
            return false;
        }

        if (world.HasPlayer(chicken.OwnerPlayerId) && world.Player(chicken.OwnerPlayerId).KilledByPlayerId != 0)
        {
            Kill(context, chicken, "owner_fallen");
            return false;
        }
        if (database.TerrainById(here.TerrainId).Damage != 0)
        {
            Kill(context, chicken, "terrain_damage");
            return false;
        }

        int start = context.Rng.NextInt(Sides.Length);
        context.Navigation.Refresh(); // one pass over the tiles when nothing changed
        byte navByte = context.Navigation.NavByte(current.X, current.Y);
        for (int i = 0; i < Sides.Length; i++)
        {
            TilePos neighbour = current + Sides[(start + i) % Sides.Length];
            if (!world.Contains(neighbour))
            {
                continue;
            }

            TileState tile = world.Tile(neighbour);
            byte sideByte = context.Navigation.NavByte(neighbour.X, neighbour.Y);
            if (NavBytes.IsSolid(sideByte) || sideByte != navByte
                || tile.OwnerPlayerId != chicken.OwnerPlayerId)
            {
                continue;
            }

            bool lastSide = i == Sides.Length - 1;
            if (!lastSide && database.RoomByTerrain(tile.TerrainId) is not null)
            {
                continue;
            }

            if (HasDoorOrTrap(world, neighbour) || CasinoStep.HasObstacle(world, database, world.TileIndex(neighbour))
                || HasStorePile(database, tile) || HasHeartPillar(context, neighbour))
            {
                continue;
            }

            // Not DK2's, which lets a bird onto a Heart's raised tiles: none of their centres lies
            // outside the keep-out disk, and no point of the outer tiles' draw reaches it (ADR-0830).
            if (context.Navigation.InsideHeartKeepOut(CreatureState.CentreOf(neighbour.X), CreatureState.CentreOf(neighbour.Y)))
            {
                continue;
            }

            var destination = new ObjectMovePoint(
                new Fp32((neighbour.X * Fp32.One) + RoamPointThird + context.Rng.NextInt(RoamPointThird)),
                new Fp32((neighbour.Y * Fp32.One) + RoamPointThird + context.Rng.NextInt(RoamPointThird)));
            if (StartMove(context, chicken, destination, ChickenProcess.Loose, default, interruptible: true))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A Treasury or Heart tile holding gold holds one Gold Pile 1 (<c>0x004F3C60</c>), an Obstacle
    /// by its definition, which <c>Tile_FirstObstacle</c> (<c>0x00453600</c>) finds; ours keeps that gold on
    /// the tile without the object (ADR-0649).</summary>
    private static bool HasStorePile(GameDatabase database, in TileState tile)
    {
        return tile.GoldHeld > 0
        && database.RoomByTerrain(tile.TerrainId)?.TypeId is RoomTypeId.Treasury or RoomTypeId.DungeonHeart
        && database.ObjectById(FloorGold.TreasuryPileObjectId) is { } pile
        && (pile.Flags & ObjectFlags.Obstacle) != 0;
    }

    // Heart pillars are virtual combat targets, absent from the object list that the obstacle scan walks.
    private static bool HasHeartPillar(SimulationContext context, TilePos tile)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (database.RoomByTerrain(world.Tile(tile).TerrainId)?.TypeId != RoomTypeId.DungeonHeart
            || database.ObjectById(HeartPillarRules.ArchPillarObjectId) is not { } definition
            || (definition.Flags & ObjectFlags.Obstacle) == 0)
        {
            return false;
        }

        foreach (HeartPillar pillar in HeartPillars)
        {
            var id = HeartPillarId.For(world, HeartPillarRules.At(tile, pillar));
            if (HeartPillarRules.TryResolve(world, database, world.Tile(tile).OwnerPlayerId, id, out _))
            {
                return true;
            }
        }
        return false;
    }

    // Hatchery pillars are drawn from room geometry rather than stored as simulation objects.
    private static bool HasHatcheryPillar(SimulationContext context, TilePos tile)
    {
        return HasHatcheryPillar(context.World, context.Database, tile);
    }

    /// <summary>Whether a virtual Hatchery pillar (object 78, an Obstacle) stands on this tile.</summary>
    internal static bool HasHatcheryPillar(WorldState world, GameDatabase database, TilePos tile)
    {
        if (database.ObjectById(HatcheryRules.PillarObjectId) is not { } definition
            || (definition.Flags & ObjectFlags.Obstacle) == 0)
        {
            return false;
        }

        int index = world.TileIndex(tile);
        RoomInstance? room = RoomIndex.RoomAt(world, database, index);
        if (room is null || room.Definition.TypeId != RoomTypeId.Hatchery)
        {
            return false;
        }

        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileIndex == index && !thing.InHand && thing.CarriedByCreatureId < 0
                && database.ObjectById(thing.ObjectTypeId) is { } other
                && (other.Flags & ObjectFlags.Pillar) != 0)
            {
                return false;
            }
        }

        return AutoFurnitureRules.RoomPillarCorners(world, room, tile).Any();
    }

    private static bool HasDoorOrTrap(WorldState world, TilePos tile)
    {
        foreach (DoorState door in world.Doors)
        {
            if (door.X == tile.X && door.Y == tile.Y)
            {
                return true;
            }
        }

        foreach (TrapState trap in world.Traps)
        {
            if (trap.X == tile.X && trap.Y == tile.Y)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Vtable <c>+0x20</c> (<c>0x004B2AD0</c>) only zeroes the bird's health; the same update's
    /// <see cref="Decay"/> asks for its death effect and removes it.</summary>
    private static void Kill(SimulationContext context, ObjectState chicken, string reason)
    {
        chicken.Health = 0;
        context.Emit("chicken", "loose_chicken_died", $"object={chicken.Id} reason={reason}");
    }

    /// <summary>The neighbours of <paramref name="position"/> with its terrain and owner.</summary>
    private static NeighbourMask SameRoomMask(SimulationContext context, TilePos position)
    {
        NeighbourMask mask = NeighbourMask.None;
        TileState tile = context.World.Tile(position);
        for (int i = 0; i < Neighbours.Length; i++)
        {
            TilePos neighbour = position + Neighbours[i];
            if (!context.World.Contains(neighbour))
            {
                continue;
            }

            TileState other = context.World.Tile(neighbour);
            if (other.TerrainId == tile.TerrainId && other.OwnerPlayerId == tile.OwnerPlayerId)
            {
                mask |= (NeighbourMask)(1 << i);
            }
        }
        return mask;
    }

    public static bool StartMove(SimulationContext context, ObjectState chicken, ObjectMovePoint destination,
        ChickenProcess resume, Fp32 extraSpeed, bool interruptible)
    {
        return ObjectMovementRules.StartMove(context, chicken, destination, new ObjectProcessId((byte)resume), extraSpeed, interruptible);
    }

    public static short RuntimeSpeed(ObjectDef definition)
    {
        return ObjectMovementRules.RuntimeSpeed(definition);
    }

    private static void Move(SimulationContext context, ObjectState chicken)
    {
        ObjectMovementRules.StepMove(context, chicken);
    }

    private static void React(SimulationContext context, ObjectState chicken)
    {
        bool firstUpdate = chicken.ProcessAgeTicks == 1;
        if (firstUpdate)
        {
            chicken.ChickenReactionTicks = context.Rng.NextInt(ReactionRandomTicks) + ReactionBaseTicks;
        }

        if (chicken.ChickenReactionTicks != 0)
        {
            if (chicken.ChickenScared && firstUpdate
                && ((context.Database.ObjectById(chicken.ObjectTypeId)!.Flags & ObjectFlags.TypeFood) == ObjectFlags.TypeFood))
            {
                chicken.ChickenReactionTicks = ScaredFoodReactionTicks;
                return;
            }
            if (chicken.ChickenReactionTicks % ReactionTurnIntervalTicks == 0)
            {
                int direction = context.Rng.NextInt(2) == 1 ? -1 : 1;
                chicken.Heading = (chicken.Heading + direction * unchecked((short)context.Database.ObjectById(chicken.ObjectTypeId)!.ReactionTurn)) & Bearing.Mask;
            }
            if (!TryAvoidCreature(context, chicken))
            {
                chicken.ChickenReactionTicks--;
            }

            return;
        }
        chicken.ChickenScared = false;
        TilePos tile = TileOf(chicken);
        ChickenProcess next = IsOwnedHatchery(context, chicken, tile) ? ChickenProcess.Hatchery
            : context.World.Tile(tile).OwnerPlayerId == chicken.OwnerPlayerId
              && context.Database.RoomByTerrain(context.World.Tile(tile).TerrainId)?.TypeId == RoomTypeId.Prison
                ? ChickenProcess.Prison : ChickenProcess.Loose;
        SetProcess(chicken, next);
    }

    internal static bool TryAvoidCreature(SimulationContext context, ObjectState chicken)
    {
        if (!chicken.ChickenCanEscape || chicken.ChickenScared
            || (chicken.MoveFlags & ObjectMoveFlags.Interruptible) == 0)
        {
            return false;
        }

        WorldState world = context.World;
        TilePos here = TileOf(chicken);
        foreach (TilePos offset in AvoidanceTiles)
        {
            TilePos tile = here + offset;
            if (!world.Contains(tile) || context.Database.TerrainById(world.Tile(tile).TerrainId).IsSolid)
            {
                continue;
            }

            int tileIndex = world.TileIndex(tile);
            CreatureState? first = null;
            foreach (CreatureState creature in world.Creatures)
            {
                if (creature.Activity != CreatureActivity.Dead && creature.TileLink.TileIndex == tileIndex
                    && (first is null || creature.TileLink.Order > first.TileLink.Order))
                {
                    first = creature;
                }
            }

            if (first is null)
            {
                continue;
            }

            CreatureDef definition = context.Database.CreatureById(first.CreatureTypeId);
            // 0x0049CEC0: a worker (def +0x686 bit 0) is passed over, and so is a creature above its floor word
            // (+0x22 > +0x26 at 0x0049CF68-0x0049CF6F), which its last position set refreshed: one still falling
            // to a lower floor (Q800). There is no flying test; a native flier stands on its floor word.
            // Ours' floor at the creature's point stands for that word.
            if (((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker)
                || first.PosZ > FloorHeightRules.RelativeAt(world, context.Database, first.PosX, first.PosY))
            {
                continue;
            }

            int heading = Bearing.Of(chicken.PosX - first.PosX, chicken.PosY - first.PosY);
            var target = new ObjectMovePoint(
                new Fp32(chicken.PosX + AlongHeading(TrapRules.Sine(heading), EscapeDistance)),
                new Fp32(chicken.PosY + AlongHeading(-TrapRules.Cosine(heading), EscapeDistance)));
            TilePos destinationTile = CreatureState.TileOf(target.X.Raw, target.Y.Raw);
            if (!world.Contains(destinationTile) || context.Database.TerrainById(world.Tile(destinationTile).TerrainId).IsSolid)
            {
                continue;
            }

            StartMove(context, chicken, target, ChickenProcess.Reaction,
                new Fp32(RuntimeSpeed(context.Database.ObjectById(chicken.ObjectTypeId)!)), interruptible: true);
            return true;
        }
        return false;
    }

    private static TilePos TileOf(ObjectState chicken)
    {
        return CreatureState.TileOf(chicken.PosX, chicken.PosY);
    }

    /// <summary>A distance along one component of a heading. The sine table is in 65536ths, and the shift
    /// rounds toward negative infinity, as DK2's does.</summary>
    private static int AlongHeading(int unitComponent, int distance)
    {
        return (unitComponent * distance) >> TrapRules.SineFractionBits;
    }
}
