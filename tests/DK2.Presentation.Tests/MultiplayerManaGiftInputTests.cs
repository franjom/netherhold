// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public sealed class MultiplayerManaGiftInputTests
{
    [Fact]
    public void NoSelectedRecipientDisablesTheGiftButZeroComputedManaDoesNot()
    {
        Assert.Null(MultiplayerManaGiftInput.Press(GameMode.Multiplayer, new PlayerId(3), default, new ManaAmount(12345), 25));
        DK2.Simulation.Commands.GiveManaCommand? gift = MultiplayerManaGiftInput.Press(GameMode.Multiplayer, new PlayerId(3), new PlayerId(4), new ManaAmount(99), 1);
        Assert.NotNull(gift);
        Assert.Equal(new ManaAmount(0), gift.Amount);
    }
    [Theory]
    [InlineData(GameMode.Campaign, false)]
    [InlineData(GameMode.Skirmish, false)]
    [InlineData(GameMode.MyPetDungeon, false)]
    [InlineData(GameMode.Multiplayer, true)]
    public void GiftButtonExistsOnlyInMultiplayer(GameMode mode, bool emits)
    {
        DK2.Simulation.Commands.GiveManaCommand? gift = MultiplayerManaGiftInput.Press(mode, new PlayerId(3), new PlayerId(4), new ManaAmount(12345), 25);
        Assert.Equal(emits, gift is not null);
        if (gift is not null)
        {
            Assert.Equal(new ManaAmount(3086), gift.Amount);
            Assert.Equal(new PlayerId(3), gift.PlayerId);
            Assert.Equal(new PlayerId(4), gift.Target);
        }
    }
}
