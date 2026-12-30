// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Mana income uses per-player running terrain gain and cap words (mana.md, Q521).
/// Terrain and owner writes preserve room and bridge residuals; current tiles alone
/// cannot reconstruct the words. A Heart adds 30 before the income cap; upkeep is
/// deducted afterwards. The stored-mana ceiling is separate (Q37).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/mana.md")]
public static class ManaRules
{
    /// <summary>Player_AddMana (0x004C19C0): a debit floors at zero; a credit caps at the ceiling.</summary>
    public static void Add(GameDatabase database, ref PlayerState player, ManaAmount amount, bool debit = false)
    {
        // Native signed arithmetic wraps for hostile packet amounts, including negating int.MinValue.
        int change = unchecked(debit ? -amount.Value : amount.Value);
        int result = unchecked(player.Mana + change);
        player.Mana = change < 0 ? Math.Max(0, result) : Math.Min(Threshold(database), result);
    }

    /// <summary>Heart destruction, 004DA77B-004DA7A5: credit the destroyer before debiting the owner.
    /// The HUD totals book the full captured amount even when the destroyer's mana hits its ceiling.</summary>
    internal static void TransferHeartMana(GameDatabase database, WorldState world, PlayerId owner,
        PlayerId destroyer, ManaAmount amount)
    {
        if (!world.HasPlayer(destroyer) || destroyer == owner)
        {
            return;
        }

        ref PlayerState winner = ref world.Player(destroyer);
        Add(database, ref winner, amount);
        winner.OneShotManaGained += amount.Value;
        ref PlayerState loser = ref world.Player(owner);
        Add(database, ref loser, amount, debit: true);
        loser.OneShotManaSpent += amount.Value;
    }

    /// <summary>A creature that dies possessed costs its keeper <c>DeathWhenPossessingManaReduction</c>
    /// (variable 111), <c>0x00488112</c>-<c>0x00488136</c>. Mana stops at zero, but the whole amount
    /// counts as a one-shot loss.</summary>
    internal static void ChargePossessedDeath(GameDatabase database, ref PlayerState keeper)
    {
        var cost = new ManaAmount((ushort)database[VariableTypeId.DeathWhenPossessingManaReduction]);
        Add(database, ref keeper, cost, debit: true);
        keeper.OneShotManaSpent += cost.Value;
    }

    /// <summary>Action 120 (0x005141B0): debit then credit, even for negative amounts or self-gifts.
    /// DK2 omits sign and target validation; the unchecked target lookup is intentional (ADR-0783).
    /// A target at its ceiling discards excess mana.</summary>
    public static void Give(GameDatabase database, WorldState world, Commands.GiveManaCommand command)
    {
        ref PlayerState issuer = ref world.Player(command.PlayerId);
        var amount = new ManaAmount(Math.Min(command.Amount.Value, issuer.Mana));
        Add(database, ref issuer, amount, debit: true);
        Add(database, ref world.Player(command.Target), amount);
        world.Messages.Post(world, command.PlayerId.Value, PlayerMessageKind.MultiplayerTransfer, 6, command.TargetMessageData);
        world.Messages.Post(world, command.Target.Value, PlayerMessageKind.MultiplayerTransfer, 7, command.PlayerId.Value);
    }

    // 0x455C2A tests these exact terrain ids, not room-placement flags. Mods with
    // bridge-like flags on other ids do not earn this bonus (00455B90.md).
    private static bool HasBridgeBonus(byte terrainId)
    {
        return terrainId is 0x11 or 0x1A;
    }

    /// <summary>Terrain-write half of player +0x10E2; must run before any owner change.</summary>
    public static void SetTerrain(WorldState world, GameDatabase database, ref TileState tile, byte terrainId)
    {
        RecordTerrainChange(world, database, tile, terrainId);
        tile.TerrainId = terrainId;
    }

