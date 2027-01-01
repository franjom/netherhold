// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Where a keeper's gold physically is.</summary>
/// <remarks>
/// <para>Rule: a player has no gold counter. Gold is always somewhere — a
/// treasury tile, a dungeon-heart tile, a floor pile (<see cref="FloorGold"/>)
/// or a creature's hands (<see cref="CreatureState.GoldHeld"/>, Q31) — so a
/// keeper with no treasury cannot keep any, and the table's three limits are
/// <i>per tile</i> (ADR-0015, docs/research/rooms-and-gold.md).</para>
/// <para>Deviates: a treasury tile's gold is object type 3 in the original;
/// ours keeps it in the tile. <see cref="Deposit"/>
/// works in tile-index order, <b>ours not DK2's</b>;
/// the carrier's target is chosen by <see cref="DepositTileAlongChain"/>.</para>
/// </remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/rooms-and-gold.md")]
public static class GoldStore
{
    /// <summary>
    /// How much gold one tile can hold, <b>ignoring the shape of the room it is
    /// in</b>. Keyed on the room the tile's terrain belongs to, not on a terrain
    /// id: the two variables are named for the treasury and the dungeon heart, so
    /// the room type is the data's own vocabulary. Every other tile holds nothing.
    /// <para>Prefer the overload taking a tile index. This one cannot see that
    /// nine of a dungeon heart's tiles are the raised platform and hold nothing
    /// (Q52), so it over-reports a heart by 9000. It survives for the one caller
    /// with a tile and no map — the spill when a tile stops being a store —
    /// where a platform tile can never have had gold to spill.</para>
    /// </summary>
    public static int Capacity(GameDatabase database, in TileState tile)
    {
        RoomDef? room = RoomRules.RoomOn(database, tile);
        return room?.TypeId switch
        {
            RoomTypeId.Treasury => database[VariableTypeId.MaxGoldPerTreasuryTile],
            RoomTypeId.DungeonHeart => database[VariableTypeId.MaxGoldPerDungeonHeartTile],
            _ => 0,
        };
    }

    /// <summary>
    /// How much gold the tile at <paramref name="tileIndex"/> can hold, given
    /// the room it is part of.
    /// <para>Where a dungeon heart's 16000 comes from (Q52, ADR-0027): a heart
    /// is 5x5 and its middle 3x3 is the platform the structure stands on, so
    /// sixteen tiles store <c>MaxGoldPerDungeonHeartTile</c>'s 1000 and nine
    /// store nothing. CONFIRMED by the owner, who measured a treasury-less keeper
    /// topping out at 16000. A treasury has no platform, so every tile counts;
    /// the geometry is asked of the room <i>instance</i>, so a partly destroyed
    /// heart answers sensibly rather than by a hardcoded 16.</para>
    /// </summary>
    public static int Capacity(WorldState world, GameDatabase database, int tileIndex)
    {
        return Capacity(world, database, tileIndex, RoomIndex.RoomAt(world, database, tileIndex));
    }

    /// <summary>
    /// The same, for a caller that has already worked out which room the tile is
    /// in — a loop over every tile should build the index once rather than
    /// flood-filling per tile.
    /// </summary>
    public static int Capacity(
        WorldState world, GameDatabase database, int tileIndex, RoomInstance? room)
    {
        if (room is null)
        {
            return 0;
        }

        // A ruined heart holds nothing: DK2's gold sum skips a heart whose +0x9A bit 0
        // is set, and that bit is the ruin (Q263, win-and-defeat.md §4).
        if (room.Definition.TypeId == RoomTypeId.DungeonHeart && RoomRules.IsRuined(world, room))
        {
            return 0;
        }

        int perTile = room.Definition.TypeId switch
        {
            RoomTypeId.Treasury => database[VariableTypeId.MaxGoldPerTreasuryTile],
            RoomTypeId.DungeonHeart => database[VariableTypeId.MaxGoldPerDungeonHeartTile],
            _ => 0,
        };

        if (perTile == 0)
        {
            return 0;
        }

        if (room.Definition.TypeId != RoomTypeId.DungeonHeart)
        {
            return perTile;
        }

        return room.IsCentrePlatform(tileIndex % world.Width, tileIndex / world.Width)
            ? 0
            : perTile;
    }

