// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;

namespace DK2.Presentation;

/// <summary>The popup beside the pointer over a room, spell, door or trap slot, Interface_FormatCostPopup
/// (<c>0x0042EA70</c>): a room, door or trap formats <see cref="GoldCost"/> with its name and gold cost, a spell
/// <see cref="SpellGrade"/> with its name, mana cost and grade (2 when upgraded, else 1), a stored library special
/// its plain name, and the Reaper button <see cref="ManaCost"/>.</summary>
public static class BottomPanelCostPopup
{
    /// <summary>Text 0x6F7, "%1.  Gold Cost %2".</summary>
    public const uint GoldCost = 0x6F7;
    /// <summary>Text 0x6F8, "%1.  Mana Cost %2".</summary>
    public const uint ManaCost = 0x6F8;
    /// <summary>Text 0x6F9, "%1.  Spell Grade %3.  Mana Cost %2".</summary>
    public const uint SpellGrade = 0x6F9;
    /// <summary>Base of the slots' popup identities, clear of every widget text id, so moving to another slot
    /// restarts the popup's wait (ours: DK2 keys the wait on its own queued widget).</summary>
    public const int SlotIdentity = 0x10000;

    public static string Format(Func<uint, string> resolve, BottomPanelChoice choice)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentNullException.ThrowIfNull(choice);
        return choice.Kind switch
        {
            BottomPanelChoiceKind.Special => choice.Name,
            BottomPanelChoiceKind.Spell => Format(resolve, SpellGrade, choice.Name, choice.Cost, choice.Upgraded ? 2 : 1),
            _ => Format(resolve, GoldCost, choice.Name, choice.Cost),
        };
    }

    public static string Format(Func<uint, string> resolve, uint template, string name, int cost, int grade = 1)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        var values = new Dictionary<int, string>(3)
        {
            [1] = name,
            [2] = cost.ToString(CultureInfo.InvariantCulture),
            [3] = grade.ToString(CultureInfo.InvariantCulture),
        };
        return WorldHoverText.Substitute(resolve(template), values);
    }
}
