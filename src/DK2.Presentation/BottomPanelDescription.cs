// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>The status line over a slot of the bottom panels (<c>0x0042D820</c>, modes 0 to 3): the definition's long
/// description. A room's ends in its size phrase (<c>0x004EBF50</c>), a trap's gives its mana (<c>0x004AABE0</c>), and so does the
/// Magic Door's, from the trap it fires as (<c>0x004A7810</c>); a spell's and a stored special's are plain
/// (<c>0x004F8150</c>, <c>0x0049C8C0</c>). An unknown (<c>?</c>) slot has none (<c>0x0042D84E</c>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0042D820.md")]
public static class BottomPanelDescription
{
    private const int SizeToken = 22, UpkeepToken = 25, FireToken = 26;

    public static string Format(GameDatabase database, Func<uint, string> resolve, BottomPanelChoiceKey key)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(resolve);
        switch (key.Kind)
        {
            case BottomPanelChoiceKind.Room when database.Rooms.TryGetValue((RoomTypeId)key.Value, out RoomDef? room):
                return WorldHoverText.Substitute(Text(room.DescriptionStringId), SizeToken, resolve(SizePhrase(room.RecommendedSizeX)));
            case BottomPanelChoiceKind.Spell when database.KeeperSpellById(key.Value) is { } spell:
                return Text(spell.DescriptionStringId);
            case BottomPanelChoiceKind.Special:
                return Text(database.ObjectById(key.Value)?.TooltipStringId ?? 0);
            case BottomPanelChoiceKind.Door when database.Doors.TryGetValue(key.Value, out DoorDef? door):
                return database.Traps.TryGetValue(door.TrapTypeId, out TrapDef? fires) ? Mana(door.DescriptionStringId, fires)
                    : Text(door.DescriptionStringId);
            case BottomPanelChoiceKind.Trap when database.Traps.TryGetValue(key.Value, out TrapDef? trap):
                return Mana(trap.DescriptionStringId, trap);
            default:
                return "";
        }

        string Text(ushort id)
        {
            return id == 0 ? "" : resolve(id);
        }

        string Mana(ushort id, TrapDef trap)
        {
            return WorldHoverText.Substitute(Text(id), new Dictionary<int, string>(2)
            {
                [UpkeepToken] = ((short)trap.ManaUpkeepPerSecond).ToString(CultureInfo.InvariantCulture),
                [FireToken] = trap.ManaCostToFire.ToString(CultureInfo.InvariantCulture),
            });
        }
    }

    /// <summary>"Must be at least 3x3 tiles." for 3, "... 5x5 ..." for 5, "Minimum size 1 tile." for anything else.</summary>
    private static uint SizePhrase(byte size)
    {
        return size switch { 3 => 2200u, 5 => 2201u, _ => 2199u };
    }
}
