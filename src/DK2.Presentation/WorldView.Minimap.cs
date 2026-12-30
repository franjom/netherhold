// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

public sealed partial class WorldView
{
    private readonly Dictionary<int, GameTick> _minimapPickups = [];
    private readonly List<int> _settledMinimapPickups = [];
    private readonly List<FpPosition3> _markedTargets = [];
    private WorldState? _minimapHeartWorld;
    private TilePos _minimapHeartTile = new TilePos(FearRules.NoHeartTile, FearRules.NoHeartTile);
    private readonly byte? _minimapHeartTerrain;
    public TilePos? MinimapHeartTile { get; private set; }

    /// <summary>The marked targets as the last <see cref="CaptureMinimapMarkers"/> saw them.</summary>
    public IReadOnlyList<FpPosition3> MarkedTargetPoints
    {
        get
        {
            return _markedTargets;
        }
    }

    public void QueueMinimapPickupPreview(PickUpCreatureCommand command, GameTick appliesAt)
    {
        if (command.PlayerId != _viewingPlayerId)
        {
            return;
        }

        _minimapPickups[command.CreatureId] = appliesAt;
        PreviewVersion++;
    }

    /// <summary>What <c>Minimap_DrawThings</c> (<c>0x0041CC50</c>) draws, in its order.</summary>
    /// <param name="battles">The battle records (<see cref="MusicWorldObserver.Battles"/>), for their rings.</param>
    public void CaptureMinimapMarkers(WorldState world, MinimapPalette palette, List<MinimapMarker> output,
        IReadOnlyList<BattleViewSnapshot>? battles = null)
    {
        output.Clear();
        _settledMinimapPickups.Clear();
        foreach (KeyValuePair<int, GameTick> pending in _minimapPickups)
        {
            if (pending.Value <= world.CurrentTick)
            {
                _settledMinimapPickups.Add(pending.Key);
            }
        }

        foreach (int id in _settledMinimapPickups)
        {
            _minimapPickups.Remove(id);
        }

        var bounds = MinimapMapBounds.Fit(world.Width, world.Height);
        MinimapHeartTile = null;
        if (_minimapHeartWorld != world)
        {
            _minimapHeartWorld = world;
            _minimapHeartTile = new TilePos(FearRules.NoHeartTile, FearRules.NoHeartTile);
        }
        bool hasRooms = world.Width > 1 && world.Height > 1;
        // The room sweep is kept per world and revalidated here; the heart is read from it rather than found by a second
        // pass over every tile.
        IReadOnlyList<RoomInstance>? rooms = hasRooms ? RoomIndex.Build(world, _database) : null;
        if (world.HasPlayer(_viewingPlayerId))
        {
            FindMinimapHeart(world, rooms);
            MinimapHeartTile = _minimapHeartTile;
            // DK2 retains the player's last Heart position after its room is ruined.
            output.Add(MinimapMarkerRules.ReportingRing(TileCentre(_minimapHeartTile),
                ReportingDistance(VariableTypeId.DungeonHeartReportingDistanceTiles), bounds, world.Width));
        }
        if (rooms is not null)
        {
            int distance = unchecked((byte)ReportingDistance(VariableTypeId.GuardRoomReportingDistanceTiles));
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomInstance room = rooms[i];
                if (room.Definition.TypeId != RoomTypeId.GuardRoom || room.OwnerPlayerId != _viewingPlayerId)
                {
                    continue;
                }

                var minimum = new TilePos(Math.Clamp(room.MinX - distance, 1, world.Width - 1),
                    Math.Clamp(room.MinY - distance, 1, world.Height - 1));
                var maximum = new TilePos(Math.Clamp(room.MaxX + distance, 1, world.Width - 1),
                    Math.Clamp(room.MaxY + distance, 1, world.Height - 1));
                output.Add(MinimapMarkerRules.ReportingRectangle(TileCentre(minimum), TileCentre(maximum)));
            }
        }
        AddCreatures(_viewingPlayerId);
        for (int p = 0; p < world.PlayerCount; p++)
        {
            PlayerId owner = world.PlayerAtIndex(p).PlayerId;
            if (owner != _viewingPlayerId)
            {
                AddCreatures(owner);
            }
        }
        for (int i = 0; i < (battles?.Count ?? 0); i++)
        {
            BattleViewSnapshot battle = battles![i];
            if (battle.MemberCount > 0 && battle.Owners.Contains(_viewingPlayerId) && battle.AgeTicks < MinimapMarkerRules.BattleRingTicks)
            {
                output.Add(MinimapMarkerRules.BattleRing(battle.At, battle.AgeTicks));
            }
        }
        for (int p = 0; p < world.PlayerCount; p++)
        {
            PlayerId owner = world.PlayerAtIndex(p).PlayerId;
            for (int i = 0; i < world.Traps.Count; i++)
            {
                TrapState trap = world.Traps[i];
                if (trap.PlayerId != owner)
                {
                    continue;
                }

                var position = new FpPosition3(new Fp32(trap.PosX), new Fp32(trap.PosY), new Fp32(0));
                Add(MinimapMarkerKind.Trap, position,
                    owner, trap.Hidden ? MinimapMarkerFlags.Hidden : 0);
                if (owner != _viewingPlayerId)
                {
                    continue;
                }

                if (!_database.Traps.TryGetValue(trap.TrapId, out TrapDef? definition))
                {
                    continue;
                }

                if (definition.ShotTypeId == BattleTabView.AlarmShotTypeId)
                {
                    if (MinimapMarkerRules.IsAlarmRingActive(world.CurrentTick, new GameTick(trap.RechargeAt)))
                    {
                        output.Add(MinimapMarkerRules.AlarmRing(position, world.CurrentTick));
                    }
                }
                else if ((definition.Flags & TrapRules.GuardPostBranch) != 0 && !trap.UnderConstruction)
                {
                    output.Add(MinimapMarkerRules.ReportingRing(position,
                        ReportingDistance(VariableTypeId.GuardPostReportingDistanceTiles), bounds, world.Width));
                }
            }
        }
        // The call's flag alone (+0x76 bit 2); the Battle tab's button asks the object too.
        if (world.HasPlayer(_viewingPlayerId) && world.Player(_viewingPlayerId).CallToArms is { On: true } call)
        {
            output.Add(MinimapMarkerRules.CallToArmsRing(TileCentre(call.Tile), world.CurrentTick));
        }
        for (int p = 0; p < world.PlayerCount; p++)
        {
            PlayerId owner = world.PlayerAtIndex(p).PlayerId;
            for (int i = 0; i < world.Doors.Count; i++)
            {
                DoorState door = world.Doors[i];
                if (door.PlayerId != owner)
                {
                    continue;
                }

                Add(door.Orientation == 0 ? MinimapMarkerKind.VerticalDoor : MinimapMarkerKind.HorizontalDoor,
                    new FpPosition3(new Fp32((door.X << 12) + 0x800), new Fp32((door.Y << 12) + 0x800), new Fp32(0)), owner, 0);
            }
        }