    internal static void RecordTerrainChange(WorldState world, GameDatabase database, in TileState tile, byte terrainId)
    {
        if (tile.TerrainId == terrainId || !world.HasPlayer(tile.OwnerPlayerId))
        {
            return;
        }

        TerrainDef old = database.TerrainById(tile.TerrainId);
        TerrainDef next = database.TerrainById(terrainId);
        ref PlayerState player = ref world.Player(tile.OwnerPlayerId);
        if (!old.IsRoom && !next.IsRoom)
        {
            if (tile.OwnerPlayerId != PlayerIds.Unowned)
            {
                player.TerrainManaGainPerSecond += (short)next.ManaGain
                    - (tile.TerrainId == 0 ? 0 : (short)old.ManaGain);
            }
        }
        else if (HasBridgeBonus(terrainId))
        {
            player.TerrainManaGainPerSecond++;
        }
        else if (HasBridgeBonus(tile.TerrainId))
        {
            player.TerrainManaGainPerSecond--;
        }
    }

    /// <summary>Owner-write half: transfers only the current definition's words, leaving room and bridge leftovers.</summary>
    public static void SetOwner(WorldState world, GameDatabase database, ref TileState tile, PlayerId owner)
    {
        if (tile.OwnerPlayerId == owner)
        {
            return;
        }

        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        if (tile.OwnerPlayerId != PlayerIds.Unowned && world.HasPlayer(tile.OwnerPlayerId))
        {
            ref PlayerState old = ref world.Player(tile.OwnerPlayerId);
            old.TerrainManaGainPerSecond -= (short)terrain.ManaGain;
            old.TerrainManaGainCapBonus -= (short)terrain.MaxManaGain;
        }
        if (world.HasPlayer(owner))
        {
            ref PlayerState next = ref world.Player(owner);
            next.TerrainManaGainPerSecond += (short)terrain.ManaGain;
            next.TerrainManaGainCapBonus += (short)terrain.MaxManaGain;
        }
        tile.OwnerPlayerId = owner.Value;
    }

    internal static void RecordTileChange(WorldState world, GameDatabase database, in TileState before, in TileState after)
    {
        TileState accounting = before;
        SetTerrain(world, database, ref accounting, after.TerrainId);
        SetOwner(world, database, ref accounting, after.OwnerPlayerId);
    }

    internal static void InitializeTerrainRates(WorldState world, GameDatabase database)
    {
        for (int i = 0; i < world.TileCount; i++)
        {
            ref TileState tile = ref world.TileAtIndex(i);
            TerrainDef terrain = database.TerrainById(tile.TerrainId);
            if (world.HasPlayer(tile.OwnerPlayerId))
            {
                ref PlayerState owner = ref world.Player(tile.OwnerPlayerId);
                if (tile.OwnerPlayerId != PlayerIds.Unowned)
                {
                    owner.TerrainManaGainPerSecond += (short)terrain.ManaGain;
                    owner.TerrainManaGainCapBonus += (short)terrain.MaxManaGain;
                }
                // Map_LoadTileRecord lays the hazard, then builds the room for its owner;
                // Map_SetRoomTile therefore credits map bridges just like newly built ones.
                if (terrain.IsRoom && HasBridgeBonus(tile.TerrainId))
                {
                    owner.TerrainManaGainPerSecond++;
                }
            }
        }
    }
    /// <summary>Standalone tile estimate retained for tile-only callers. World income cannot
    /// be reconstructed from current tiles: it uses the per-player running rate (ADR-0334).
    /// This estimate excludes bridge bonuses and income left behind by ownership changes.</summary>
    public static int GainPerSecond(GameDatabase database, in TileState tile)
    {
        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        return terrain.ManaGain + (terrain.IsRoom ? tile.KeptManaGain : 0);
    }

    /// <summary>The most mana any one keeper may gain in a second, whatever they own. The cap is
    /// per keeper, not level-wide: one keeper's dungeon does not throttle another's.
    /// CONFIRMED (owner, 2026-08-29, Q38).</summary>
    public static int MaxGainPerSecond(GameDatabase database)
    {
        return database[VariableTypeId.MaximumManaGainPerSecond];
    }

