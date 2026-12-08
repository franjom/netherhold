// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Players;

namespace DK2.PlayerRuns;

/// <summary>Independent observation reachability and privileged per-tick worker accounting for run reports.</summary>
internal sealed class PlayerMiningDiagnostics
{
    // The campaign player's default engagement distance is four; digging keeps one more tile clear.
    internal const int VisibleThreatClearanceTiles = 5;
    private readonly GameDatabase _database;
    private readonly PlayerId _player;
    private bool _reachableGold, _markedGold;
    private long _idleSpan, _postOpeningIdleSpan;

    public PlayerMiningDiagnostics(GameDatabase database, PlayerId player)
    {
        _database = database;
        _player = player;
    }

    public long TotalReachableGoldTicks { get; private set; }
    public long IdleGoldTicks { get; private set; }
    public long FullStorageGoldTicks { get; private set; }
    public long PostOpeningFullStorageGoldTicks { get; private set; }
    public int GoldReleased { get; private set; }
    public long MarkedUnworkedGoldTicks { get; private set; }
    public long PostOpeningMarkedUnworkedGoldTicks { get; private set; }
    public long LongestIdleGoldSpan { get; private set; }
    public long PostOpeningReachableGoldTicks { get; private set; }
    public long PostOpeningIdleGoldTicks { get; private set; }
    public long LongestPostOpeningIdleGoldSpan { get; private set; }
    public long? FirstMiningTick { get; private set; }
    public bool NeverStartedMining
    {
        get { return FirstMiningTick is null; }
    }

