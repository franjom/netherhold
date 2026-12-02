// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

public sealed class TremorInitializerTests
{
    [Fact]
    public void DirectInitializationKeepsRawTicksAndFixedPointRadius()
    {
        (GameDatabase db, WorldState world) = Setup();
        var simulation = new GameSimulation(db, world, 1, [new Probe(context =>
            TremorRules.StartAt(context, new Fp32(12345), new Fp32(23456), 3, new Fp32(Fp32.One)))]);
        simulation.Tick();
        TremorState tremor = Assert.Single(world.Tremors, slot => slot.Radius != 0);
        Assert.Equal(12345, tremor.WorldX);
        Assert.Equal(23456, tremor.WorldY);
        Assert.Equal((uint)0, tremor.StartedAt);
        Assert.Equal((ushort)3, tremor.DurationTicks);
        Assert.Equal((ushort)Fp32.One, tremor.Radius);
    }

    [Fact]
    public void BothEntryPointsUseTheSameSlotPolicyWhileShotsKeepTheirWordConversions()
    {
        (GameDatabase db, WorldState world) = Setup();
        var simulation = new GameSimulation(db, world, 1, [new Probe(context =>
        {
            for (int i = 0; i < 8; i++)
            {
                TremorRules.StartAt(context, new Fp32(i), new Fp32(i + 10), 3, new Fp32(Fp32.One));
            }
            TremorRules.Start(context, new ShotState { PosX = 77, PosY = 88, Data1 = 0x10005, Data2 = 31 });
        })]);
        simulation.Tick();
        Assert.Equal(77, world.Tremors[0].WorldX);
        Assert.Equal(88, world.Tremors[0].WorldY);
        Assert.Equal((ushort)20, world.Tremors[0].DurationTicks);
        Assert.Equal((ushort)0x5000, world.Tremors[0].Radius);
        for (int i = 1; i < 8; i++)
        {
            Assert.Equal(i, world.Tremors[i].WorldX);
            Assert.Equal((ushort)3, world.Tremors[i].DurationTicks);
        }
    }

    [Fact]
    public void ShotRadiusNarrowingOccursBeforeTheSharedRadiusCap()
    {
        (GameDatabase db, WorldState world) = Setup();
        var simulation = new GameSimulation(db, world, 1, [new Probe(context =>
        {
            TremorRules.Start(context, new ShotState { Data1 = 16385, Data2 = 17 });
            TremorRules.StartAt(context, new Fp32(7), new Fp32(8), 4, new Fp32(Fp32.One));
        })]);
        simulation.Tick();
        Assert.Equal((ushort)4, world.Tremors[0].DurationTicks);
        Assert.Equal((ushort)Fp32.One, world.Tremors[0].Radius);
        Assert.Equal((ushort)4, world.Tremors[1].DurationTicks);
        Assert.Equal((ushort)Fp32.One, world.Tremors[1].Radius);
    }

    private static (GameDatabase Db, WorldState World) Setup()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        return (db, WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20),
            [PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]));
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _action;
        public Probe(Action<SimulationContext> action)
        {
            _action = action;
        }
        public string Name { get { return "tremor-initializer-test"; } }
        public void Execute(SimulationContext context)
        {
            _action(context);
        }
    }
}