    /// <summary>What a keeper's dungeon heart generates per second, on top of their
    /// land. Counted once per keeper, not per heart tile, so a 5×5 heart is worth 30 a
    /// second and not 750.</summary>
    public static int HeartGainPerSecond(GameDatabase database)
    {
        return database[VariableTypeId.DungeonHeartManaGenerationIncreasePerSecond];
    }

    /// <summary>The terrain a dungeon heart is made of, or null if this database has
    /// none (only a synthetic one). Names the room <i>type</i>, as
    /// <see cref="GoldStore.Capacity"/> does — the variable is itself named for the dungeon heart — but never a terrain id: that is read out of the room record.</summary>
    public static byte? DungeonHeartTerrainId(GameDatabase database)
    {
        foreach (RoomDef room in database.Rooms.Values)
        {
            if (room.TypeId == RoomTypeId.DungeonHeart)
            {
                return room.TerrainId;
            }
        }

        return null;
    }

    /// <summary>The mana ceiling, player <c>+0x10EA</c>: <b>200000 for every keeper</b>,
    /// CONFIRMED by observation, and it does not grow with the dungeon. A clamp, not a soft
    /// ceiling: a lump sum such as <c>SpecialIncreaseManaAmount</c> (50000) can lift mana above
    /// it, and the next second whose net is not negative cuts it back in one step
    /// (<see cref="ApplyOneSecond"/>, Q545). <c>ExcessManaDecreaseRatePerSecond</c> has no
    /// absolute-address reader but its loader; a table-relative one is not excluded.</summary>
    public static int Threshold(GameDatabase database)
    {
        return database[VariableTypeId.MaximumManaThreshold];
    }

    /// <summary>Running terrain rate plus the heart, capped per keeper; indexed like <see cref="WorldState.PlayerAtIndex"/>.</summary>
    public static int[] GainPerSecondByPlayerIndex(WorldState world, GameDatabase database)
    {
        int[] gain = new int[world.PlayerCount];
        bool[] hasHeart = new bool[world.PlayerCount];
        byte? heartTerrain = DungeonHeartTerrainId(database);

        // owner id -> index into gain, or -1. Tile ownership is a byte, so 256 slots
        // cover every value a tile can hold without a search per tile.
        Span<int> indexOfOwner = stackalloc int[256];
        indexOfOwner.Fill(-1);
        for (int i = 0; i < world.PlayerCount; i++)
        {
            indexOfOwner[world.PlayerAtIndex(i).PlayerId.Value] = i;
        }

        for (int i = 0; i < world.TileCount; i++)
        {
            ref TileState tile = ref world.TileAtIndex(i);
            int player = indexOfOwner[tile.OwnerPlayerId];
            if (player < 0)
            {
                continue;
            }

            // A flag rather than a count: however many tiles a heart covers it is one
            // heart, and a keeper never has two.
            if (tile.TerrainId == heartTerrain)
            {
                hasHeart[player] = true;
            }
        }

        int fromHeart = hasHeart.Contains(true) ? HeartGainPerSecond(database) : 0;
        for (int i = 0; i < gain.Length; i++)
        {
            ref PlayerState player = ref world.PlayerAtIndex(i);
            gain[i] = Math.Min(player.TerrainManaGainPerSecond + (hasHeart[i] ? fromHeart : 0),
                GainCapPerSecond(database, player));
        }

        return gain;
    }

    /// <summary>A keeper's income cap, player <c>+0x10DE</c>: <see cref="MaxGainPerSecond"/> plus the
    /// <c>MaxManaGain</c> its tiles add (ADR-0334).</summary>
    public static int GainCapPerSecond(GameDatabase database, in PlayerState player)
    {
        return MaxGainPerSecond(database) + player.TerrainManaGainCapBonus;
    }

    /// <summary>What one imp costs its keeper per second, for as long as it is alive:
    /// <b>7</b>, CONFIRMED (owner, 2026-08-30, Q53) from the mana orb reading 28 with
    /// four imps and 35 with five, which fixes the rate and the per-second unit at once.
    /// Read from the <b>Create Imp spell record</b> rather than written here — the upkeep
    /// is not on the CREATURES record at all, and the giveaway is that the same column holds 2000 for Summon Horny, the figure the community reports for a Horned Reaper.</summary>
    public static int ImpUpkeepPerSecond(GameDatabase database)
    {
        return database.RequireKeeperSpell(KeeperSpellName.CreateImp).ManaUpkeepPerSecond;
    }