        MarkedTargets.Capture(world, _database, _viewingPlayerId, _markedTargets);
        foreach (FpPosition3 target in _markedTargets)
        {
            output.Add(MinimapMarkerRules.MarkedTargetRing(target, world.CurrentTick));
        }

        void AddCreatures(PlayerId owner)
        {
            for (int i = 0; i < world.Creatures.Count; i++)
            {
                CreatureState creature = world.Creatures[i];
                // Death takes a creature off the owner's list DK2 walks (0x00488468); its body is another thing.
                if (creature.OwnerPlayerId != owner || CreatureDeathRules.IsCorpse(creature))
                {
                    continue;
                }

                MinimapMarkerFlags flags = _minimapPickups.ContainsKey(creature.Id) ? MinimapMarkerFlags.PickupPending : 0;
                if (world.HasPlayer(_viewingPlayerId) && world.Player(_viewingPlayerId).Hand.Contains(HandItem.Of(creature)))
                {
                    flags |= MinimapMarkerFlags.InViewerHand;
                }

                var position = new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(creature.PosZ));
                int before = output.Count;
                Add(MinimapMarkerKind.Creature, position, owner, flags);
                if (output.Count != before && owner == _viewingPlayerId && creature.Possessed)
                {
                    output.Add(MinimapMarkerRules.PossessionRing(position, world.CurrentTick));
                }
            }
        }

        void Add(MinimapMarkerKind kind, FpPosition3 position, PlayerId owner, MinimapMarkerFlags flags)
        {
            var tile = new TilePos(position.X.Raw >> 12, position.Y.Raw >> 12);
            if (!world.Contains(tile.X, tile.Y))
            {
                return;
            }

            if (!world.FogOfWarEnabled || world.Tile(tile).IsExploredBy(_viewingPlayerId))
            {
                flags |= MinimapMarkerFlags.Explored;
            }

            var facts = new MinimapMarkerFacts(kind, position, owner, flags);
            if (MinimapMarkerRules.TryCreate(facts, _viewingPlayerId, world.CurrentTick, palette, out MinimapMarker marker))
            {
                output.Add(marker);
            }
        }
    }

    private int ReportingDistance(VariableTypeId variable)
    {
        return _database.Variables.TryGet(variable, out int distance) ? distance : 0;
    }

    /// <summary>The middle of the box round the viewer's heart tiles, kept as it was when none is left. With the room sweep
    /// it is the box round the viewer's rooms on the heart terrain (a room is a run of one terrain and one owner, so those
    /// rooms' tiles are exactly the viewer's heart tiles, and a room's box is its tiles'); without it, a pass over the
    /// map.</summary>
    private void FindMinimapHeart(WorldState world, IReadOnlyList<RoomInstance>? rooms)
    {
        if (!_minimapHeartTerrain.HasValue)
        {
            return;
        }

        int minX = world.Width, minY = world.Height, maxX = -1, maxY = -1;
        if (rooms is not null)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomInstance room = rooms[i];
                if (room.OwnerPlayerId != _viewingPlayerId
                    || world.TileAtIndex(room.Tiles[0]).TerrainId != _minimapHeartTerrain.Value)
                {
                    continue;
                }

                minX = Math.Min(minX, room.MinX); minY = Math.Min(minY, room.MinY);
                maxX = Math.Max(maxX, room.MaxX); maxY = Math.Max(maxY, room.MaxY);
            }
        }
        else
        {
            for (int y = 0; y < world.Height; y++)
            {
                for (int x = 0; x < world.Width; x++)
                {
                    TileState tile = world.Tile(x, y);
                    if (tile.OwnerPlayerId != _viewingPlayerId || tile.TerrainId != _minimapHeartTerrain.Value)
                    {
                        continue;
                    }

                    minX = Math.Min(minX, x); minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
                }
            }
        }

        if (maxX >= 0)
        {
            _minimapHeartTile = new TilePos((minX + maxX) / 2, (minY + maxY) / 2);
        }
    }

    private static FpPosition3 TileCentre(TilePos position)
    {
        return new FpPosition3(new Fp32((position.X << 12) + 0x800), new Fp32((position.Y << 12) + 0x800), new Fp32(0));
    }
}
