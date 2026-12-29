// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Pathfinding;

namespace DK2.AI;

/// <summary>What a saved game keeps of a computer keeper. DK2 writes its whole block raw (<c>0x004F8710</c>, 0x4F9 bytes,
/// called by the player's save at <c>0x004B921D</c>) and reads it back over the live one but for two pointers
/// (<c>0x004F86B0</c>), so a loaded keeper goes on where it was. The tuning, part of DK2's block, is not written: ours comes
/// from the level's records again. Ours adds the keeper's own random stream and the locate cache of its route mesh, which
/// DK2 keeps in the world (ADR-0486). The layout is versioned by the saved session's file.</summary>
public sealed partial class KeeperAI
{
    public void Write(BinaryWriter w)
    {
        ArgumentNullException.ThrowIfNull(w);
        (ulong s0, ulong s1, ulong s2, ulong s3) = _rng.SaveState();
        w.Write(s0); w.Write(s1); w.Write(s2); w.Write(s3);
        w.Write(_directionsFixed);
        State.Write(w);
        _routes.Write(w);
    }

    /// <summary>Replaces everything <see cref="Write"/> wrote.</summary>
    public void Read(BinaryReader r)
    {
        ArgumentNullException.ThrowIfNull(r);
        _rng = SimRandom.Restore((r.ReadUInt64(), r.ReadUInt64(), r.ReadUInt64(), r.ReadUInt64()));
        _directionsFixed = r.ReadBoolean();
        State.Read(r);
        _routes.Read(r);
    }
}

public sealed partial class KeeperAIState
{
    internal void Write(BinaryWriter w)
    {
        w.Write((byte)Task); w.Write((byte)NextTask); w.Write(TaskTimeCounter); w.Write(UntagGoldCounter);
        w.Write(FightGoingOn); w.Write(CallToArmsInUse); w.Write(CallToArmsCounter); w.Write(CannotAttackCounter);
        w.Write(CallToArmsX); w.Write(CallToArmsY); w.Write(CallToArmsCastTurn); w.Write(UnbuiltSpellChoices);
        w.Write(HaveBeenAttacked); w.Write(AttackingPlayerId);
        w.Write(PlayersAttackedFlags); w.Write(FirstAttackFlag); w.Write(AttackTarget);
        foreach (KeeperBreachState breach in Breaches)
        {
            w.Write(breach.TunnelsLeft);
            for (int i = 0; i < KeeperBreachState.Slots; i++)
            {
                Tile(w, breach.Start[i]); Tile(w, breach.End[i]);
            }
        }

        Responses.Write(w);
        w.Write(SearchDirection); w.Write(DefendDirection); w.Write(OpenDirection); Tile(w, SearchOrigin);
        Tile(w, DigRoomAt); Tile(w, DigRoomAtCurrent); Tile(w, WallHugStart); Tile(w, WallHugEnd);
        w.Write(WallHugDistance); w.Write(WallHugHeading); w.Write(WallHug); w.Write(WallHugLeft);
        w.Write(BridgeRequestedAt.HasValue); Tile(w, BridgeRequestedAt.GetValueOrDefault());
        Tile(w, RectangleOrigin); w.Write(RectangleWidth); w.Write(RectangleHeight);
        Tile(w, RectangleStart); w.Write(RectangleStepX); w.Write(RectangleStepY);
        Tile(w, JoinPathStart); Tile(w, JoinPathEnd); w.Write(JoinPathPending);
        w.Write(CurrentRoomToBuild); w.Write(NextRoomToBuild); w.Write(NextRoomToBuildSet); w.Write(AllRoomsBuilt);
        w.Write(GoldDeposits.Count);
        foreach (GoldDeposit deposit in GoldDeposits)
        {
            Tile(w, deposit.Centre); w.Write(deposit.GoldAmount);
        }

        w.Write(CurrentGoldArea); w.Write(MineRadius);
    }