    /// <summary>What one completed trap costs its keeper per second: definition <c>+0x96</c>
    /// (<c>Traps.kwd</c> <c>0x202</c>, a signed word), added to the player's <c>+0x10D6</c> at
    /// completion (<c>0x004C1B60</c>) and taken off at its cleanup (<c>0x004C1B90</c>), so the
    /// sum over the completed traps standing. Owner-measured (Q59): Spike and Sentry 5,
    /// Fireburst and Freeze 10, Lightning 25.</summary>
    public static int TrapUpkeepPerSecond(TrapDef definition)
    {
        return (short)definition.ManaUpkeepPerSecond;
    }

    /// <summary>What every player pays per second to keep the imps and traps they have, indexed
    /// to match <see cref="WorldState.PlayerAtIndex"/>. Charged for <b>every</b> imp,
    /// including the free ones a keeper never paid for — the owner's four starting imps
    /// drain 28 — so the floor is free to fill and not free to keep, which is the
    /// pressure the imp economy is built around.</summary>
    public static int[] UpkeepPerSecondByPlayerIndex(WorldState world, GameDatabase database)
    {
        return UpkeepPerSecondByPlayerIndex(world, database, world.CurrentTick.Next);
    }

    /// <summary>Upkeep evaluated at a specific turn, including the prepaid Call to Arms boundary.</summary>
    public static int[] UpkeepPerSecondByPlayerIndex(WorldState world, GameDatabase database, GameTick atTick)
    {
        int[] upkeep = ImpAndTrapUpkeepPerSecondByPlayerIndex(world, database);
        uint turn = unchecked((uint)atTick.Value);
        for (int i = 0; i < world.PlayerCount; i++)
        {
            upkeep[i] += PossessionRules.UpkeepPerSecond(world, database, world.PlayerAtIndex(i));
            upkeep[i] += CallToArmsRules.UpkeepPerSecond(world, database, world.PlayerAtIndex(i), turn);
            upkeep[i] += ReaperRules.UpkeepPerSecond(world, database, world.PlayerAtIndex(i));
        }
        return upkeep;
    }

    /// <summary>The two rates a keeper's HUD shows. The red one is <c>0x004C17A0</c>: the upkeep and whatever spells,
    /// traps and the like have cost since the last payment. The green one is <c>0x004C1770</c>: what the land brings
    /// in and everything in the red one but the imps and traps, up to the income cap. So a spell just paid for shows
    /// in both until <see cref="Systems.ManaSystem"/> next pays.</summary>
    /// <remarks>Heart transfers book one-shot gains (<c>+0x10EE</c>); other gain producers remain Q1285.</remarks>
    public static (ManaPerSecond Income, ManaPerSecond Upkeep) ShownRates(WorldState world, GameDatabase database, int playerIndex)
    {
        ref PlayerState player = ref world.PlayerAtIndex(playerIndex);
        int running = UpkeepPerSecondByPlayerIndex(world, database, world.CurrentTick)[playerIndex];
        int impsAndTraps = ImpAndTrapUpkeepPerSecondByPlayerIndex(world, database)[playerIndex];
        int upkeep = running + player.OneShotManaSpent;
        int income = GainPerSecondByPlayerIndex(world, database)[playerIndex] + upkeep - impsAndTraps + player.OneShotManaGained;
        return (new ManaPerSecond(Math.Min(income, GainCapPerSecond(database, player))), new ManaPerSecond(upkeep));
    }

    /// <summary>The imp (<c>+0x10D2</c>) and completed-trap (<c>+0x10D6</c>) part of the drain,
    /// which <c>0x004C10E0</c> also holds back from the mana a possession must be paid from.</summary>
    public static int[] ImpAndTrapUpkeepPerSecondByPlayerIndex(WorldState world, GameDatabase database)
    {
        int[] upkeep = new int[world.PlayerCount];
        SumImpAndTrapUpkeep(world, database, upkeep);
        return upkeep;
    }

