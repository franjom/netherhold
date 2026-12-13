// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

public sealed class ManaGiftTests
{
    [Fact]
    public void FirstNotificationEchoesTheWholeTargetDwordWhileTheLookupUsesItsLowWord()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [3, 4]);
        world.Player(new PlayerId(3)).Mana = 1000;
        var command = new GiveManaCommand(new PlayerId(3), new PlayerId(4), new ManaAmount(100)) { TargetHighWord = 0xFEED };
        new GameSimulation(database, world, seed: 1, []).Tick(InputFrame.Of(command));
        Assert.Equal(900, world.Player(new PlayerId(3)).Mana);
        Assert.Equal(unchecked((int)0xFEED0004), world.Messages.Entries[0].Data2);
        Assert.Equal(3, world.Messages.Entries[1].Data2);
    }
    [Theory]
    [InlineData(1000, 100, 200, 800, 300)]
    [InlineData(1000, 100, 2000, 0, 1100)]
    [InlineData(1000, 199950, 200, 800, 200000)]
    [InlineData(1000, 100, -200, 1200, 0)]
    public void PacketGiftUsesSignedMinimumAndDirectionalClamps(int issuerMana, int targetMana,
        int requested, int expectedIssuer, int expectedTarget)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [3, 4]);
        world.Player(new PlayerId(3)).Mana = issuerMana;
        world.Player(new PlayerId(4)).Mana = targetMana;
        var simulation = new GameSimulation(database, world, seed: 1, []);
        simulation.Tick(InputFrame.Of(new GiveManaCommand(new PlayerId(3), new PlayerId(4), new ManaAmount(requested))));
        Assert.Equal(expectedIssuer, world.Player(new PlayerId(3)).Mana);
        Assert.Equal(expectedTarget, world.Player(new PlayerId(4)).Mana);
        Assert.Collection(world.Messages.Entries,
            message => Assert.Equal((new PlayerId(3), PlayerMessageKind.MultiplayerTransfer, 6, 4),
                (message.PlayerId, message.Kind, message.Data1, message.Data2)),
            message => Assert.Equal((new PlayerId(4), PlayerMessageKind.MultiplayerTransfer, 7, 3),
                (message.PlayerId, message.Kind, message.Data1, message.Data2)));
        Assert.All(world.Messages.Entries, message => Assert.Equal((uint)SimulationTiming.TicksFromSeconds(30), message.Timeout));
    }

    [Theory]
    [InlineData(1000, 200, 1000)]
    [InlineData(250000, 1000, 200000)]
    [InlineData(199950, -200, 199800)]
    public void SelfGiftDebitsBeforeCreditingAndPostsBothVariants(int mana, int requested, int expected)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [3]);
        world.Player(new PlayerId(3)).Mana = mana;
        new GameSimulation(database, world, seed: 1, []).Tick(InputFrame.Of(
            new GiveManaCommand(new PlayerId(3), new PlayerId(3), new ManaAmount(requested))));
        Assert.Equal(expected, world.Player(new PlayerId(3)).Mana);
        Assert.Equal([6, 7], world.Messages.Entries.Select(message => message.Data1));
    }

    [Fact]
    public void MissingTargetIsLookedUpAfterTheDebit()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [3]);
        world.Player(new PlayerId(3)).Mana = 1000;
        var simulation = new GameSimulation(database, world, seed: 1, []);
        Assert.Throws<KeyNotFoundException>(() => simulation.Tick(InputFrame.Of(
            new GiveManaCommand(new PlayerId(3), new PlayerId(4), new ManaAmount(100)))));
        Assert.Equal(900, world.Player(new PlayerId(3)).Mana);
    }
}
