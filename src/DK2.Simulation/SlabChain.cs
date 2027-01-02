// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>A room's slab chain: the order DK2 links a room's tiles in, <c>FirstSlab</c> to
/// <c>LastSlab</c> (room-slab-chain.md). Order-sensitive room readers use it.</summary>
/// <remarks>A tile holds its room's id (<see cref="TileState.RoomTag"/>) and its place in the chain
/// (<see cref="TileState.SlabOrder"/>); tiles with equal orders come in tile-index order. Touching rooms
/// of one type and owner become one only here: on a tile add and on an Imp's conversion.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-slab-chain.md")]
public static class SlabChain
{
    /// <summary><c>0x006BC350</c>: N, E, S, W. The first neighbour in this order names the room a
    /// new tile joins; each later one of a different room is merged in behind it.</summary>
    private static readonly int[] Dx = [0, 1, 0, -1];
    private static readonly int[] Dy = [-1, 0, 1, 0];

    /// <summary>The room's tiles in chain order.</summary>
    public static int[] Order(WorldState world, RoomInstance room)
    {
        int[] tiles = [.. room.TileIndices];
        Sort(world, tiles);
        return tiles;
    }

    /// <summary><c>FirstSlab</c> (<c>room+0x2D</c>): the head of the chain.</summary>
    public static int FirstSlab(WorldState world, RoomInstance room)
    {
        int best = -1;
        foreach (int tile in room.TileIndices)
        {
            if (best < 0 || Before(world, tile, best))
            {
                best = tile;
            }
        }

        return best;
    }

    /// <summary>Call after <paramref name="tileIndex"/> changed terrain or owner, with what it was
    /// before: it leaves the room it was in and joins the one it is now in, if either is a room.</summary>
    public static void Changed(WorldState world, GameDatabase database, int tileIndex, byte terrainBefore, PlayerId ownerBefore,
        SimRandom? stream = null, SimulationContext? context = null)
    {
        ref TileState tile = ref world.TileAtIndex(tileIndex);
        if (tile.TerrainId == terrainBefore && tile.OwnerPlayerId == ownerBefore)
        {
            return;
        }

        tile.ChickensGenerated = 0;

        // The tile's part of the old room's deficit goes with the old room; whatever it joins, it
        // joins as a fresh tile (0x004EC5A0, 0x004EC650).
        int lost = tile.RoomHealthLost;
        tile.RoomHealthLost = 0;
        if (database.RoomByTerrain(terrainBefore) is { } before)
        {
            Removed(world, database, tileIndex, terrainBefore, ownerBefore, before, lost, stream, context);
        }

        if (database.RoomByTerrain(tile.TerrainId) is { } after)
        {
            List<int> chain = Added(world, database, tileIndex, stream, context);
            if (after.TypeId == RoomTypeId.Prison)
            {
                Activate(world, chain);
            }
        }
        else
        {
            (tile.SlabOrder, tile.RoomSizeChangedTick, tile.RoomKickedTick, tile.RoomBuiltOrder) = (0, 0, 0, 0);
            tile.RoomListPosition = default;
        }
        TileOwnerMessages.Post(world, database, tileIndex, ownerBefore);
        if (tile.TerrainId != terrainBefore)
        {
            KickNeighbours(world, database, tileIndex, context);
        }
    }

    /// <summary>A holder a neighbour's change picked: no room's stamp equals it.</summary>
    public const long KickedMark = -1;

    /// <summary><c>0x004E44E0</c>, which <c>Tile_SetTerrain</c> calls for each N/E/S/W neighbour that
    /// is a room tile (<c>0x00450214</c>), for a room whose type has <c>SpecialWalls</c>: a Library's
    /// holder to 62, a Training Room's to 113, a Workshop's to 70, a Torture Chamber's to 136 and a
    /// Casino's to 154; the Prison has the flag and no arm. ONE holder per call: the loop steps
    /// through the kicked creature's own link, which its release (<c>0x004E5E00</c>) has zeroed, so it
    /// takes the list's head, the latest claimant, and stops. A live Library change kicks immediately;
    /// other rooms and detached setup mark the holder for its next turn (<see cref="RoomEvictRules"/>).</summary>
    internal static void KickNeighbours(WorldState world, GameDatabase database, int tileIndex)
    {
        KickNeighbours(world, database, tileIndex, null);
    }

