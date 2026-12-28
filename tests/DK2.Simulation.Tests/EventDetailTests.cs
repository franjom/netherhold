// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>An event's text is built only for a sink that reads it (<see cref="EventDetailHandler"/>).</summary>
public sealed class EventDetailTests
{
    [Fact]
    public void ASinkThatReadsDetail_GetsTheWholeText()
    {
        var sink = new ListEventSink();

        InATick(sink, context => context.Emit("test", "formatted",
            $"id={7} hex={237:X} name={"imp"} " + $"none={(string?)null}"));

        SimEvent only = Assert.Single(sink.Events);
        Assert.Equal("formatted", only.Kind);
        Assert.Equal("id=7 hex=ED name=imp none=", only.Detail);
    }

    [Fact]
    public void ASinkThatDoesNot_GetsTheEventWithoutTheTextBeingFormatted()
    {
        var sink = new DetailFreeSink();
        int formatted = 0;

        InATick(sink, context => context.Emit("test", "skipped", $"value={++formatted}"));

        SimEvent only = Assert.Single(sink.Events);
        Assert.Equal("skipped", only.Kind);
        Assert.Equal("", only.Detail);
        Assert.Equal(0, formatted);
    }

    [Fact]
    public void TheTypedRequests_ArriveWithoutTheirText()
    {
        var sink = new DetailFreeSink();
        var effect = new ViewEffectRequest(new EffectId(237), PlayerIds.FirstKeeper, default);

        InATick(sink, context =>
        {
            context.RequestEffect("test", effect);
            context.RequestSound("test", default);
            context.RequestView("test", default);
        });

        Assert.Equal(["effect_requested", "thing_sound", "scripted_view"], sink.Events.Select(e => e.Kind));
        Assert.Equal(effect, sink.Events[0].EffectRequest);
        Assert.NotNull(sink.Events[1].ThingSound);
        Assert.NotNull(sink.Events[2].ScriptedView);
        Assert.All(sink.Events, e => Assert.Equal("", e.Detail));
    }

    [Fact]
    public void AnUnreadDetail_AllocatesNothing()
    {
        long allocated = -1;

        InATick(NullEventSink.Instance, context =>
        {
            EmitMany(context);
            long before = GC.GetAllocatedBytesForCurrentThread();
            EmitMany(context);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        });

        Assert.Equal(0, allocated);
    }

    [Fact]
    public void SkippingDetail_ChangesNeitherTheRunNorItsEvents()
    {
        GameSimulation read = DiggingImp();
        GameSimulation unread = DiggingImp();
        var readSink = new ListEventSink();
        var unreadSink = new DetailFreeSink();
        read.ObserveWith(readSink);
        unread.ObserveWith(unreadSink);

        for (int t = 0; t < 300; t++)
        {
            read.Tick();
            unread.Tick();
            Assert.True(read.StateHash() == unread.StateHash(), $"skipping the text changed the run at {read.CurrentTick}");
        }

        Assert.NotEmpty(readSink.Events);
        Assert.Equal(readSink.Events.Select(e => (e.Tick, e.System, e.Kind)),
            unreadSink.Events.Select(e => (e.Tick, e.System, e.Kind)));
    }

    private static void EmitMany(SimulationContext context)
    {
        for (int i = 0; i < 1000; i++)
        {
            context.Emit("test", "many", $"creature={i} tick={context.Tick.Value}");
        }
    }

    private static void InATick(ISimulationEventSink sink, Action<SimulationContext> rule)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [(byte)0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var simulation = new GameSimulation(database, world, 1, [new RuleSystem(rule)]);
        simulation.ObserveWith(sink);
        simulation.Tick();
    }

    private static GameSimulation DiggingImp()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [(byte)0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        world.SpawnCreature(database, Dk2TerrainFixture.ImpCreatureId, PlayerIds.FirstKeeper, new TilePos(2, 2));
        world.Tile(new TilePos(4, 2)).SetTaggedBy(PlayerIds.FirstKeeper, true);
        return new GameSimulation(database, world, 99, Dk2TerrainFixture.DefaultSystems());
    }

    private sealed class DetailFreeSink : ISimulationEventSink
    {
        private readonly List<SimEvent> _events = [];

        public IReadOnlyList<SimEvent> Events
        {
            get
            {
                return _events;
            }
        }

        public bool ReadsDetail
        {
            get
            {
                return false;
            }
        }

        public void Emit(in SimEvent simEvent)
        {
            _events.Add(simEvent);
        }
    }

    private sealed class RuleSystem : ISimulationSystem
    {
        private readonly Action<SimulationContext> _rule;

        public RuleSystem(Action<SimulationContext> rule)
        {
            _rule = rule;
        }

        public string Name
        {
            get
            {
                return "EventDetailTest";
            }
        }

        public void Execute(SimulationContext context)
        {
            _rule(context);
        }
    }
}