    public void Observe(PlayerObservation observation)
    {
        _reachableGold = HasReachableGold(observation);
        _markedGold = false;
        PlayerTileGrid grid = observation.Tiles;
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                PlayerTile tile = grid[new TilePos(x, y)];
                const PlayerTileFlags markedGold = PlayerTileFlags.Known | PlayerTileFlags.GoldSeam | PlayerTileFlags.Tagged;
                if ((tile.Flags & markedGold) == markedGold) { _markedGold = true; return; }
            }
        }
    }

    public void AfterTick(WorldState world, GameTick tick)
    {
        GoldReleased = world.Player(_player).GoldMined;
        bool storageHasRoom = GoldStore.SpaceFor(world, _database, _player) > 0;
        if (!storageHasRoom) { FullStorageGoldTicks++; }
        bool mining = false;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.OwnerPlayerId == _player.Value && creature.Health > 0 && !creature.InHand && !creature.Possessed
                && creature.Dk2StateId == ImpStates.For(TileWorkKind.MineGold).Work
                && (_database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsWorker) != 0)
            {
                mining = true;
                break;
            }
        }
        if (mining) { FirstMiningTick ??= tick.Value; }
        bool markedUnworked = _markedGold && !mining;
        if (markedUnworked) { MarkedUnworkedGoldTicks++; }
        bool idle = storageHasRoom && _reachableGold && !_markedGold && !mining;
        if (_reachableGold) { TotalReachableGoldTicks++; }
        if (idle) { IdleGoldTicks++; }
        _idleSpan = idle ? _idleSpan + 1 : 0;
        LongestIdleGoldSpan = Math.Max(LongestIdleGoldSpan, _idleSpan);
        if (NeverStartedMining) { return; }
        if (!storageHasRoom) { PostOpeningFullStorageGoldTicks++; }
        if (markedUnworked) { PostOpeningMarkedUnworkedGoldTicks++; }
        if (_reachableGold) { PostOpeningReachableGoldTicks++; }
        if (idle) { PostOpeningIdleGoldTicks++; }
        _postOpeningIdleSpan = idle ? _postOpeningIdleSpan + 1 : 0;
        LongestPostOpeningIdleGoldSpan = Math.Max(LongestPostOpeningIdleGoldSpan, _postOpeningIdleSpan);
    }

    private static bool HasReachableGold(PlayerObservation observation)
    {
        PlayerTileGrid grid = observation.Tiles;
        var blocked = new HashSet<TilePos>(observation.Doors
            .Where(door => door.Locked || door.Owner != observation.Stamp.Player).Select(door => door.Tile));
        foreach (PlayerVisibleTrap trap in observation.EnemyTraps)
        {
            int reach = trap.ReachTiles;
            for (int y = Math.Max(0, trap.Tile.Y - reach); y <= Math.Min(grid.Height - 1, trap.Tile.Y + reach); y++)
            {
                for (int x = Math.Max(0, trap.Tile.X - reach); x <= Math.Min(grid.Width - 1, trap.Tile.X + reach); x++)
                {
                    int dx = x - trap.Tile.X, dy = y - trap.Tile.Y;
                    // A tile is exposed when its centre lies within reach plus half a tile.
                    long diameter = 2L * reach + 1;
                    if (4 * ((long)dx * dx + (long)dy * dy) <= diameter * diameter) { blocked.Add(new TilePos(x, y)); }
                }
            }
        }
        foreach (PlayerVisibleThing thing in observation.Things)
        {
            if (!IsVisibleThreat(observation, thing)) { continue; }
            int reach = VisibleThreatClearanceTiles;
            for (int y = Math.Max(0, thing.Tile.Y - reach); y <= Math.Min(grid.Height - 1, thing.Tile.Y + reach); y++)
            {
                for (int x = Math.Max(0, thing.Tile.X - reach); x <= Math.Min(grid.Width - 1, thing.Tile.X + reach); x++)
                {
                    blocked.Add(new TilePos(x, y));
                }
            }
        }
        var reached = new HashSet<TilePos>();
        var pending = new Queue<TilePos>();
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var at = new TilePos(x, y);
                PlayerTile tile = grid[at];
                if (tile.Owner == observation.Stamp.Player && (tile.Flags & PlayerTileFlags.Solid) == 0 && Traversable(at))
                {
                    reached.Add(at);
                    pending.Enqueue(at);
                }
            }
        }
        while (pending.TryDequeue(out TilePos at))
        {
            if ((grid[at].Flags & (PlayerTileFlags.GoldSeam | PlayerTileFlags.Diggable))
                == (PlayerTileFlags.GoldSeam | PlayerTileFlags.Diggable)) { return true; }
            Visit(new TilePos(at.X - 1, at.Y));
            Visit(new TilePos(at.X + 1, at.Y));
            Visit(new TilePos(at.X, at.Y - 1));
            Visit(new TilePos(at.X, at.Y + 1));
        }
        return false;

        bool Traversable(TilePos at)
        {
            if (!grid.Contains(at) || blocked.Contains(at)) { return false; }
            PlayerTile tile = grid[at];
            return tile.IsKnown && (tile.Flags & (PlayerTileFlags.Water | PlayerTileFlags.Lava)) == 0
                && (tile.Owner == observation.Stamp.Player || tile.Owner.Value is PlayerIds.Neutral or PlayerIds.Unowned)
                && ((tile.Flags & PlayerTileFlags.Solid) == 0 || (tile.Flags & PlayerTileFlags.Diggable) != 0);
        }

        void Visit(TilePos at)
        {
            if (!reached.Contains(at) && Traversable(at)) { reached.Add(at); pending.Enqueue(at); }
        }
    }

    private static bool IsVisibleThreat(PlayerObservation observation, PlayerVisibleThing thing)
    {
        if (thing.Kind != PlayerThingKind.Creature || thing.Owner == observation.Stamp.Player
            || thing.Owner.Value is PlayerIds.Neutral or PlayerIds.Unowned || thing.IsCorpse
            || thing.Level > 0 && thing.Petals <= 1) { return false; }
        if (!observation.Tiles.Contains(thing.Tile)) { return true; }
        PlayerTile tile = observation.Tiles[thing.Tile];
        return tile.Owner != observation.Stamp.Player || tile.Room is not (RoomTypeId.Prison or RoomTypeId.TortureChamber);
    }
}