    private static void KickNeighbours(WorldState world, GameDatabase database, int tileIndex, SimulationContext? context)
    {
        int x = tileIndex % world.Width, y = tileIndex / world.Width;
        for (int d = 0; d < Dx.Length; d++)
        {
            int nx = x + Dx[d], ny = y + Dy[d];
            if (nx < 0 || ny < 0 || nx >= world.Width || ny >= world.Height)
            {
                continue;
            }

            int n = (ny * world.Width) + nx;
            if (database.RoomByTerrain(world.TileAtIndex(n).TerrainId) is not { } definition
                || !((definition.Flags & RoomFlags.SpecialWalls) == RoomFlags.SpecialWalls)
                || definition.TypeId is not (RoomTypeId.Library or RoomTypeId.TrainingRoom or RoomTypeId.Workshop
                    or RoomTypeId.TortureChamber or RoomTypeId.Casino)
                || RoomIndex.RoomAt(world, database, n) is not { } room)
            {
                continue;
            }

            if (context is not null && definition.TypeId == RoomTypeId.Library)
            {
                foreach (CreatureState holder in world.Creatures.Where(c => c.HeldPlace.In(room))
                    .OrderByDescending(c => c.HeldPlaceSerial).ToArray())
                {
                    if (holder.InHand)
                    {
                        continue;
                    }

                    if (Systems.StateShadow.TryMove(context, "room neighbour", holder, ResearchStep.ReturningState))
                    {
                        break;
                    }
                }
                continue;
            }

            CreatureState? head = null;
            foreach (CreatureState c in world.Creatures)
            {
                if (!c.HeldPlace.In(room) || c.HeldPlaceStamp == KickedMark)
                {
                    continue;
                }

                if (head is null || c.HeldPlaceSerial > head.HeldPlaceSerial)
                {
                    head = c;
                }
            }

            if (head is not null)
            {
                head.HeldPlaceStamp = KickedMark;
            }
        }
    }

    /// <summary>Stamps <paramref name="room"/>'s place-holders as kicked this turn
    /// (<see cref="TileState.RoomKickedTick"/>).</summary>
    internal static void Kick(WorldState world, RoomInstance room)
    {
        long now = world.CurrentTick.Value;
        foreach (int tile in room.TileIndices)
        {
            world.TileAtIndex(tile).RoomKickedTick = now;
        }
    }

    /// <summary>The later of the room's rebuild and its last kick: a holder that claimed its place
    /// before this has been kicked since (<see cref="RoomEvictRules"/>).</summary>
    public static long HoldersStamp(WorldState world, RoomInstance room)
    {
        long stamp = 0;
        foreach (int tile in room.TileIndices)
        {
            ref TileState state = ref world.TileAtIndex(tile);
            stamp = Math.Max(stamp, Math.Max(state.RoomSizeChangedTick, state.RoomKickedTick));
        }

        return stamp;
    }

    /// <summary><c>0x004ED320</c>, for a tile that has just become room terrain: it joins the room
    /// of its first N/E/S/W neighbour of the same terrain and owner, at the tail (<c>0x004EC650</c>),
    /// and every later neighbour's different room is appended after it (<c>0x004ECB70</c>). With no
    /// such neighbour it starts a room of its own (<c>0x004EC5A0</c>).</summary>
    public static List<int> Added(WorldState world, GameDatabase database, int tileIndex,
        SimRandom? stream = null, SimulationContext? context = null)
    {
        ref TileState tile = ref world.TileAtIndex(tileIndex);
        byte terrain = tile.TerrainId;
        PlayerId owner = tile.OwnerPlayerId;
        RoomDef? room = database.RoomByTerrain(terrain);
        List<int>? chain = null;
        NativeThingTag tag = default;
        RoomFields fields = default;
        var taken = new HashSet<int> { tileIndex };
        var freed = new List<int>();
        for (int d = 0; d < Dx.Length; d++)
        {
            int n = Neighbour(world, tileIndex, d);
            if (n < 0 || taken.Contains(n) || !Same(world, n, terrain, owner))
            {
                continue;
            }

            List<int> other = Fill(world, n, taken);
            Sort(world, other);
            if (chain is null)
            {
                fields = RoomFields.Of(world, other);
                tag = world.TileAtIndex(n).RoomTag;
                chain = other;
                chain.Add(tileIndex);
            }
            else
            {
                world.RoomTags.Release(world.TileAtIndex(n).RoomTag);
                chain.AddRange(other);
                freed.AddRange(other);
            }
        }

        if (chain is null)
        {
            chain = [tileIndex];
            fields = RoomFields.Constructed(world, room);
        }

        if (tag.IsNone)
        {
            tag = world.RoomTags.Take();
        }

        HeartDungeonTransferRules.ExpandOwnedArea(world, owner, world.TilePosition(tileIndex));
        Grow(world, database, chain, tag, fields, freed, stream, context);
        return chain;
    }