    internal void Read(BinaryReader r)
    {
        Task = (KeeperTask)r.ReadByte(); NextTask = (KeeperTask)r.ReadByte(); TaskTimeCounter = r.ReadInt32(); UntagGoldCounter = r.ReadInt32();
        FightGoingOn = r.ReadBoolean(); CallToArmsInUse = r.ReadBoolean(); CallToArmsCounter = r.ReadInt32(); CannotAttackCounter = r.ReadInt32();
        CallToArmsX = r.ReadInt32(); CallToArmsY = r.ReadInt32(); CallToArmsCastTurn = r.ReadInt64(); UnbuiltSpellChoices = r.ReadInt32();
        HaveBeenAttacked = r.ReadBoolean(); AttackingPlayerId = r.ReadByte();
        PlayersAttackedFlags = r.ReadUInt16(); FirstAttackFlag = r.ReadUInt16(); AttackTarget = r.ReadByte();
        foreach (KeeperBreachState breach in Breaches)
        {
            breach.TunnelsLeft = r.ReadByte();
            for (int i = 0; i < KeeperBreachState.Slots; i++)
            {
                breach.Start[i] = Tile(r); breach.End[i] = Tile(r);
            }
        }

        Responses.Read(r);
        SearchDirection = r.ReadInt32(); DefendDirection = r.ReadInt32(); OpenDirection = r.ReadInt32(); SearchOrigin = Tile(r);
        DigRoomAt = Tile(r); DigRoomAtCurrent = Tile(r); WallHugStart = Tile(r); WallHugEnd = Tile(r);
        WallHugDistance = r.ReadInt32(); WallHugHeading = r.ReadInt32(); WallHug = r.ReadBoolean(); WallHugLeft = r.ReadBoolean();
        bool bridge = r.ReadBoolean();
        TilePos bridgeAt = Tile(r);
        BridgeRequestedAt = bridge ? bridgeAt : null;
        RectangleOrigin = Tile(r); RectangleWidth = r.ReadInt32(); RectangleHeight = r.ReadInt32();
        RectangleStart = Tile(r); RectangleStepX = r.ReadInt32(); RectangleStepY = r.ReadInt32();
        JoinPathStart = Tile(r); JoinPathEnd = Tile(r); JoinPathPending = r.ReadBoolean();
        CurrentRoomToBuild = r.ReadByte(); NextRoomToBuild = r.ReadByte(); NextRoomToBuildSet = r.ReadBoolean(); AllRoomsBuilt = r.ReadBoolean();
        GoldDeposits.Clear();
        for (int left = StreamCount.Read(r, 12); left > 0; left--)
        {
            GoldDeposits.Add(new GoldDeposit(Tile(r), r.ReadInt32()));
        }

        CurrentGoldArea = r.ReadInt32(); MineRadius = r.ReadInt32();
    }

    private static void Tile(BinaryWriter w, TilePos tile)
    {
        w.Write(tile.X); w.Write(tile.Y);
    }

    private static TilePos Tile(BinaryReader r)
    {
        return new TilePos(r.ReadInt32(), r.ReadInt32());
    }
}

public sealed partial class KeeperResponseQueue
{
    internal void Write(BinaryWriter w)
    {
        w.Write((byte)_head); w.Write((byte)Count);
        foreach (KeeperThreatResponse slot in _slots)
        {
            w.Write(slot.RemainingThreat); w.Write(slot.Position.X); w.Write(slot.Position.Y);
        }
    }

    internal void Read(BinaryReader r)
    {
        int head = r.ReadByte(), count = r.ReadByte();
        if (head >= _slots.Length || count > _slots.Length)
        {
            throw new InvalidDataException("A saved keeper's response queue is out of range.");
        }

        (_head, Count) = (head, count);
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i] = new KeeperThreatResponse(r.ReadInt16(), new TilePos(r.ReadInt32(), r.ReadInt32()));
        }
    }
}

public sealed partial class KeeperRouteCache
{
    /// <summary>The bytes the mesh was built from and its locate cache. The mesh itself is built again from them.</summary>
    internal void Write(BinaryWriter w)
    {
        int[] located = _mesh?.CaptureLocateCache() ?? _restored ?? [];
        w.Write(_width); w.Write(_bytes.Length); w.Write(_bytes);
        w.Write(located.Length);
        foreach (int triangle in located)
        {
            w.Write(triangle);
        }
    }

    internal void Read(BinaryReader r)
    {
        _width = r.ReadInt32();
        _bytes = r.ReadBytes(StreamCount.Read(r, 1));
        int[] located = new int[StreamCount.Read(r, 4)];
        if (located.Length is not (0 or NavMesh.LocateCells))
        {
            throw new InvalidDataException($"A saved route mesh has {located.Length} locate cells.");
        }

        for (int i = 0; i < located.Length; i++)
        {
            located[i] = r.ReadInt32();
        }

        (_router, _mesh, _restored) = (null, null, located.Length == 0 ? null : located);
    }
}
