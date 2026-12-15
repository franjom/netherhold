// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary><c>World_ApplyModeStartupRules</c> <c>0x0050C800</c>: what a skirmish or multiplayer lobby changes in a
/// loaded level, once, after its records are placed and before the first creature event. Its blocks 1, 2 and 4 also
/// run in the campaign and leave ours as it is.</summary>
/// <remarks>A restored game does not come back here. DK2 runs the time limit and the slots again on a load, so the
/// limit starts over and the slots are whatever the process last held; ours keeps the saved state (ADR-0832).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/skirmish-startup.md#2-the-blocks-in-order")]
public static class SkirmishStartupRules
{
    private const int SecondsPerMinute = 60;

    /// <summary>The players the computer runs: every computer slot, and a human slot or player 3 whose own PLAYERS
    /// record says so, since neither touches that flag.</summary>
    public static IReadOnlySet<PlayerId> ComputersOf(SkirmishSettings settings, IReadOnlyList<PlayerDef> players)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(players);
        var computers = new HashSet<PlayerId>();
        foreach (PlayerDef player in players)
        {
            var id = new PlayerId(player.PlayerId);
            if (player.IsComputerKeeper || settings.SlotOf(id).IsComputer)
            {
                computers.Add(id);
            }
        }

        return computers;
    }

    public static void Apply(WorldState world, GameDatabase database, SkirmishSettings settings, IReadOnlySet<PlayerId> computers)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(computers);
        if (world.GameMode is not (GameMode.Skirmish or GameMode.Multiplayer))
        {
            return;
        }

        world.HeartDefeatDisposition = settings.LoseHeart;
        SeedExploration(world, database, settings.FogOfWar, computers);
        world.SessionRules = settings.Rules;
        if (settings.DurationMinutes != 0)
        {
            world.Triggers.LevelTimeLimit = settings.DurationMinutes * SecondsPerMinute * SimulationTiming.OriginalTicksPerGameSecond;
        }

        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            if (player.IsKeeper)
            {
                ApplyLists(world, database, settings, player);
            }
        }

        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            if (settings.SlotOf(player) == SkirmishSlot.Empty)
            {
                // 0x0050CBC9: the full health in the keeper's own name, so nobody is credited.
                world.DamageHeart(player, database[VariableTypeId.DungeonHeartObjectHealth], player);
            }
        }

        ApplyTeams(world, settings, computers);
    }

    /// <summary>Block 3. DK2 keeps one explored bit a tile, the local player's. Ours keeps one a player: fog off
    /// explores the map for everyone (<c>0x00451EF0</c>), and the seed (<c>0x00451FD0</c>) runs for the local
    /// player and every other human keeper, each being local on their own machine.</summary>
    private static void SeedExploration(WorldState world, GameDatabase database, bool fogOfWar, IReadOnlySet<PlayerId> computers)
    {
        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            if (!fogOfWar)
            {
                for (int i = 0; i < world.TileCount; i++)
                {
                    world.TileAtIndex(i).SetExploredBy(player);
                }
            }
            else if (player.IsKeeper && (player == world.LocalPlayerId || !computers.Contains(player)))
            {
                SeedOwnLand(world, database, player);
            }
        }
    }

    /// <summary><c>0x00451FD0</c>: a player's own tiles, the four neighbours of each that is not solid, and terrain
    /// flagged <see cref="TerrainFlags.AlwaysExplored"/>; then the map's outer edge is hidden again.</summary>
    private static void SeedOwnLand(WorldState world, GameDatabase database, PlayerId player)
    {
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                TerrainDef terrain = database.TerrainById(tile.TerrainId);
                if (tile.OwnerPlayerId != player)
                {
                    if ((terrain.Flags & TerrainFlags.AlwaysExplored) != 0)
                    {
                        tile.SetExploredBy(player);
                    }

                    continue;
                }

                tile.SetExploredBy(player);
                if (!terrain.IsSolid)
                {
                    Explore(world, x, y - 1, player);
                    Explore(world, x, y + 1, player);
                    Explore(world, x - 1, y, player);
                    Explore(world, x + 1, y, player);
                }
            }
        }

        for (int x = 0; x < world.Width; x++)
        {
            world.Tile(x, 0).ClearExploredBy(player);
            world.Tile(x, world.Height - 1).ClearExploredBy(player);
        }

        for (int y = 0; y < world.Height; y++)
        {
            world.Tile(0, y).ClearExploredBy(player);
            world.Tile(world.Width - 1, y).ClearExploredBy(player);
        }
    }

    private static void Explore(WorldState world, int x, int y, PlayerId player)
    {
        if (world.Contains(x, y))
        {
            world.Tile(x, y).SetExploredBy(player);
        }
    }

    /// <summary>Block 8, for one keeper: every row of the five lists. A type no row names keeps what the level gave.</summary>
    private static void ApplyLists(WorldState world, GameDatabase database, SkirmishSettings settings, PlayerId player)
    {
        foreach (SkirmishListRow row in settings.CreaturePools)
        {
            PortalRules.ResetPool(world, database, player, row.TypeId, unchecked((byte)row.Value));
        }

        foreach (SkirmishListRow row in settings.Rooms)
        {
            world.SetOrAddAvailability(player, AvailabilityKind.Room, row.TypeId, row.Value);
        }

        foreach (SkirmishListRow row in settings.Doors)
        {
            world.SetOrAddAvailability(player, AvailabilityKind.Door, row.TypeId, row.Value);
        }

        for (int i = 0; i < settings.Traps.Count; i++)
        {
            // DK2 passes the row's number, not its type (0x0050CAF7), so Jack In The Box's value, twelfth in the
            // list, lands on trap 12. Suspected DK2 defect: unfiled (docs/research/functions/0050C800.md).
            byte trap = unchecked((byte)(i + 1));
            if (database.Traps.ContainsKey(trap))
            {
                world.SetOrAddAvailability(player, AvailabilityKind.Trap, trap, settings.Traps[i].Value);
            }
        }

        foreach (SkirmishListRow row in settings.Spells)
        {
            world.SetOrAddAvailability(player, AvailabilityKind.Spell, row.TypeId, row.Value);
        }
    }

    /// <summary>Block 10. Two teamed keepers no computer runs are allied, and every player is allied with the
    /// neutral one.</summary>
    private static void ApplyTeams(WorldState world, SkirmishSettings settings, IReadOnlySet<PlayerId> computers)
    {
        // DK2 asks of the last player no computer runs, not of the one in hand, whether it is the neutral one
        // (0x0050CCC8): a computer keeper met straight after it is left out. Suspected DK2 defect: unfiled.
        PlayerId lastHuman = PlayerIds.Unowned;
        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            if (!computers.Contains(player))
            {
                lastHuman = player;
                foreach (PlayerId other in world.ActivePlayerOrder)
                {
                    if (player.IsKeeper && other.IsKeeper && player != other && !computers.Contains(other)
                        && AreTeamed(settings, player, other))
                    {
                        world.SetAllied(player, other.Value, allied: true);
                    }
                }
            }

            if (lastHuman != PlayerIds.Neutral && world.HasPlayer(PlayerIds.Neutral))
            {
                world.SetAllied(player, PlayerIds.Neutral, allied: true);
            }
        }
    }

    private static bool AreTeamed(SkirmishSettings settings, PlayerId player, PlayerId other)
    {
        foreach (SkirmishTeam team in settings.Teams)
        {
            if ((team.First == player && team.Second == other) || (team.First == other && team.Second == player))
            {
                return true;
            }
        }

        return false;
    }
}
