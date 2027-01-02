// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>The Saturday-night dance with the shipped creatures, sounds and levels (Q571).</summary>
public sealed class SaturdayDanceOnRealDataTests
{
    /// <summary>The terrain the Heart names (<c>0x18</c>) is the Casino's floor, whose category holds 0x316 and 0x33E.</summary>
    [InstallFact]
    public void TheHeartNamesTheCasinosFloor()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        Assert.Equal("ROOM_CASINO", db.TerrainById(0x18).SoundCategory, ignoreCase: true);
    }

    /// <summary>Who has the dance, slot 28, of its own, who gets the cheer, 8, through DK2's fallback, and who has neither and goes idle
    /// in each turn to be kicked again at the end of it.</summary>
    [InstallFact]
    public void EveryShippedCreatureHasAClipOrGoesIdle()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        int own = 0, cheers = 0;
        var none = new List<string>();
        foreach (CreatureDef c in db.Creatures.Values)
        {
            own += AnimationTimingRules.HasArt(c, 28) ? 1 : 0;
            cheers += !AnimationTimingRules.HasArt(c, 28) && AnimationTimingRules.ResolvesPresent(c, 28) ? 1 : 0;
            if (!AnimationTimingRules.ResolvesPresent(c, 28))
            {
                none.Add(c.Name);
            }
        }

        Assert.Equal((41, 2), (own, cheers));
        Assert.Equal(["Jack", "King Reginald", "Stone Knight"], none.Order());
    }

    /// <summary>A level's creatures, heroes too, all take the state at the end of the first turn and hold it for the two minutes; at 01:00:00
    /// nobody dances.</summary>
    [InstallTheory]
    [InlineData("Level6b", 39, 41)]
    [InlineData("Level16", 62, 63)]
    public void ALevelDancesAndStops(string level, int dancers, int creatures)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.Load(install);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, level)!;
        var world = WorldState.FromMap(db, map, [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper, 4, 5, 6]);
        ThingProjection.Place(world, db, GameDatabaseLoader.LoadCampaignThings(install, level)!);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Run(40);
        var host = new PlayerId(PlayerIds.FirstKeeper);

        sim.Tick(InputFrame.Of(new HostClockCommand(host, 6, 0, 58, 0)));
        Assert.Equal((dancers, creatures), (Dancers(world), world.Creatures.Count));
        for (int i = 0; i < 480; i++)
        {
            sim.Tick();
            Assert.DoesNotContain(world.Creatures, c => CanBeKicked(c) && c.Dk2StateId != SaturdayDanceRules.DancingState);
        }

        Assert.Equal((dancers, creatures), (Dancers(world), world.Creatures.Count));
        sim.Tick(InputFrame.Of(new HostClockCommand(host, 6, 1, 0, 0)));
        Assert.Equal(0, Dancers(world));
        sim.Run(200);
        Assert.Equal(0, Dancers(world));
    }

    private static int Dancers(WorldState world)
    {
        return world.Creatures.Count(c => c.Dk2StateId == SaturdayDanceRules.DancingState);
    }

    private static bool CanBeKicked(CreatureState c)
    {
        return CreatureStateMachine.HasState(c) && !c.InHand && CreatureStateTable.Get(c.Dk2StateId).Group != 1;
    }
}
