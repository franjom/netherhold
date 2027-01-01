// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class RecuperateOnRealDataTests
{
    /// <summary>The shipped levels' heroes that may withdraw (Q372), none of them fearless, and how many have a way from
    /// their start to a point their level marks. Patrol and TrapTime mark no point, so theirs fight on.</summary>
    [InstallTheory]
    [InlineData("Level6b", 1, 1, 1, false)]
    [InlineData("Level15a", 1, 2, 0, true)]
    [InlineData("Level16", 1, 9, 9, true)]
    [InlineData("Patrol", 0, 12, 0, false)]
    [InlineData("TrapTime", 0, 6, 0, false)]
    public void MarkedHeroesReachTheirLevelsLairPoint(string level, int points, int heroes, int withAWay, bool onHeroLair)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.Load(install);
        LevelMap? map = GameDatabaseLoader.LoadCampaignMap(install, level);
        Assert.NotNull(map);
        var world = WorldState.FromMap(db, map, [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper, 4, 5, 6]);
        ThingProjection.Place(world, db, GameDatabaseLoader.LoadCampaignThings(install, level)!);
        CreatureState[] marked = [.. world.Creatures.Where(c => (c.Flags & RecuperateRules.WithdrawsFlag) != 0)];
        int found = 0;
        new GameSimulation(db, world, 42, [new Caller(context =>
        {
            context.Navigation.Refresh();
            found = marked.Count(c => RecuperateRules.LairPoint(context, c, db.CreatureById(c.CreatureTypeId), []) is not null);
        })]).Tick();

        Assert.Equal(points, world.ActionPoints.Count(p => (p.Flags & RecuperateRules.HeroLairPointFlag) != 0));
        Assert.Equal((heroes, withAWay), (marked.Length, found));
        Assert.All(world.ActionPoints.Where(p => (p.Flags & RecuperateRules.HeroLairPointFlag) != 0),
            p => Assert.Equal(onHeroLair, world.Tile(p.StartX, p.StartY).TerrainId == HeroLairRules.HeroLairTerrainId));
        Assert.All(marked, c => Assert.Equal(PlayerIds.Good, c.OwnerPlayerId));
        Assert.All(marked, c => Assert.Equal((CreatureFlags)0, db.CreatureById(c.CreatureTypeId).Flags & CreatureFlags.IsFearless));
    }

    private sealed class Caller : ISimulationSystem
    {
        private readonly Action<SimulationContext> _body;

        public Caller(Action<SimulationContext> body)
        {
            _body = body;
        }

        public string Name
        {
            get
            {
                return nameof(Caller);
            }
        }

        public void Execute(SimulationContext context)
        {
            _body(context);
        }
    }
}
