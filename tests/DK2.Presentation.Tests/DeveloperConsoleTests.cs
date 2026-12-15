// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation.Tests;

public sealed class DeveloperConsoleTests
{
    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);

    private static DeveloperCheatCommand? Enter(DeveloperConsole console, string text, GameMode mode = GameMode.Campaign)
    {
        foreach (char c in text)
        {
            console.Type(c);
        }

        return console.Submit(Keeper, mode);
    }

    [Theory]
    [InlineData("grant-all", DeveloperCheat.GrantEverything)]
    [InlineData("finish-traps", DeveloperCheat.CompleteTraps)]
    [InlineData("finish-doors", DeveloperCheat.CompleteDoors)]
    [InlineData("invulnerable-heart", DeveloperCheat.HeartInvulnerable)]
    [InlineData(" Kill Heroes ", DeveloperCheat.KillHeroes)]
    [InlineData("kill-creatures", DeveloperCheat.KillOthersCreatures)]
    [InlineData("destroy-hearts", DeveloperCheat.DestroyOtherHearts)]
    public void ANameQueuesItsCheat(string text, DeveloperCheat cheat)
    {
        Assert.Equal(new DeveloperCheatCommand(Keeper, cheat), Enter(new DeveloperConsole(), text));
    }

    [Fact]
    public void HelpListsEveryCheatAndFitsTheOutput()
    {
        var console = new DeveloperConsole();
        Assert.Null(Enter(console, "help"));
        Assert.Equal("> help", console.Output[^(Enum.GetValues<DeveloperCheat>().Length)]);
    }

    [Fact]
    public void AnUnknownLineOrAMultiplayerGameQueuesNothing()
    {
        var console = new DeveloperConsole();
        Assert.Null(Enter(console, ""));
        Assert.Null(Enter(console, "kill"));
        Assert.Null(Enter(console, "kill-heroes", GameMode.Multiplayer));
        Assert.Equal("Not available in multiplayer.", console.Output[^1]);
    }

    [Fact]
    public void TheEntryIsEditedRecalledAndBounded()
    {
        var console = new DeveloperConsole();
        console.Open();
        Enter(console, "first");
        Enter(console, "second");
        console.Recall(-1);
        console.Recall(-1);
        console.Recall(-1);
        Assert.Equal("first", console.Entry);
        console.Backspace();
        console.Type('\b');
        Assert.Equal("firs", console.Entry);
        console.Recall(5);
        Assert.Equal("", console.Entry);
        for (int i = 0; i < 2 * DeveloperConsole.MaximumEntryLength; i++)
        {
            console.Type('a');
        }

        Assert.Equal(DeveloperConsole.MaximumEntryLength, console.Entry.Length);
        Assert.True(console.Output.Count <= DeveloperConsole.OutputLines);
    }
}