    /// <summary>What a room's record holds besides its tiles and health. Kept on the tiles, most of it
    /// on the lowest, so it is read before a room changes shape and written back after.</summary>
    private readonly record struct RoomFields(
        RoomListPosition ListPosition, long BuiltOrder, byte Door, byte DoorCloseCount, byte Party, long PartyStart, byte CasinoSetting,
        bool Ruined, bool HeartGemCreated, WorkshopTimers Workshop, CombatPitRoomRuntime Pit, long HatcheryStamp, int HatcheryCount)
    {
        /// <summary>A new room's (<c>Room_Construct</c>, <c>0x004E3800</c>): unruined (<c>0x004E392D</c>,
        /// ADR-0662), and a Workshop's constructor draws its four timers (<c>0x004F4A60</c>).</summary>
        public static RoomFields Constructed(WorldState world, RoomDef? room)
        {
            WorkshopTimers workshop = WorkshopTimerRules.IsWorkshop(room) && world.RoomConstructionRandom is { } rng
                ? WorkshopTimerRules.Construct(rng)
                : default;
            RoomListPosition position = RoomLists.Next(world);
            return new RoomFields(position, position.Value, 0, 0, 0, 0, 0, false, false, workshop,
                new CombatPitRoomRuntime(0, 0, 0, world.CurrentTick.Value), world.CurrentTick.Value + 1, 0);
        }

        public static RoomFields Of(WorldState world, List<int> tiles)
        {
            int lowest = int.MaxValue;
            byte door = 0, party = 0, closeCount = 0;
            long partyStart = 0;
            foreach (int t in tiles)
            {
                ref TileState kept = ref world.TileAtIndex(t);
                lowest = Math.Min(lowest, t);
                door |= kept.PrisonDoor;
                closeCount = Math.Max(closeCount, kept.PrisonDoorCloseCount);
                party |= kept.CasinoParty;
                partyStart = Math.Max(partyStart, kept.CasinoPartyStartTick);
            }

            ref TileState head = ref world.TileAtIndex(lowest);
            RoomListPosition position = head.RoomListPosition == default ? RoomLists.Next(world) : head.RoomListPosition;
            return new RoomFields(position, head.RoomBuiltOrder == 0 ? position.Value : head.RoomBuiltOrder, door, closeCount, party, partyStart, head.CasinoSetting, head.RoomRuined,
                head.HeartPortalGemCreated, WorkshopTimerRules.Read(world, lowest), CombatPitRoomStep.Read(world, lowest),
                head.HatcheryLastGeneratedTick, head.ChickensGenerated);
        }
    }