    /// <summary>Room left in the tile at <paramref name="tileIndex"/>.</summary>
    public static int SpaceIn(WorldState world, GameDatabase database, int tileIndex)
    {
        return Math.Max(0, Capacity(world, database, tileIndex) - world.TileAtIndex(tileIndex).GoldHeld);
    }

    private static int SpaceIn(
        WorldState world, GameDatabase database, int tileIndex, RoomInstance? room)
    {
        return Math.Max(0, Capacity(world, database, tileIndex, room)
                    - world.TileAtIndex(tileIndex).GoldHeld);
    }

    /// <summary>Room left in one tile, ignoring room shape. See the note on <see cref="Capacity(GameDatabase, in TileState)"/>.</summary>
    public static int SpaceIn(GameDatabase database, in TileState tile)
    {
        return Math.Max(0, Capacity(database, tile) - tile.GoldHeld);
    }


    /// <summary>
    /// Puts as much of <paramref name="amount"/> into <i>this one tile</i> as it
    /// will take, and returns how much went in.
    ///
    /// <para>The carrier's version of <see cref="Deposit"/>, and the closer to
    /// DK2: an imp walks to a tile and puts its load there, so the tile is
    /// chosen by the walk. Which gold survives a treasury being partly destroyed
    /// is therefore a consequence of where imps walked. HYPOTHESIS (Q35):
    /// nearest tile with spillover to another, which the owner flagged as
    /// belief.</para>
    /// </summary>
    public static int DepositInto(
        WorldState world, GameDatabase database, int tileIndex, int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        int put = Math.Min(SpaceIn(world, database, tileIndex), amount);
        ref TileState destination = ref world.TileAtIndex(tileIndex);
        if (put > 0 && destination.GoldHeld == 0)
        {
            MakePile(world, ref destination);
        }

        destination.GoldHeld += put;
        return put;
    }

    /// <summary>A store pile is an object in DK2, made with the tile's first gold (<c>0x004F3D8C</c>,
    /// <c>0x004F41C3</c>): it takes the next thing slot and goes to the head of its tile's chain.</summary>
    private static void MakePile(WorldState world, ref TileState tile)
    {
        tile.StoreGoldLinkOrder = ++world.NextTileLinkOrder;
        tile.StoreGoldTag = world.ThingSlots.Take();
    }

    /// <summary>The pile goes with its last gold (<c>0x004F4510</c>) and frees its slot. Nothing while gold is left.
    /// DK2 only marks the pile dead there (vtable <c>+0x20</c>), and the turn's removal pass frees the slot; ours frees it
    /// at once, so a thing made between the two in one turn could take it when the slot cursor stands on it.</summary>
    internal static void FreeEmptiedPile(WorldState world, ref TileState tile)
    {
        if (tile.GoldHeld == 0)
        {
            tile.StoreGoldLinkOrder = 0;
            world.ThingSlots.Release(tile.StoreGoldTag);
            tile.StoreGoldTag = NativeThingTag.None;
        }
    }

    /// <summary>Everything <paramref name="playerId"/> can spend.</summary>
    public static int Total(WorldState world, PlayerId playerId)
    {
        long total = 0;
        for (int i = 0; i < world.TileCount; i++)
        {
            ref TileState tile = ref world.TileAtIndex(i);
            if (tile.OwnerPlayerId == playerId)
            {
                total += tile.GoldHeld;
            }
        }
        return (int)Math.Min(total, int.MaxValue);
    }

