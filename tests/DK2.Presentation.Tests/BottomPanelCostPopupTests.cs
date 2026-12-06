// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation.Tests;

/// <summary>Interface_FormatCostPopup (0x0042EA70): the popup beside the pointer over a bottom panel slot. The
/// templates are the shipped Text.str 1783..1785.</summary>
public sealed class BottomPanelCostPopupTests
{
    private static string Text(uint id)
    {
        return id switch
        {
            BottomPanelCostPopup.GoldCost => "%1.  Gold Cost %2",
            BottomPanelCostPopup.ManaCost => "%1.  Mana Cost %2",
            BottomPanelCostPopup.SpellGrade => "%1.  Spell Grade %3.  Mana Cost %2",
            _ => throw new ArgumentOutOfRangeException(nameof(id)),
        };
    }

    private static BottomPanelChoice Choice(BottomPanelChoiceKind kind, string name, int cost, bool upgraded = false)
    {
        return new BottomPanelChoice(new BottomPanelChoiceKey(kind, 1), name, cost) { Upgraded = upgraded };
    }

    [Theory]
    [InlineData(BottomPanelChoiceKind.Room, "Lair", 300, "Lair.  Gold Cost 300")]
    [InlineData(BottomPanelChoiceKind.Door, "Wooden Door", 250, "Wooden Door.  Gold Cost 250")]
    [InlineData(BottomPanelChoiceKind.Trap, "Sentry Trap", 600, "Sentry Trap.  Gold Cost 600")]
    public void RoomsDoorsAndTrapsShowTheirGoldCost(BottomPanelChoiceKind kind, string name, int cost, string expected)
    {
        Assert.Equal(expected, BottomPanelCostPopup.Format(Text, Choice(kind, name, cost)));
    }

    [Fact]
    public void ASpellShowsItsGradeAndManaCost()
    {
        Assert.Equal("Lightning.  Spell Grade 1.  Mana Cost 1000",
            BottomPanelCostPopup.Format(Text, Choice(BottomPanelChoiceKind.Spell, "Lightning", 1000)));
        Assert.Equal("Lightning.  Spell Grade 2.  Mana Cost 1000",
            BottomPanelCostPopup.Format(Text, Choice(BottomPanelChoiceKind.Spell, "Lightning", 1000, upgraded: true)));
    }

    [Fact]
    public void AStoredSpecialShowsItsPlainName()
    {
        Assert.Equal("Reveal Map", BottomPanelCostPopup.Format(Text, Choice(BottomPanelChoiceKind.Special, "Reveal Map", 0)));
    }

    [Fact]
    public void ANameWithAPercentSignIsNotSubstitutedAgain()
    {
        Assert.Equal("50%2.  Gold Cost 7", BottomPanelCostPopup.Format(Text, Choice(BottomPanelChoiceKind.Room, "50%2", 7)));
    }
}