    /// <summary>One player's part of <see cref="ImpAndTrapUpkeepPerSecondByPlayerIndex"/>, for a caller that asks every turn.</summary>
    public static int ImpAndTrapUpkeepPerSecond(WorldState world, GameDatabase database, PlayerId playerId)
    {
        Span<int> upkeep = stackalloc int[world.PlayerCount];
        SumImpAndTrapUpkeep(world, database, upkeep);
        for (int i = 0; i < upkeep.Length; i++)
        {
            if (world.PlayerAtIndex(i).PlayerId == playerId)
            {
                return upkeep[i];
            }
        }

        return 0;
    }

    private static void SumImpAndTrapUpkeep(WorldState world, GameDatabase database, Span<int> upkeep)
    {
        upkeep.Clear();
        Span<int> indexOfOwner = stackalloc int[256];
        indexOfOwner.Fill(-1);
        for (int i = 0; i < world.PlayerCount; i++)
        {
            indexOfOwner[world.PlayerAtIndex(i).PlayerId.Value] = i;
        }

        // +0x10D6: the completed traps' upkeep, summed as Mana_UpkeepPerSecond (0x004C17A0) sums it.
        // DK2 registers it for any owner but pays keepers alone (0x004B9EC0); this loop pays every
        // player, so a hero's traps are left out rather than drain what DK2 never charges.
        IReadOnlyList<TrapState> traps = world.Traps;
        for (int i = 0; i < traps.Count; i++)
        {
            TrapState trap = traps[i];
            int owner = indexOfOwner[trap.PlayerId];
            if (owner < 0 || !PlayerIds.IsKeeper(trap.PlayerId) || trap.UnderConstruction || !database.Traps.TryGetValue(trap.TrapId, out TrapDef? definition))
            {
                continue;
            }

            upkeep[owner] += TrapUpkeepPerSecond(definition);
        }

        int perImp = ImpUpkeepPerSecond(database);
        if (perImp == 0)
        {
            return;
        }

        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState creature = creatures[i];
            int player = indexOfOwner[creature.OwnerPlayerId];
            if (player < 0)
            {
                continue;
            }

            // 0x004C1AE0 and 0x004C1B20 are called for creature type 1 alone: a keeper's Dwarf costs nothing.
            if (creature.CreatureTypeId == Combat.CombatRules.ImpCreatureTypeId && !CreatureDeathRules.IsCorpse(creature))
            {
                upkeep[player] += perImp;
            }
        }
    }

    /// <summary>One second of mana for one player: what their land earned, less upkeep. Returns
    /// the change applied. <see cref="MaxGainPerSecond"/> caps the gain, not the net (a full
    /// keeper's orb read exactly 200000 with +400 and −297). <paramref name="upkeepInsideCap"/>
    /// (possession, Call to Arms, Reaper) joins the gain before the <c>+0x10DE</c> cap and leaves
    /// after it (<c>0x004C113D</c>–<c>0x004C1169</c>). The net is then clamped
    /// (<c>0x004C11C1</c>–<c>0x004C11E7</c>): one not negative cuts mana to the ceiling in one step,
    /// however far a lump sum lifted it; a negative one floors it at zero, so mana above the
    /// ceiling falls by the upkeep alone (Q545). See mana.md.</summary>
    public static int ApplyOneSecond(
        GameDatabase database, ref PlayerState player, int gainPerSecond, int upkeepPerSecond = 0, int upkeepInsideCap = 0)
    {
        int before = player.Mana;
        long income = upkeepInsideCap > 0
            ? Math.Min((long)gainPerSecond + upkeepInsideCap, GainCapPerSecond(database, player))
            : gainPerSecond;
        long net = income - upkeepPerSecond;
        long mana = before + net;
        if (net >= 0)
        {
            mana = Math.Min(mana, Threshold(database));
        }

        player.Mana = (int)Math.Max(0, mana);
        return player.Mana - before;
    }
}