    /// <summary>What follows a tile add or an absorbed room: the room keeps <paramref name="fields"/>,
    /// its furniture is placed again and its type's slot <c>+0x09</c> runs (<c>0x004E4480</c>).</summary>
    /// <param name="chain">The room's tiles in their new order.</param>
    /// <param name="freed">The tiles of the rooms merged in behind it (<c>0x004ECB70</c>), whose records
    /// are freed (<c>0x004ECD00</c>) and whose fields are dropped.</param>
    private static void Grow(WorldState world, GameDatabase database, List<int> chain, NativeThingTag tag, in RoomFields fields,
        List<int> freed, SimRandom? stream, SimulationContext? context)
    {
        RoomDef? room = database.RoomByTerrain(world.TileAtIndex(chain[0]).TerrainId);
        PlayerId owner = world.TileAtIndex(chain[0]).OwnerPlayerId;
        Free(world, database, room, freed, owner, context);
        foreach (int t in chain)
        {
            ref TileState tile = ref world.TileAtIndex(t);
            tile.RoomTag = tag;
            tile.RoomListPosition = fields.ListPosition;
            tile.RoomBuiltOrder = fields.BuiltOrder;
            tile.RoomRuined = fields.Ruined;
            tile.HeartPortalGemCreated = fields.HeartGemCreated;
        }

        Stamp(world, chain);
        int lowest = KeepDoor(world, chain, fields.Door, closeCount: fields.DoorCloseCount);
        ref TileState head = ref world.TileAtIndex(lowest);
        (head.CasinoParty, head.CasinoPartyStartTick) = (fields.Party, fields.PartyStart);
        head.CasinoSetting = fields.CasinoSetting;
        if (room?.TypeId == RoomTypeId.Workshop)
        {
            WorkshopTimerRules.Place(world, chain, fields.Workshop);
        }

        if (room?.TypeId == RoomTypeId.Hatchery)
        {
            foreach (int t in chain)
            {
                world.TileAtIndex(t).HatcheryLastGeneratedTick = 0;
                world.TileAtIndex(t).HatcheryStartupIntervalTicks = 0;
                world.TileAtIndex(t).ChickensGenerated = 0;
            }

            head.HatcheryLastGeneratedTick = fields.HatcheryStamp;
            head.ChickensGenerated = fields.HatcheryCount;
        }

        // The room's furniture is deleted and placed again before Room_OnTilesChanged (0x004ED2A9-0x004ED2D8),
        // whose slot +0x09 then takes in the crates, birds and bodies on its tiles.
        RoomInstance? grown = RoomIndex.RoomAt(world, database, chain[0]);
        if (grown is not null)
        {
            RoomFurniture.Rebuild(world, database, grown, world.RoomConstructionRandom);
        }

        switch (room?.TypeId)
        {
            case RoomTypeId.Workshop:
                CrateRules.Rehome(world, database, chain, owner, context);
                break;
            case RoomTypeId.Hatchery:
                ChickenMovementRules.AdoptOnChain(world, database, chain);
                break;
            case RoomTypeId.Graveyard when grown is not null:
                GraveyardRules.AdoptCorpses(world, grown);
                break;
            case RoomTypeId.Library when grown is not null:
                ResearchTreeRules.Reshelve(ResearchHooks(world, database, context), grown);
                break;
        }

        // A Treasury's slot +0x09 banks its floor gold, an absorbed room's store emptied first (ADR-0669).
        GoldStore.BankFloorGold(world, database, chain, freed, stream, context);
        if (room?.TypeId == RoomTypeId.CombatPit)
        {
            CombatPitRoomStep.Place(world, chain, fields.Pit);
            if (context is not null && grown is not null)
            {
                Systems.CombatPitSystem.Reset(context, grown);
            }
        }
    }

    /// <summary>The hooks a Library's re-shelving runs with: its shelf searches draw on the simulation stream.</summary>
    internal static StateHookContext ResearchHooks(WorldState world, GameDatabase database, SimulationContext? context)
    {
        return context?.Hooks ?? new StateHookContext(world, database) { Rng = world.RoomConstructionRandom };
    }

