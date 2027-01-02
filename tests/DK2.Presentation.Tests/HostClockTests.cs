// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using Xunit;

namespace DK2.Presentation.Tests;

/// <summary>When the host gives the game its clock (ADR-0860).</summary>
public sealed class HostClockTests
{
    private static readonly PlayerId Player = new PlayerId(PlayerIds.FirstKeeper);

    /// <summary>2 January 2027 is a Saturday.</summary>
    private static DateTime Saturday(int hour, int minute, int second)
    {
        return new DateTime(2027, 1, 2, hour, minute, second, DateTimeKind.Local);
    }

    [Fact]
    public void NothingIsSentWhileTheClockChangesNothing()
    {
        WorldState world = World();
        Assert.Null(HostClock.CommandFor(world, Player, Saturday(0, 57, 59)));
        Assert.Null(HostClock.CommandFor(world, Player, Saturday(0, 58, 0).AddDays(1)));
        Assert.Null(HostClock.CommandFor(world, Player, Saturday(12, 58, 0)));
        world.SaturdayDance = true;
        Assert.Null(HostClock.CommandFor(world, Player, Saturday(0, 58, 1)));
        Assert.Null(HostClock.CommandFor(world, Player, Saturday(0, 59, 59)));
    }

    [Fact]
    public void TheStartTheWholeFirstSecondAndTheEndAreSent()
    {
        WorldState world = World();
        Assert.Equal(new HostClockCommand(Player, 6, 0, 58, 0), HostClock.CommandFor(world, Player, Saturday(0, 58, 0)));
        Assert.Equal(new HostClockCommand(Player, 6, 0, 59, 30), HostClock.CommandFor(world, Player, Saturday(0, 59, 30)));
        world.SaturdayDance = true;
        Assert.Equal(new HostClockCommand(Player, 6, 0, 58, 0), HostClock.CommandFor(world, Player, Saturday(0, 58, 0)));
        Assert.Equal(new HostClockCommand(Player, 6, 1, 0, 0), HostClock.CommandFor(world, Player, Saturday(1, 0, 0)));
    }

    /// <summary>A save made in the dance and loaded on another day.</summary>
    [Fact]
    public void ALoadedDanceIsEndedAtOnce()
    {
        WorldState world = World();
        world.SaturdayDance = true;
        Assert.Equal(new HostClockCommand(Player, 0, 15, 30, 5), HostClock.CommandFor(world, Player, Saturday(15, 30, 5).AddDays(1)));
    }

    [Fact]
    public void AMultiplayerGameIsNeverSentTheClock()
    {
        WorldState world = World(GameMode.Multiplayer);
        Assert.Null(HostClock.CommandFor(world, Player, Saturday(0, 58, 0)));
    }

    [Fact]
    public void TheClockComesAfterTheTurnsOtherCommands()
    {
        WorldState world = World();
        var turn = InputFrame.Of(new SkipCameraPathCommand(Player));
        Assert.Collection(HostClock.Added(turn, world, Player, Saturday(0, 58, 0)).All,
            c => Assert.IsType<SkipCameraPathCommand>(c), c => Assert.IsType<HostClockCommand>(c));
        Assert.Equal(turn, HostClock.Added(turn, world, Player, Saturday(2, 0, 0)));
    }

    private static WorldState World(GameMode mode = GameMode.Campaign)
    {
        var terrain = new TerrainDef()
        {
            Name = "test", TerrainId = 2, Flags = TerrainFlags.Solid, StartingHealth = 1, MaxHealth = 1, GoldValue = 0,
            ManaGain = 0, MaxManaGain = 0, Damage = 0, MaxHealthTypeTerrainId = 2, DestroyedTypeTerrainId = 2,
            Depth = new Fp32(0), NameStringId = 0, TooltipStringId = 0,
        };
        var variables = new GlobalVariables();
        foreach (VariableTypeId id in Enum.GetValues<VariableTypeId>())
        {
            variables.Misc[id] = new MiscVariable(id, 0, 0, 0);
        }

        var database = new GameDatabase([terrain], [], [], variables);
        var map = new LevelMap(4, 4, [.. Enumerable.Repeat(new MapTile(2, PlayerIds.Unowned, 0, 0), 16)]);
        return WorldState.FromMap(database, map, [PlayerIds.Good, PlayerIds.FirstKeeper], gameMode: mode);
    }
}
