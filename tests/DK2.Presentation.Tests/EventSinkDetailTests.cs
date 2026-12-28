// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>The view's sinks read typed payloads only, so each asks for <see cref="SimEvent.Detail"/> exactly
/// when the sink it forwards to does.</summary>
public sealed class EventSinkDetailTests
{
    // The constructors only store what they are given, and ReadsDetail touches nothing but the downstream sink.
    private static readonly Dictionary<string, Func<ISimulationEventSink, ISimulationEventSink>> Forwarders =
        new Dictionary<string, Func<ISimulationEventSink, ISimulationEventSink>>
        {
            [nameof(DeferredEventSink)] = next => new DeferredEventSink(next),
            [nameof(HandCursorEventSink)] = next => new HandCursorEventSink(null!, PlayerIds.FirstKeeper, next),
            [nameof(Level6aTortureSpeech)] = next => new Level6aTortureSpeech(null!, null!, next),
            [nameof(LocalPickupEffectSink)] = next => new LocalPickupEffectSink(null!, next),
            [nameof(ScriptedViewDirector)] = next => new ScriptedViewDirector(PlayerIds.FirstKeeper, _ => null, _ => null, next),
            [nameof(TerrainEffectQueue)] = next => new TerrainEffectQueue(null!, null!, null!, next),
            [nameof(VisibilityEventSink)] = next => new VisibilityEventSink(null!, (WorldState)null!, PlayerIds.FirstKeeper, next),
            [nameof(WorldSoundDirector)] = next => new WorldSoundDirector(next),
        };

    public static TheoryData<string> Names
    {
        get
        {
            return [.. Forwarders.Keys];
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AForwardingSink_AsksForDetailOnlyWhenItsDownstreamDoes(string name)
    {
        Assert.True(Forwarders[name](new ListEventSink()).ReadsDetail);
        Assert.False(Forwarders[name](NullEventSink.Instance).ReadsDetail);
    }

    [Fact]
    public void ASinkWithNoDownstream_DoesNotAskForDetail()
    {
        Assert.False(new WorldSoundDirector().ReadsDetail);
        Assert.False(new HandCursorEventSink(null!, PlayerIds.FirstKeeper).ReadsDetail);
    }
}