    /// <summary><c>Room_OnFreed</c> (<c>0x004E39C0</c>): a freed room lets go of what it held on
    /// <paramref name="tiles"/>: a Graveyard its corpses, a Workshop its crates, a Hatchery its birds, a Library its books and a
    /// Combat Pit its fighters and watchers.</summary>
    private static void Free(WorldState world, GameDatabase database, RoomDef? room, List<int> tiles, PlayerId owner,
        SimulationContext? context)
    {
        if (tiles.Count == 0)
        {
            return;
        }

        switch (room?.TypeId)
        {
            case RoomTypeId.Graveyard:
                GraveyardRules.Unlink(world, tiles);
                break;
            case RoomTypeId.Workshop:
                CrateRules.ReleaseOn(world, database, tiles, owner);
                break;
            case RoomTypeId.Hatchery:
                ChickenMovementRules.ReleaseHatcheryBirds(world, tiles);
                break;
            case RoomTypeId.Library:
                ResearchTreeRules.ReleaseStored(world, database, tiles, owner);   // Library_OnFreed (0x004E17E0)
                break;
            case RoomTypeId.CombatPit when context is not null:
                Systems.CombatPitSystem.ReleaseAttached(context, place => tiles.Contains(place.TileIndex));
                break;
        }
    }

    /// <summary>The Prison's slot +0x09 (<c>0x004E2B30</c>) sets <c>Activation</c> (<c>+0x59</c>) when
    /// the room is one tile (<c>+0xA7</c> = 1), so a Prison has it from its first tile on, whether
    /// built or loaded with the map, whose tiles are inserted one by one (<c>0x004C5C30</c>).</summary>
    private static void Activate(WorldState world, List<int> chain)
    {
        if (chain.Count != 1)
        {
            return;
        }

        world.TileAtIndex(chain[0]).PrisonDoor |= JailBreakRules.Activated;
    }

    /// <summary>Puts a room's door byte and the given auto-close count (the joined room's, 0x004ECB70 keeps no absorbed room's) on its lowest tile and clears them and the Casino's party from
    /// every tile; returns the lowest.</summary>
    private static int KeepDoor(WorldState world, List<int> chain, byte door, long animationTick = 0, byte closeCount = 0)
    {
        int lowest = int.MaxValue;
        foreach (int t in chain)
        {
            ref TileState tile = ref world.TileAtIndex(t);
            animationTick = Math.Max(animationTick, tile.PrisonDoorAnimationTick);
            tile.PrisonDoorAnimationTick = 0;
            tile.PrisonDoorCloseCount = 0;
            (tile.PrisonDoor, tile.CasinoParty, tile.CasinoPartyStartTick) = (0, 0, 0);
            tile.CasinoSetting = 0;
            lowest = Math.Min(lowest, t);
        }

        world.TileAtIndex(lowest).PrisonDoor = door;
        world.TileAtIndex(lowest).PrisonDoorAnimationTick = animationTick;
        world.TileAtIndex(lowest).PrisonDoorCloseCount = closeCount;
        return lowest;
    }

