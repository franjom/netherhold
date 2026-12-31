// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Buffers.Binary;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Tools;

/// <summary>Player actions from a DK2 packet recording. Entity ids belong to
/// the original process and require an observed mapping before replay.</summary>
public sealed class PacketLog
{
    private readonly Dictionary<long, List<PacketAction>> _turns;

    private PacketLog(Dictionary<long, List<PacketAction>> turns, PacketRecordStamp[] records)
    {
        _turns = turns;
        Records = records;
    }

    public readonly record struct PacketRecordStamp(GameTick PlaybackTurn, uint RecordedStamp, int HeaderOffset);
    public IReadOnlyList<PacketRecordStamp> Records { get; }

    public int ActionCount
    {
        get
        {
            return _turns.Values.Sum(actions => actions.Count);
        }
    }

    public int TurnCount
    {
        get
        {
            return _turns.Count;
        }
    }

    public IReadOnlyList<(long Turn, uint Original, PacketEntityKind Kind)> EntityReferences
    {
        get
        {
            return [.. _turns.OrderBy(pair => pair.Key)
            .SelectMany(pair => pair.Value
                .Where(action => action.Kind is 55 or 56 or 57 or 59 or 62 or 63 or 64 or 88 or 93 or 106 or 137)
                .SelectMany(action => References(pair.Key, action)))];
        }
    }

    private static IEnumerable<(long Turn, uint Original, PacketEntityKind Kind)> References(long turn, PacketAction action)
    {
        uint first = action.Kind switch { 55 or 56 => action.Second & 0xffff, 63 or 64 or 93 or 106 or 137 => action.First & 0xffff, _ => action.First };
        if (first != 0 || action.Kind != 137)
        {
            yield return (turn, first, action.Kind switch
        {
            56 or 63 or 88 => PacketEntityKind.Object,
            64 => PacketEntityKind.Trap,
            59 => PacketEntityKind.GoldTile,
            93 => PacketEntityKind.DoorTile,
            _ => PacketEntityKind.Creature,
        });
        }
        // Action 88's target word: a creature for Kill Creatures and Transfer Creature, else zero.
        if (action.Kind == 88 && (action.Second & 0xffff) != 0)
        {
            yield return (turn, action.Second & 0xffff, PacketEntityKind.Creature);
        }

        if (action.Kind == 137 && (action.Second & 0xffff) != 0)
        {
            yield return (turn, action.Second & 0xffff, PacketEntityKind.Creature);
        }
    }

    /// <summary>Reads playback turns from the explicitly selected first stamped header.
    /// Its preceding count byte must exist. That selected record executes on turn 1;
    /// the byte offset does not preserve an excerpt's former absolute time.</summary>
    public static PacketLog Read(string path, int throughTurn, int firstRecord)
    {
        byte[] data = File.ReadAllBytes(path);
        if (firstRecord < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(firstRecord));
        }

