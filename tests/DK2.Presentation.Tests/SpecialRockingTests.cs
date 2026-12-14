// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using Xunit;

namespace DK2.Presentation.Tests;

public sealed class SpecialRockingTests
{
    [Fact]
    public void FirstRefreshCapturesWithoutConsumingThePrivateRandomStream()
    {
        var rocking = new SpecialRocking();
        rocking.Refresh(new Dk2Angle(100), new Dk2Angle(200));
        Assert.Equal(100, rocking.Pitch.Value);
        Assert.Equal(200, rocking.Roll.Value);

        rocking.Refresh(default, default);
        Assert.Equal(116, rocking.Pitch.Value);
        Assert.Equal(176, rocking.Roll.Value);
    }

    [Fact]
    public void AHostIterationCapturesThenJittersTwiceEvenWithoutSimulationTicks()
    {
        var rocking = new SpecialRocking();
        for (int refresh = 0; refresh < SpecialRocking.HostRefreshes; refresh++)
        {
            rocking.Refresh(default, default);
        }
        Assert.Equal(2039, rocking.Pitch.Value);
        Assert.Equal(2044, rocking.Roll.Value);

        rocking.Refresh(default, default);
        Assert.Equal(14, rocking.Pitch.Value);
        Assert.Equal(2037, rocking.Roll.Value);
    }

    [Fact]
    public void UnhoverDoesNotResetTheLastTiltAndTheMiddleAngleDoesNotChangeYaw()
    {
        var rocking = new SpecialRocking();
        rocking.Refresh(default, default);
        rocking.Refresh(default, default);
        var ordinary = new RenderEuler(90f, 0f, 0f);
        RenderEuler first = rocking.Apply(ordinary);
        RenderEuler unhovered = rocking.Apply(ordinary);

        Assert.Equal(first, unhovered);
        Assert.Equal(90f, first.Yaw);
        Assert.Equal(MeshOrientation.Mesh(0, 16, 2024).Roll, first.Roll);
        Assert.Equal(MeshOrientation.Mesh(0, 16, 2024).Pitch, first.Pitch);
    }

    [Fact]
    public void ImmediateArtResetRetainsAnglesAndRecapturesThemBeforeDrawingAgain()
    {
        var rocking = new SpecialRocking();
        rocking.Refresh(default, default);
        rocking.Refresh(default, default);
        RenderEuler retained = rocking.Apply(default);
        rocking.Reset();
        Assert.Equal(retained, rocking.Apply(default));
        rocking.Refresh(default, default);
        Assert.Equal(16, rocking.Pitch.Value);
        Assert.Equal(2024, rocking.Roll.Value);
        rocking.Refresh(default, default);
        Assert.Equal(32, rocking.Pitch.Value);
        Assert.Equal(2000, rocking.Roll.Value);
    }

    [Fact]
    public void DifferentBoxesHaveIndependentStreams()
    {
        var first = new SpecialRocking();
        var second = new SpecialRocking();
        first.Refresh(default, default);
        first.Refresh(default, default);
        first.Refresh(default, default);
        second.Refresh(default, default);
        second.Refresh(default, default);
        Assert.Equal(16, second.Pitch.Value);
        Assert.Equal(2024, second.Roll.Value);
        Assert.Equal(2039, first.Pitch.Value);
    }
}