    /// <summary><c>0x004ED7B0</c>, for a tile that has just stopped being a tile of the room with
    /// <paramref name="terrain"/> and <paramref name="owner"/>: the room's other tiles are taken in
    /// their old chain order and inserted again one by one by <see cref="Added"/>'s rule, each joining
    /// those already re-inserted or a room that stood apart beside it. The old id is freed first
    /// (<c>0x004ED9FA</c>), so the first piece takes it again. A cut room comes back as several, and
    /// <c>0x004ED440</c> gives each the old room's share of health
    /// (<see cref="RoomHealthRules.SharePercent"/>);
    /// <paramref name="lost"/> is the leaving tile's part of the old deficit.</summary>
    public static void Removed(
        WorldState world, GameDatabase database, int tileIndex, byte terrain, PlayerId owner, RoomDef room, int lost,
        SimRandom? stream = null, SimulationContext? context = null)
    {
        NativeThingTag oldTag = world.TileAtIndex(tileIndex).RoomTag;
        var old = new HashSet<int>();
        for (int d = 0; d < Dx.Length; d++)
        {
            int n = Neighbour(world, tileIndex, d);
            if (n >= 0 && !old.Contains(n) && Same(world, n, terrain, owner) && world.TileAtIndex(n).RoomTag == oldTag)
            {
                Fill(world, n, old);
            }
        }

        // Each piece is constructed afresh (Room_Construct, 0x004E3800), which clears the ruin bit.
        foreach (int tile in old)
        {
            world.TileAtIndex(tile).RoomRuined = false;
            world.TileAtIndex(tile).HeartPortalGemCreated = false;
            world.TileAtIndex(tile).BurnStage = 0;   // each is set as a room tile again (0x004507B5)
        }

        // The share is taken of the room as it was, the leaving tile still counted (0x004ED54F).
        int size = old.Count + 1;
        foreach (int tile in old)
        {
            lost += world.TileAtIndex(tile).RoomHealthLost;
        }

        int health = (RoomHealthRules.StartPerTile(database, room) * size) - lost;
        int percent = RoomHealthRules.SharePercent(health, RoomHealthRules.MaxPerTile(database, room) * size);

        int[] order = [.. old];
        Sort(world, order);
        // The old room is freed (0x004ED9FA).
        Free(world, database, room, [.. old, tileIndex], owner, context);
        world.RoomTags.Release(oldTag);
        world.TileAtIndex(tileIndex).RoomTag = default;
        foreach (int tile in old)
        {
            world.TileAtIndex(tile).RoomTag = default;
        }

        var pieceOf = new Dictionary<int, Piece>(order.Length);
        var pieces = new List<Piece>();
        var emptied = new HashSet<int>(old);
        foreach (int tile in order)
        {
            Piece? joined = null;
            for (int d = 0; d < Dx.Length; d++)
            {
                int n = Neighbour(world, tile, d);
                if (n < 0)
                {
                    continue;
                }

                if (!pieceOf.TryGetValue(n, out Piece? other))
                {
                    if (old.Contains(n) || !Same(world, n, terrain, owner))
                    {
                        continue;
                    }

                    // A room that stood apart: 0x004ED320 asks only for the type and the owner.
                    List<int> beside = Fill(world, n, []);
                    Sort(world, beside);
                    other = new Piece(beside, world.TileAtIndex(n).RoomTag, RoomFields.Of(world, beside), StoodApart: true);
                    foreach (int moved in beside)
                    {
                        pieceOf[moved] = other;
                    }

                    pieces.Add(other);
                }

                if (joined is null)
                {
                    joined = other;
                    joined.Tiles.Add(tile);
                    pieceOf[tile] = joined;
                }
                else if (!ReferenceEquals(other, joined))
                {
                    if (other.StoodApart)
                    {
                        Free(world, database, room, other.Tiles, owner, context);
                        emptied.UnionWith(other.Tiles);
                    }

                    foreach (int moved in other.Tiles)
                    {
                        joined.Tiles.Add(moved);
                        pieceOf[moved] = joined;
                    }

                    world.RoomTags.Release(other.Tag);
                    pieces.Remove(other);
                }
            }

            if (joined is null)
            {
                var alone = new Piece([tile], world.RoomTags.Take(), RoomFields.Constructed(world, room), StoodApart: false);
                pieceOf[tile] = alone;
                pieces.Add(alone);
            }
        }

        // 0x004ED440 restores the old room's saved words to each piece, the Prison's Activation
        // (0x004ED68B) among them, before the piece's slot +0x09 runs (0x004ED76C). A Casino's party
        // (+0x3D, +0x41, +0x45) is not among them: Room_Construct zeroes it, so every piece starts
        // without one, and the keeper's party count, which only the party's end lowers, stays raised.
        ref TileState leaving = ref world.TileAtIndex(tileIndex);
        byte door = leaving.PrisonDoor;
        long animationTick = leaving.PrisonDoorAnimationTick;
        foreach (int tile in old)
        {
            animationTick = Math.Max(animationTick, world.TileAtIndex(tile).PrisonDoorAnimationTick);
            // Room_Construct zeroes +0x49..+0x66 and the restore keeps only +0x59/+0x5D: no piece keeps the count.
            world.TileAtIndex(tile).PrisonDoorCloseCount = 0;
        }

        leaving.PrisonDoorAnimationTick = 0;
        leaving.PrisonDoorCloseCount = 0;
        (leaving.WorkshopSteamTimer, leaving.WorkshopSmokeTimer, leaving.WorkshopLavaBubblingTimer, leaving.WorkshopLavaSpillTimer) = (0, 0, 0, 0);
        leaving.HatcheryLastGeneratedTick = 0;
        leaving.HatcheryStartupIntervalTicks = 0;
        (leaving.PitAmbientShortTicks, leaving.PitAmbientLongTicks, leaving.PitPreviousStandingCount, leaving.PitFightSeenTick) = (0, 0, 0, 0);
        (leaving.PrisonDoor, leaving.CasinoParty, leaving.CasinoPartyStartTick) = (0, 0, 0);
        leaving.CasinoSetting = 0;
        foreach (int tile in old)
        {
            door |= world.TileAtIndex(tile).PrisonDoor;
        }
        // Room_OnFreed deletes the auto-placed objects; each piece's Room_Rebuild places its own (ADR-0672).
        RoomFurniture.Delete(world, [.. old, tileIndex]);

        // A freed room's store was emptied with it (0x004D9670); each piece banks what lies on it (0x004ED76C).
        foreach (Piece piece in pieces)
        {
            RoomHealthRules.SetPiece(world, database, room, piece.Tiles, percent);
            Grow(world, database, piece.Tiles, piece.Tag, piece.Fields with { Door = door }, piece.Tiles.FindAll(emptied.Contains),
                stream, context);
            world.TileAtIndex(piece.Tiles.Min()).PrisonDoorAnimationTick = animationTick;
            if (room.TypeId == RoomTypeId.Prison)
            {
                Activate(world, piece.Tiles);
            }
        }
    }