    /// <summary>
    /// How much more this player could store, across every tile they own.
    ///
    /// Builds the room index once rather than flood-filling per tile, which is
    /// the whole reason <see cref="RoomIndex.Build"/> exists alongside
    /// <see cref="RoomIndex.RoomAt"/>.
    /// </summary>
    public static int SpaceFor(WorldState world, GameDatabase database, PlayerId playerId)
    {
        long space = 0;
        foreach ((int index, RoomInstance room) in StoreTilesOf(world, database, playerId))
        {
            space += SpaceIn(world, database, index, room);
        }

        return (int)Math.Min(space, int.MaxValue);
    }

    /// <summary>The carrier's tile search after it picks a room (<c>0x00464400</c>): from a random
    /// chain tile follow the links, wrapping, to the first tile that takes a carrier; -1 once back
    /// at the start. A tile takes one when nothing lies on it, or when its store pile holds less
    /// than the Treasury tile cap, on a Heart too, so a full Heart rim tile (1000) passes. Ours
    /// keeps a store pile as <see cref="TileState.GoldHeld"/>; DK2 deletes a pile its last gold
    /// leaves (<c>0x004F4510</c>, vtable <c>+0x20</c>), so a tile holding gold has a pile. A Heart's
    /// builder <c>0x004DB700</c> stands objects on its chain tiles 7, 16 and 18 (Arch Pillars) and
    /// 12 (the heart, its obstacle and the arches), which ours does not keep as objects; those
    /// tiles never take a carrier.</summary>
    public static int DepositTileAlongChain(WorldState world, GameDatabase database,
        RoomInstance room, int startTile)
    {
        int[] chain = SlabChain.Order(world, room);
        int start = Array.IndexOf(chain, startTile);
        if (start < 0)
        {
            return -1;
        }

        int cap = database[VariableTypeId.MaxGoldPerTreasuryTile];
        HashSet<int> occupied = ObjectTiles(world, room, chain);

        for (int step = 0; step < chain.Length; step++)
        {
            int tile = chain[(start + step) % chain.Length];
            int held = world.TileAtIndex(tile).GoldHeld;
            if (held > 0 ? held < cap : !occupied.Contains(tile))
            {
                return tile;
            }
        }
        return -1;
    }