        if (throughTurn < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(throughTurn));
        }

        const int headerSize = 17;
        const int actionSize = 18;
        const int trailerSize = 12;
        var turns = new Dictionary<long, List<PacketAction>>();
        var records = new List<PacketRecordStamp>();
        int offset = firstRecord - 1;
        // 0055EA10 consumes count/header, payload and trailer sequentially. The
        // stamp produced by00522790 is clock+1, not the playback scheduling clock.
        for (long turn = 1; turn <= throughTurn; turn++)
        {
            if (offset > data.Length - headerSize - trailerSize)
            {
                throw new InvalidDataException($"Packet ends before complete playback turn {turn}.");
            }

            int count = data[offset];
            int size = headerSize + count * actionSize + trailerSize;
            if (size > data.Length - offset)
            {
                throw new InvalidDataException($"Truncated packet payload/trailer at playback turn {turn}.");
            }

            records.Add(new PacketRecordStamp(new GameTick(turn), U32(data, offset + 1), offset + 1));
            var actions = new List<PacketAction>();
            for (int n = 0; n < count; n++)
            {
                int at = offset + headerSize + n * actionSize;
                actions.Add(new PacketAction(
                    U32(data, at), U32(data, at + 4), U32(data, at + 8),
                    U32(data, at + 12), U16(data, at + 16)));
            }
            if (actions.Count > 0)
            {
                turns.Add(turn, actions);
            }

            offset += size;
        }
        return new PacketLog(turns, [.. records]);
    }

    /// <summary>Where a caller that does not know the map cuts a tag's second corner: past any shipped map.</summary>
    private const int LargestMap = 256;

    /// <param name="goldOnTile">Our floor gold pile on a tile index, 0 for none; needed only
    /// when the recording takes gold into the hand (action 59).</param>
    /// <param name="dropAt">Where a drop the recording makes on a tile goes on our side; the
    /// replay's stand-in for the player, who would not drop where it cannot land.</param>
    public InputFrame At(long turn, PacketEntityMap entityIds, Func<int, int>? goldOnTile = null,
        Func<byte, TilePos, TilePos>? dropAt = null, int mapWidth = LargestMap, int mapHeight = LargestMap)
    {
        if (!_turns.TryGetValue(turn, out List<PacketAction>? raw))
        {
            return InputFrame.Empty;
        }

        var commands = new List<PlayerCommand>();
        foreach (PacketAction a in raw)
        {
            byte player = checked((byte)a.Player);
            TilePos first = PackedTile(a.First);
            TilePos second = PackedTile(a.Second);
            switch (a.Kind)
            {
                case 40:
                case 41:
                    // 0x00512A20 cuts the first corner at 0 and the second at the map's far edge.
                    commands.Add(TagTilesCommand.Rect(player, Math.Max(first.X, 0), Math.Max(first.Y, 0),
                        Math.Min(second.X, mapWidth - 1), Math.Min(second.Y, mapHeight - 1), a.Kind == 40));
                    break;
                case 47:
                    commands.Add(BuildRoomCommand.Rect(
                        player, (RoomTypeId)checked((byte)a.First), second.X, second.Y,
                        PackedTile(a.Third).X, PackedTile(a.Third).Y));
                    break;
                case 49:
                    // Sell a dragged rectangle (0x005128f0, game-actions.md): its two corners.
                    commands.Add(SellRoomCommand.Rect(player, first.X, first.Y, second.X, second.Y));
                    break;
                case 51:
                    // Sell the player's door on a tile, packed as 50 packs it (0x00513240).
                    commands.Add(new SellDoorCommand(player, new TilePos((int)(a.First & 0xffff), (int)(a.First >> 16))));
                    break;
                case 53:
                    // Sell the player's trap (0x005132a0).
                    commands.Add(new SellTrapCommand(player, new TilePos((int)(a.First & 0xffff), (int)(a.First >> 16))));
                    break;
                case 50:
                case 52:
                    // Place a door (50, 0x00513210 to 0x004C33B0) or a trap (52, 0x00513270 to 0x004C3860)
                    // blueprint: the tile packed as x and y, then the id in the next field's low byte.
                    // Level 3's capture puts DK2's door records on 50's tiles and its traps on 52's.
                    // These two handlers load the words unsigned.
                    var on = new TilePos((int)(a.First & 0xffff), (int)(a.First >> 16));
                    commands.Add(a.Kind == 50
                        ? new PlaceDoorCommand(player, on, (byte)a.Second)
                        : new PlaceTrapCommand(player, on, (byte)a.Second));
                    break;
                case 54:
                    // Cast at a place: spell id (flags above it), then x and y in 1/4096 tile.
                    // Only Create Imp is decoded; its position check is not built (ImpCommands).
                    if ((a.First & 0xff) != 4 || a.First >> 16 != 0)
                    {
                        throw new InvalidDataException(
                            $"Packet action 54 casting spell {a.First & 0xff} at turn {turn} is not decoded.");
                    }

                    commands.Add(new CreateImpCommand(player,
                        new FpPosition2(new Fp32(unchecked((int)a.Second)), new Fp32(unchecked((int)a.Third)))));
                    break;
                case 55:
                    commands.Add(new CastSpellOnCreatureCommand(player, (byte)(a.First & 0xff),
                        Resolve(a.Second & 0xffff, PacketEntityKind.Creature), (ushort)(a.First >> 16)));
                    break;
                case 56:
                    commands.Add(new CastSpellOnObjectCommand(player, (byte)(a.First & 0xff),
                        new ObjectId(Resolve(a.Second & 0xffff, PacketEntityKind.Object)), (KeeperSpellCastFlags)(a.First >> 16)));
                    break;
                case 21:
                    commands.Add(new LeavePossessionCommand(player));
                    break;
                case 34:
                    // 0x00517310: bit 0 of the first dword is the possessed creature's Creeping bit.
                    commands.Add(new SetCreepingCommand(player, (a.First & 1) != 0));
                    break;
                case 27:
                    commands.Add(new HypnotiseCommand(player,
                        new PossessionAim(
                            new FpPosition3(new Fp32((int)(a.First & 0xFFFFF)), new Fp32((int)(a.Second & 0xFFFFF)),
                                new Fp32((int)(a.Third & 0x3FFF))),
                            new Dk2Angle((ushort)((a.First >> 20) & 0x7FF)),
                            new Dk2Angle((ushort)((a.Second >> 20) & 0x7FF)))));
                    break;
                case 28:
                    // 0x00516EC0: X, Y, then Z in the word's low half and the yaw in its high half.
                    commands.Add(new CarryPossessedCommand(player, new PossessionAim(
                        new FpPosition3(new Fp32((int)a.First), new Fp32((int)a.Second), new Fp32((int)(a.Third & 0xFFFF))),
                        new Dk2Angle((ushort)((a.Third >> 16) & 0x7FF)), new Dk2Angle(0x200))));
                    break;
                case 29:
                    commands.Add(new ToggleSneakCommand(player, unchecked((int)a.First), unchecked((int)a.Second)));
                    break;
                case 30:
                    commands.Add(new TogglePossessionFormCommand(player));
                    break;
                case 31:
                    commands.Add(new TogglePossessionPrayerCommand(player));
                    break;
                case 36:
                    break;
                case 38:
                    commands.Add(new DismissFollowersCommand(player));
                    break;
                case 39:
                    commands.Add(new SetSniperModeCommand(player, (a.First & 1) != 0));
                    break;
                case 137:
                    commands.Add(new FrightenPossessedCreatureCommand(player,
                        (a.First & 0xFFFF) == 0 ? CreatureId.None : new CreatureId(Resolve(a.First & 0xFFFF, PacketEntityKind.Creature)),
                        (a.Second & 0xFFFF) == 0 ? CreatureId.None : new CreatureId(Resolve(a.Second & 0xFFFF, PacketEntityKind.Creature)),
                        new FearAmount((ushort)a.Third)));
                    break;
                case 25:
                    // 0x005146B0: X, Y, then Z in the word's low half and the heading in its high half.
                    commands.Add(new MovePossessedCreatureCommand(player, new PossessionPose(
                        new FpPosition3(new Fp32((int)a.First), new Fp32((int)a.Second), new Fp32((int)(a.Third & 0xFFFF))),
                        new Dk2Angle((ushort)(a.Third >> 16)))));
                    break;
                case 26:
                    // 0x00514830 (keeper-spell-possession.md): X and yaw, Y and pitch, then Z, melee
                    // at bit 27 and the slot in the top nibble, taken with an arithmetic shift.
                    commands.Add(new ActPossessedCreatureCommand(player,
                        new PossessionAim(
                            new FpPosition3(new Fp32((int)(a.First & 0xFFFFF)), new Fp32((int)(a.Second & 0xFFFFF)),
                                new Fp32((int)(a.Third & 0x3FFF))),
                            new Dk2Angle((ushort)((a.First >> 20) & 0x7FF)),
                            new Dk2Angle((ushort)((a.Second >> 20) & 0x7FF))),
                        (a.Third & (1u << 27)) != 0, new PossessedSlot((int)a.Third >> 28)));
                    break;
                case 57:
                    commands.Add(new PickUpCreatureCommand(player, Resolve(a.First, PacketEntityKind.Creature)));
                    break;
                case 106:
                    commands.Add(new SetRescuePriorityCommand(player,
                        Resolve(a.First & 0xffff, PacketEntityKind.Creature), a.Second != 0));
                    break;
                case 59:
                    // Our pile on the tile DK2's lay on; none there is a pickup of nothing, which the
                    // hand ignores and the replay's resolver counts as a miss.
                    int pile = goldOnTile?.Invoke(Resolve(a.First, PacketEntityKind.GoldTile))
                        ?? throw new InvalidOperationException("Packet action 59 needs a gold resolver.");
                    commands.Add(new PickUpObjectCommand(player, pile));
                    break;
                case 61:
                    var dropTile = new TilePos(checked((int)(a.First >> 12)), checked((int)(a.Second >> 12)));
                    // 0x004BC710 takes the packet's point; a stand-in tile has none.
                    TilePos landing = dropAt?.Invoke(player, dropTile) ?? dropTile;
                    commands.Add(landing == dropTile
                        ? new DropCommand(player, landing, 0, new FpPosition2(new Fp32((int)a.First), new Fp32((int)a.Second)),
                            new Dk2Angle((ushort)((a.Third >> 16) & 0x7FF)))
                        : new DropCommand(player, landing, Heading: new Dk2Angle((ushort)((a.Third >> 16) & 0x7FF))));
                    break;
                case 62:
                    // The second word is the angle Hand_SlapCreature 0x0048B8A0 takes (hand state +0x192).
                    commands.Add(new SlapCreatureCommand(player, Resolve(a.First, PacketEntityKind.Creature),
                        new Dk2Angle((ushort)(a.Second & 0x7FF))));
                    break;
                case 63:
                    commands.Add(new SlapObjectCommand(player, new ObjectId(Resolve(a.First & 0xffff, PacketEntityKind.Object)),
                        new Dk2Angle((ushort)(a.Second & 0x7FF))));
                    break;
                case 64:
                    commands.Add(new SlapTrapCommand(player, new TrapInstanceId(Resolve(a.First & 0xffff, PacketEntityKind.Trap)),
                        new Dk2Angle((ushort)(a.Second & 0x7FF))));
                    break;
                case 88:
                    // 0x00513760 reads the target as the word at +0x4: the creature's tag from the hand's
                    // targeting (0x00408D07), zero from the hand's object arm, the spells panel and the computer keeper.
                    uint target = a.Second & 0xffff;
                    commands.Add(new ActivateSpecialCommand(player, Resolve(a.First, PacketEntityKind.Object),
                        target == 0 ? 0 : Resolve(target, PacketEntityKind.Creature)));
                    break;
                case 114:
                    // GUI button pressed (0x00513EB0): the category in the dword at +0x0, the id at +0x4.
                    // 0x004C7A50 compares each whole with a record's body byte, so above 255 none matches.
                    if (a.First <= byte.MaxValue && a.Second <= byte.MaxValue)
                    {
                        commands.Add(new GuiButtonCommand(player,
                            new GuiButtonTarget((GuiButtonCategory)a.First, (byte)a.Second)));
                    }

                    break;
                case 135:
                    commands.Add(new OfferSpellToTempleCommand(player, (byte)a.First,
                        new FpPosition2(new Fp32((int)a.Second), new Fp32((int)a.Third))));
                    break;
                case 119:
                case 120:
                    if ((a.First & 0xffff) > byte.MaxValue)
                    {
                        throw new InvalidDataException("A gift's target cannot be represented by PlayerId.");
                    }
                    if (a.Kind == 119)
                    {
                        commands.Add(new GiveGoldCommand(player, new PlayerId((byte)(a.First & 0xffff)),
                            new GoldAmount(unchecked((int)a.Second))) { TargetHighWord = (ushort)(a.First >> 16) });
                        break;
                    }
                    commands.Add(new GiveManaCommand(player, new PlayerId((byte)(a.First & 0xffff)),
                        new ManaAmount(unchecked((int)a.Second))) { TargetHighWord = (ushort)(a.First >> 16) });
                    break;
                case 93:
                    // Lock or unlock a door (0x00513800): the door's slot in the word at +0x0, the
                    // player at +0x10; the handler toggles and never reads the second field.
                    int door = Resolve(a.First & 0xffff, PacketEntityKind.DoorTile);
                    commands.Add(new LockDoorCommand(player, PackedTile((uint)door)));
                    break;
                // Not replayed. 75 reveals the map on the issuing machine only, and 92 is the
                // window losing or regaining focus. 134 does change state, but only after the
                // level's result, where a comparison stops; it is not built (game-actions.md §3.1).
                case 75:
                case 92:
                case 134:
                    break;
                default:
                    throw new InvalidDataException($"Packet action {a.Kind} at turn {turn} is not decoded.");
            }
        }
        return commands.Count == 0 ? InputFrame.Empty : new InputFrame(commands);

        int Resolve(uint original, PacketEntityKind kind)
        {
            return entityIds.TryResolve(original, turn, kind, out int ours)
            ? ours : throw new InvalidDataException(
                $"Original entity {original} at turn {turn} has no observed simulation mapping.");
        }
    }

    /// <summary>A corner's two words, signed as the tag, build and sell handlers load them (<c>MOVSX</c>,
    /// <c>0x005129AC</c>).</summary>
    private static TilePos PackedTile(uint packed)
    {
        return new TilePos(unchecked((short)packed), unchecked((short)(packed >> 16)));
    }

    private static uint U32(byte[] data, int at)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at, 4));
    }

    private static ushort U16(byte[] data, int at)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at, 2));
    }

    private readonly record struct PacketAction(
        uint First, uint Second, uint Third, uint Kind, ushort Player);
}