    /// <summary>One room of those a removal leaves: a new one, or one that stood beside the old.</summary>
    private sealed record Piece(List<int> Tiles, NativeThingTag Tag, RoomFields Fields, bool StoodApart);

    /// <summary>What a saved game's load does to the chains (<c>0x0044F4C0</c>, <c>0x00452BD0</c>):
    /// every room tile is re-added row by row to the room it was saved in (<c>0x00452CDE</c>), with no
    /// merge, so each chain becomes its tiles in row-major order — order 0 here. Each room keeps its id,
    /// and the free ids are in the reset's order again.</summary>
    public static void AsLoaded(WorldState world)
    {
        var used = new HashSet<ushort>();
        for (int i = 0; i < world.TileCount; i++)
        {
            ref TileState tile = ref world.TileAtIndex(i);
            tile.SlabOrder = 0;
            used.Add(tile.RoomTag.Value);
        }

        world.RoomTags.Refill(used);
    }

    /// <summary><c>0x004C7380</c>'s wave over a dragged rectangle: from the second corner, one
    /// diagonal at a time (<c>|x − x2| + |y − y2|</c>), and along each diagonal from x2 toward x1.
    /// It ends at the first corner. Selling (<c>0x004C7160</c>) sweeps the same way.</summary>
    public static List<TilePos> Wave(int x1, int y1, int x2, int y2)
    {
        int dx = Math.Abs(x1 - x2), dy = Math.Abs(y1 - y2);
        int sx = x2 <= x1 ? 1 : -1, sy = y2 <= y1 ? 1 : -1;
        var tiles = new List<TilePos>((dx + 1) * (dy + 1));
        for (int e = 0; e <= dx + dy; e++)
        {
            for (int i = Math.Max(0, e - dy); i <= Math.Min(e, dx); i++)
            {
                tiles.Add(new TilePos(x2 + (i * sx), y2 + ((e - i) * sy)));
            }
        }

        return tiles;
    }

    /// <summary>Relinks a rebuilt room and stamps its size change, as <c>Room_Construct</c> and the
    /// three tile rebuilds' <c>0x004E4480</c> write the game turn to <c>room+0x9F</c>.</summary>
    private static void Stamp(WorldState world, List<int> chain)
    {
        long now = world.CurrentTick.Value;
        foreach (int tile in chain)
        {
            ref TileState state = ref world.TileAtIndex(tile);
            state.SlabOrder = world.NextSlabOrder++;
            state.RoomSizeChangedTick = now;
        }
        world.NotifyRoomTilesChanged(chain);
    }