    /// <summary>The tiles something lies on, as the chain searches see them: every linked object's,
    /// and on a Heart the builder's (<see cref="HeartBuilderTiles"/>).</summary>
    internal static HashSet<int> ObjectTiles(WorldState world, RoomInstance room, int[] chain)
    {
        var occupied = new HashSet<int>();
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileLink.IsLinked)
            {
                occupied.Add(thing.TileLink.TileIndex);
            }
        }

        if (room.Definition.TypeId == RoomTypeId.DungeonHeart)
        {
            foreach (int position in HeartBuilderTiles)
            {
                if (position < chain.Length)
                {
                    occupied.Add(chain[position]);
                }
            }
        }

        return occupied;
    }

    /// <summary>The chain positions <c>0x004DB700</c> stands its objects on: Arch Pillars (94) at 7,
    /// 16 and 18, and the heart (13), its obstacle (100) and decorations at 12.</summary>
    private static readonly int[] HeartBuilderTiles = [7, 12, 16, 18];

    /// <summary>Fills one room's tiles in chain order from its head, and returns what did not fit:
    /// the room deposit <c>0x004F4090</c>, which walks the chain once and, in a heart, skips the
    /// platform (<c>0x004DA1B0</c>). <paramref name="rng"/> is the world stream, for the draw a new
    /// store pile takes (<see cref="PutOn"/>); null at level load, where DK2's draws are not
    /// modelled (the stream's seeding against the THINGS load is unread).</summary>
    public static int FillAlongChain(
        WorldState world, GameDatabase database, RoomInstance room, int amount, SimRandom? rng = null,
        SimulationContext? context = null)
    {
        int left = amount;
        foreach (int tile in SlabChain.Order(world, room))
        {
            if (left <= 0)
            {
                break;
            }

            left -= PutOn(world, database, room, tile, left, rng, context);
        }
        return Math.Max(0, left);
    }

    /// <summary>The same walk from a given tile of the room, wrapping once, and what did not fit:
    /// the deposit <c>0x004F3C60</c> the store sweep hands a loose pile to, from the pile's tile
    /// (gold-on-the-floor.md §11).</summary>
    public static int FillAlongChainFrom(WorldState world, GameDatabase database, RoomInstance room,
        int startTile, int amount, SimRandom? rng, SimulationContext? context = null)
    {
        int[] chain = SlabChain.Order(world, room);
        int start = Math.Max(0, Array.IndexOf(chain, startTile));
        int left = amount;
        for (int step = 0; step < chain.Length && left > 0; step++)
        {
            left -= PutOn(world, database, room, chain[(start + step) % chain.Length], left, rng, context);
        }

        return Math.Max(0, left);
    }

    /// <summary>The positive, flag-zero room transaction at a nonzero tile in <c>0x004BA420</c>:
    /// fixed shares over the native player room list, then one neutral floor pile for the remainder.
    /// Returns only what the rooms accepted; zero is a no-op. A zero-coordinate origin is DK2's direct
    /// money credit, which ours stores first-fit (<see cref="Deposit"/>) and, as DK2, returns 0 for; negative transactions
    /// are outside this helper. DK2-059 is deliberately mirrored:
    /// every room receives the pass offer, even after an earlier room accepted part (ADR-0783).</summary>
    /// <remarks>Store piles use the existing tile representation; native object-allocation refusal is not modelled.</remarks>
    public static int DepositRoomTransaction(SimulationContext context, PlayerId playerId, TilePos origin, int amount)
    {
        if (amount == 0)
        {
            return 0;
        }
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Only positive room transactions are supported.");
        }
        WorldState world = context.World;
        if (!world.Contains(origin))
        {
            throw new ArgumentOutOfRangeException(nameof(origin), origin, "Room transactions require a tile inside the map.");
        }

        if (origin.X == 0 || origin.Y == 0)
        {
            // DK2 credits a zero coordinate to the player's money (+0x7E) with no store and returns 0 (0x004BA618). Ours
            // keeps money only in stores, so it stores what fits and loses what does not; the edge rows are rock in every
            // shipped map, so no room tile is sold there.
            Deposit(world, context.Database, playerId, amount);
            return 0;
        }
        IReadOnlyList<RoomInstance> rooms = RoomLists.Of(world, context.Database, playerId);
        // The native byte increment wraps at 255 Treasuries, bypassing every store, including the Heart.
        byte divisor = unchecked((byte)(rooms.Count(room => room.Definition.TypeId == RoomTypeId.Treasury) + 1));
        int remaining = amount;
        if (divisor == 0 && world.Availability(playerId, AvailabilityKind.Room, (int)RoomTypeId.Treasury) == RoomNeedRules.Available)
        {
            RoomNeedRules.Post(context, playerId, PlayerMessageKind.RoomNeeded, RoomTypeId.Treasury);
        }
        while (remaining > 0 && divisor != 0)
        {
            int share = remaining / divisor;
            int offered = share == 0 ? remaining : share;
            int beforePass = remaining;
            foreach (RoomInstance room in rooms)
            {
                if (remaining <= 0)
                {
                    break;
                }
                if (room.Definition.TypeId != RoomTypeId.Treasury
                    && (room.Definition.TypeId != RoomTypeId.DungeonHeart || RoomRules.IsRuined(world, room)))
                {
                    continue;
                }
                int left = FillAlongChainFrom(world, context.Database, room, SlabChain.FirstSlab(world, room),
                    offered, context.Rng, context);
                remaining -= offered - left;
            }
            if (remaining == beforePass)
            {
                break;
            }
        }
        if (remaining > 0)
        {
            RoomNeedRules.GoldLeftOver(context, playerId);
            FloorGold.Drop(world, context.Database, world.TileIndex(origin), remaining);
        }
        return amount - remaining;
    }
    /// <summary>The whole deposit <c>0x004F3C60</c>: nothing at all into a ruined Heart; otherwise
    /// <see cref="FillAlongChainFrom"/>, and what the tiles cannot take goes down as a new neutral
    /// pile on <paramref name="tile"/> at one of eight points drawn on the world stream (line 0x196,
    /// table <c>0x006A2FA0</c>). Returns what went into the store.</summary>
    public static int DepositFrom(SimulationContext context, RoomInstance room, int tile, int amount)
    {
        return DepositFrom(context.World, context.Database, room, tile, amount, context.Rng, context);
    }

    /// <summary>The same with the world stream passed in; with none, no angle or overflow point is drawn.</summary>
    public static int DepositFrom(WorldState world, GameDatabase database, RoomInstance room, int tile, int amount,
        SimRandom? rng, SimulationContext? context = null)
    {
        if (amount <= 0 || !Accepts(world, room))
        {
            return 0;
        }

        int left = FillAlongChainFrom(world, database, room, tile, amount, rng, context);
        if (left > 0 && FloorGold.Drop(world, database, tile, left) is ObjectState pile && rng is not null)
        {
            pile.Cell = OverflowCells[rng.NextInt(OverflowCells.Length)];
        }

        return amount - left;
    }

    /// <summary>A Treasury's slot <c>+0x0D</c>, run by <c>Room_TransferOwnership</c> after the tiles change
    /// hands (<c>0x004F3C40</c>, ADR-0668): <c>Store_EmptyToFloor</c> (<c>0x004F38C0</c>) turns each store
    /// pile into a floor pile on its tile, debiting its old keeper; the tally is zeroed; then
    /// <c>0x004F3B60</c> walks the room's tiles in chain order and deposits every floor pile (object 1)
    /// on each through <see cref="DepositFrom(WorldState, GameDatabase, RoomInstance, int, int, SimRandom?, SimulationContext?)"/>
    /// into the room, now the captor's. So the gold changes hands, loose gold on the tiles is banked
    /// with it, and each refilled tile draws a fresh pile angle. Within a tile DK2 walks its thing
    /// list, newest first (<c>Thing_LinkToTile</c> <c>0x004B4E70</c> links at the head): the emptied
    /// store pile, then the older floor piles newest first. A Treasury of the captor's beside it joins only
    /// after this, and only on an Imp's conversion (<see cref="SlabChain.MergeNeighbours"/>).</summary>
    public static void Recapture(WorldState world, GameDatabase database, RoomInstance captured, SimRandom? rng,
        SimulationContext? context = null)
    {
        if (captured.Definition.TypeId != RoomTypeId.Treasury)
        {
            return;
        }

        if (RoomIndex.RoomAt(world, database, captured.TileIndices[0]) is not { } room)
        {
            return;
        }

        int[] chain = SlabChain.Order(world, captured);
        var stored = new (int Gold, NativeThingTag Slot)[chain.Length];
        for (int i = 0; i < chain.Length; i++)
        {
            stored[i] = EmptyToFloor(world, chain[i]);
        }

        BankFloorGold(world, database, room, chain, stored, rng, context);
    }

    /// <summary>A Treasury's slot <c>+0x09</c>, which <c>Room_OnTilesChanged</c> (<c>0x004E4480</c>) runs
    /// after every rebuild of its tiles (ADR-0669): <c>0x004F3B60</c> banks every floor pile on them.
    /// A room a rebuild frees, the old room a removal splits or one a join absorbs, is first emptied by
    /// the Treasury's slot <c>+0x05</c> (<c>0x004D9670</c>, <c>Store_EmptyToFloor</c>), so the store gold on
    /// <paramref name="freed"/> goes down and back in with the rest.</summary>
    public static void BankFloorGold(WorldState world, GameDatabase database, IReadOnlyList<int> tiles,
        IReadOnlyCollection<int>? freed, SimRandom? rng, SimulationContext? context = null)
    {
        if (tiles.Count == 0)
        {
            return;
        }

        if (database.RoomByTerrain(world.TileAtIndex(tiles[0]).TerrainId)?.TypeId != RoomTypeId.Treasury)
        {
            return;
        }

        if (RoomIndex.RoomAt(world, database, tiles[0]) is not { } room)
        {
            return;
        }

        int[] chain = SlabChain.Order(world, room);
        (int Gold, NativeThingTag Slot)[]? emptied = null;
        if (freed is { Count: > 0 })
        {
            emptied = new (int Gold, NativeThingTag Slot)[chain.Length];
            for (int i = 0; i < chain.Length; i++)
            {
                if (freed.Contains(chain[i]))
                {
                    emptied[i] = EmptyToFloor(world, chain[i]);
                }
            }
        }
        BankFloorGold(world, database, room, chain, emptied, rng, context);
    }

    /// <summary><c>0x004F38C0</c> for one tile: its store pile becomes a floor pile, made (<c>0x004F3946</c>) before the
    /// store pile is freed (<c>0x004F3984</c>). The caller banks it at once, so ours keeps only its gold and its slot.</summary>
    private static (int Gold, NativeThingTag Slot) EmptyToFloor(WorldState world, int tileIndex)
    {
        ref TileState tile = ref world.TileAtIndex(tileIndex);
        int gold = tile.GoldHeld;
        NativeThingTag slot = gold > 0 ? world.ThingSlots.Take() : NativeThingTag.None;
        tile.GoldHeld = 0;
        tile.StoreGoldHeading = null;
        FreeEmptiedPile(world, ref tile);
        return (gold, slot);
    }

    /// <summary><c>0x004F3B60</c>'s walk: chain tile by tile, a tile's things newest first
    /// (<c>Thing_LinkToTile</c> <c>0x004B4E70</c> links at the head), each floor pile deposited from
    /// its tile. <paramref name="emptied"/> is the store gold just emptied on each tile, its newest pile.</summary>
    private static void BankFloorGold(WorldState world, GameDatabase database, RoomInstance room, int[] chain,
        (int Gold, NativeThingTag Slot)[]? emptied, SimRandom? rng, SimulationContext? context)
    {
        // One pass over the things: each chain tile's floor piles, oldest first.
        var position = new Dictionary<int, int>(chain.Length);
        for (int i = 0; i < chain.Length; i++)
        {
            position[chain[i]] = i;
        }

        var piles = new List<ObjectState>?[chain.Length];
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.ObjectTypeId == FloorGold.FloorGoldObjectId && !thing.InHand && thing.CarriedByCreatureId < 0
                && position.TryGetValue(thing.TileIndex, out int at))
            {
                (piles[at] ??= []).Add(thing);
            }
        }

        for (int i = 0; i < chain.Length; i++)
        {
            if (emptied is not null && emptied[i].Gold > 0)
            {
                DepositFrom(world, database, room, chain[i], emptied[i].Gold, rng, context);
                world.ThingSlots.Release(emptied[i].Slot);
            }

            if (piles[i] is not { } loose)
            {
                continue;
            }

            for (int k = loose.Count - 1; k >= 0; k--)   // newest first, as the tile's list
            {
                ObjectState pile = loose[k];
                DepositFrom(world, database, room, chain[i], pile.GoldHeld, rng, context);
                world.RemoveObject(pile.Id);   // after the deposit (0x004F3BF4, 0x004F3BD1)
            }
        }
    }

    /// <summary>The ruin test both deposits and the gold store state <c>0x0049F730</c> make first
    /// (room <c>+0x9A</c> bit 0): a ruined Heart takes nothing.</summary>
    public static bool Accepts(WorldState world, RoomInstance room)
    {
        return room.Definition.TypeId != RoomTypeId.DungeonHeart || !RoomRules.IsRuined(world, room);
    }

    /// <summary>The eight points a deposit's leftover is put at, in DK2's table order
    /// (<c>0x006A2FA0</c>: each coordinate 0x3FF, 0x7FF or 0xBFF, never both 0x7FF), as the
    /// third-of-a-tile cells they lie in.</summary>
    private static readonly byte[] OverflowCells = [6, 7, 8, 3, 0, 1, 2, 5];

    /// <summary>One tile of either deposit: a storing tile (a Treasury's, a live Heart's rim) with
    /// no store pile gets one, and creating it draws rand(0x800) on the world stream for the pile's
    /// angle (<c>0x004F3C60</c> source line 0x14F, <c>0x004F4090</c> line 0x207), before the gold goes in.
    /// Before that draw both ask for the room definition's effect (<c>+0x425</c>: Treasury 60, Gold
    /// Earn Creation; Heart none) at the tile centre, Z 0, heading 0, for the room's owner; whether
    /// the effect itself draws on the world stream is not modelled.</summary>
    private static int PutOn(
        WorldState world, GameDatabase database, RoomInstance room, int tile, int amount, SimRandom? rng,
        SimulationContext? context = null)
    {
        int capacity = Capacity(world, database, tile, room);
        if (capacity == 0)
        {
            return 0;
        }

        ref TileState state = ref world.TileAtIndex(tile);
        if (state.GoldHeld == 0)
        {
            MakePile(world, ref state);
            context?.RequestEffect("gold store", ViewEffectRequest.AtTileCentre(
                new EffectId(room.Definition.RoomEffect425Id), room.OwnerPlayerId,
                world.TilePosition(tile), new Fp32(0)));
            state.StoreGoldHeading = rng is null ? null : (ushort)rng.NextInt(0x800);
        }
        int put = Math.Min(Math.Max(0, capacity - state.GoldHeld), amount);
        state.GoldHeld += put;
        return put;
    }

    /// <summary>
    /// Stores as much of <paramref name="amount"/> as this player's tiles will
    /// take, and returns how much was stored.
    ///
    /// A shortfall is the caller's problem to report. Nothing here invents a
    /// destination for gold that has nowhere to go.
    /// </summary>
    public static int Deposit(WorldState world, GameDatabase database, PlayerId playerId, int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        int remaining = amount;
        foreach ((int index, RoomInstance room) in StoreTilesOf(world, database, playerId))
        {
            if (remaining <= 0)
            {
                break;
            }

            int space = SpaceIn(world, database, index, room);
            if (space <= 0)
            {
                continue;
            }

            int put = Math.Min(space, remaining);
            ref TileState tile = ref world.TileAtIndex(index);
            if (tile.GoldHeld == 0)
            {
                MakePile(world, ref tile);
            }

            tile.GoldHeld += put;
            remaining -= put;
        }

        return amount - remaining;
    }

    /// <summary>
    /// Every tile this player owns that is part of a room, paired with the room,
    /// in ascending tile order.
    ///
    /// One sweep of the map, and the tile order is what makes
    /// <see cref="Deposit"/> and <see cref="TryWithdraw"/> reproducible. That
    /// order is <b>ours, not DK2's</b> — see the note on the class.
    /// </summary>
    private static List<(int Index, RoomInstance Room)> StoreTilesOf(
        WorldState world, GameDatabase database, PlayerId playerId)
    {
        var result = new List<(int, RoomInstance)>();

        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.OwnerPlayerId != playerId)
            {
                continue;
            }

            foreach (int index in room.TileIndices)
            {
                result.Add((index, room));
            }
        }

        result.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return result;
    }


    /// <summary>Action 119 (<c>0x00514100</c>): the issuer pays the smaller of the request and all its gold, and the
    /// target is paid it at its Heart, where what its stores cannot hold falls as a pile. Both then hear of it.
    /// DK2 tests neither the sign nor the target (ADR-0783); its panel sends neither.</summary>
    /// <remarks>A negative request, which only a forged packet holds, takes the target's gold: DK2 pays it to the
    /// issuer outside any store, ours stores what fits.</remarks>
    public static void Give(SimulationContext context, Commands.GiveGoldCommand command)
    {
        WorldState world = context.World;
        int amount = Math.Min(command.Amount.Value, Total(world, command.PlayerId));
        if (amount < 0)
        {
            Deposit(world, context.Database, command.PlayerId, -amount);
            Spend(world, context.Database, command.Target, -amount);
        }
        else
        {
            Spend(world, context.Database, command.PlayerId, amount);
            (ushort x, ushort y) = ManaRemovalLifecycle.HeartTile(world, context.Database, command.Target);
            DepositRoomTransaction(context, command.Target, new TilePos(x, y), amount);
        }

        world.Messages.Post(world, command.PlayerId.Value, PlayerMessageKind.MultiplayerTransfer, 6, command.TargetMessageData);
        world.Messages.Post(world, command.Target.Value, PlayerMessageKind.MultiplayerTransfer, 7, command.PlayerId.Value);
    }

    /// <summary>The spend of <c>Player_ChangeGold</c> (<c>0x004BA420</c>) with flag 0 and no tile:
    /// passes over the player's Treasuries and unruined Heart, each giving min(remaining over
    /// Treasuries + 1, its gold), or up to the whole remainder when that share is 0, from its
    /// tiles in slab-chain order (<c>0x004F4510</c>), until a pass takes nothing. Returns what it
    /// took, which may be less than asked (computer-keeper-management.md §13).</summary>
    public static int Spend(WorldState world, GameDatabase database, PlayerId playerId, int amount)
    {
        IReadOnlyList<RoomInstance> rooms = RoomLists.Of(world, database, playerId);
        int treasuries = 0;
        foreach (RoomInstance room in rooms)
        {
            if (room.Definition.TypeId == RoomTypeId.Treasury)
            {
                treasuries++;
            }
        }

        // 0x004BA65F: a byte, so 255 Treasuries make it 0 and nothing is taken.
        byte divisor = unchecked((byte)(treasuries + 1));
        if (divisor == 0)
        {
            return 0;
        }

        int remaining = amount, taken = 0;
        while (remaining > 0)
        {
            int share = remaining / divisor, pass = 0;
            foreach (RoomInstance room in rooms)
            {
                if (room.Definition.TypeId != RoomTypeId.Treasury
                    && (room.Definition.TypeId != RoomTypeId.DungeonHeart || RoomRules.IsRuined(world, room)))
                {
                    continue;
                }

                int held = 0;
                foreach (int tile in room.TileIndices)
                {
                    held += world.TileAtIndex(tile).GoldHeld;
                }

                int take = Math.Min(share == 0 ? remaining : share, held);
                if (take == 0)
                {
                    continue;
                }

                TakeAlongChain(world, room, take);
                remaining -= take; taken += take; pass += take;
            }
            if (pass == 0)
            {
                break;
            }
        }
        return taken;
    }

    private static void TakeAlongChain(WorldState world, RoomInstance room, int amount)
    {
        foreach (int tile in SlabChain.Order(world, room))
        {
            if (amount <= 0)
            {
                return;
            }

            ref TileState state = ref world.TileAtIndex(tile);
            int take = Math.Min(state.GoldHeld, amount);
            state.GoldHeld -= take;
            FreeEmptiedPile(world, ref state);
            amount -= take;
        }
    }

    /// <summary>A purchase, a training charge or a Casino payment: refused whole when the keeper's money
    /// (<c>player+0x7E</c>) is below <paramref name="amount"/>, else spent as <see cref="Spend"/> shares it out.</summary>
    public static bool TryWithdraw(WorldState world, GameDatabase database, PlayerId playerId, int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (Total(world, playerId) < amount)
        {
            return false;
        }

        Spend(world, database, playerId, amount);
        return true;
    }
}