    /// <summary><c>Room_MergeNeighbours</c> (<c>0x004EC900</c>), run only after an Imp's conversion: the
    /// taken room keeps its id, its chain and its fields, and takes in each touching room of its type and
    /// owner behind its tail, rebuilt after each (<c>0x004ECA86</c>-<c>0x004ECB1D</c>). The next tile is read
    /// before a tile's neighbours are (<c>0x004EC970</c>), so what is absorbed from the tail is not walked
    /// in its turn.</summary>
    internal static void MergeNeighbours(WorldState world, GameDatabase database, RoomInstance room, SimulationContext? context)
    {
        List<int> chain = [.. Order(world, room)];
        var taken = new HashSet<int>(chain);
        byte terrain = world.TileAtIndex(chain[0]).TerrainId;
        PlayerId owner = world.TileAtIndex(chain[0]).OwnerPlayerId;
        for (int i = 0, next; i >= 0; i = next)
        {
            next = i + 1 < chain.Count ? i + 1 : -1;
            for (int d = 0; d < Dx.Length; d++)
            {
                int n = Neighbour(world, chain[i], d);
                if (n < 0 || taken.Contains(n) || !Same(world, n, terrain, owner))
                {
                    continue;
                }

                var fields = RoomFields.Of(world, chain);
                List<int> other = Fill(world, n, taken);
                Sort(world, other);
                world.RoomTags.Release(world.TileAtIndex(n).RoomTag);
                chain.AddRange(other);
                Grow(world, database, chain, room.Tag, fields, other, context?.Rng, context);
            }
        }
    }

    /// <summary>The room's <c>GameTickLastOnChangeSize</c> (<c>room+0x9F</c>); every tile of a room
    /// carries the stamp of its last rebuild.</summary>
    public static long SizeChangedTick(WorldState world, RoomInstance room)
    {
        long stamp = 0;
        foreach (int tile in room.TileIndices)
        {
            stamp = Math.Max(stamp, world.TileAtIndex(tile).RoomSizeChangedTick);
        }

        return stamp;
    }

    /// <summary>Whether tile <paramref name="a"/> comes before <paramref name="b"/> in a room's chain.</summary>
    internal static bool Before(WorldState world, int a, int b)
    {
        int oa = world.TileAtIndex(a).SlabOrder, ob = world.TileAtIndex(b).SlabOrder;
        return oa != ob ? oa < ob : a < b;
    }

    private static void Sort(WorldState world, int[] tiles)
    {
        Array.Sort(tiles, (a, b) => Before(world, a, b) ? -1 : a == b ? 0 : 1);
    }

    private static void Sort(WorldState world, List<int> tiles)
    {
        tiles.Sort((a, b) => Before(world, a, b) ? -1 : a == b ? 0 : 1);
    }

    private static int Neighbour(WorldState world, int tile, int d)
    {
        int x = (tile % world.Width) + Dx[d], y = (tile / world.Width) + Dy[d];
        return world.Contains(x, y) ? (y * world.Width) + x : -1;
    }

    /// <summary>The neighbour test of <c>0x0044F5D0</c>: a room of the type and owner. Ours compares the
    /// terrain, which names one room type each in the shipped data.</summary>
    private static bool Same(WorldState world, int tile, byte terrain, PlayerId owner)
    {
        ref TileState t = ref world.TileAtIndex(tile);
        return t.TerrainId == terrain && t.OwnerPlayerId == owner;
    }

    /// <summary>The tiles of <paramref name="start"/>'s room, orthogonally connected, not entering
    /// <paramref name="taken"/>, which gains them.</summary>
    private static List<int> Fill(WorldState world, int start, HashSet<int> taken)
    {
        byte terrain = world.TileAtIndex(start).TerrainId;
        PlayerId owner = world.TileAtIndex(start).OwnerPlayerId;
        NativeThingTag tag = world.TileAtIndex(start).RoomTag;
        var tiles = new List<int> { start };
        taken.Add(start);
        for (int i = 0; i < tiles.Count; i++)
        {
            for (int d = 0; d < Dx.Length; d++)
            {
                int n = Neighbour(world, tiles[i], d);
                if (n >= 0 && !taken.Contains(n) && Same(world, n, terrain, owner) && world.TileAtIndex(n).RoomTag == tag)
                {
                    taken.Add(n);
                    tiles.Add(n);
                }
            }
        }

        return tiles;
    }
}
