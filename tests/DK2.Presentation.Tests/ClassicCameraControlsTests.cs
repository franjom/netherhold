// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;

namespace DK2.Presentation.Tests;

public class ClassicCameraControlsTests
{
    [Fact]
    public void MouseRotateArmsOnTheFirstHeldFrameAndUsesMinusEightAngleUnitsPerPixel()
    {
        var camera = new ClassicCamera(Profile());
        var controls = new ClassicCameraControls(camera);
        controls.AdvancePointer(new Vector2(4, 0), rotateHeld: true, zoomHeld: false);
        Assert.Equal(0 * 360f / 2048, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
        controls.AdvancePointer(new Vector2(4, 0), rotateHeld: true, zoomHeld: false);
        Assert.Equal(2016 * 360f / 2048, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
        controls.AdvancePointer(default, rotateHeld: false, zoomHeld: false);
        controls.AdvancePointer(new Vector2(4, 0), rotateHeld: true, zoomHeld: false);
        Assert.Equal(2016 * 360f / 2048, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
    }

    [Fact]
    public void MouseZoomUsesOnlyVerticalSignAndRotationTakesPriority()
    {
        var camera = new ClassicCamera(Profile());
        var controls = new ClassicCameraControls(camera);
        controls.AdvancePointer(default, rotateHeld: false, zoomHeld: true);
        controls.AdvancePointer(new Vector2(0, 1), rotateHeld: false, zoomHeld: true);
        Assert.Equal(38720, camera.Zoom.Raw);
        controls.AdvancePointer(new Vector2(1, 5), rotateHeld: true, zoomHeld: true);
        Assert.Equal(38720, camera.Zoom.Raw);
        Assert.Equal(2040 * 360f / 2048, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
    }

    [Theory]
    [InlineData(0, ClassicCameraKeys.Left, ClassicCameraKeys.Right, 200)]
    [InlineData(4095, ClassicCameraKeys.Right, ClassicCameraKeys.Left, 3895)]
    public void OpposingEdgeAndKeyboardCommandsClampSeparately(int startRaw,
        ClassicCameraKeys edge, ClassicCameraKeys key, int expectedRaw)
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()), bounds:
            new CameraFocusBounds(Vector3.Zero, new Vector3(4095 / 4096f, 0, 0)));
        Vector3 result = controls.Advance(new Vector3(startRaw / 4096f, 0, 0), key,
            TimeSpan.FromMilliseconds(20), edge);
        Assert.Equal(expectedRaw / 4096f, result.X);
    }

    private static CameraThing Profile()
    {
        return new CameraThing(new byte[84])
        {
            CameraId = 3,
            Zoom = 40960,
            MinZoom = 16384,
            MaxZoom = 53248,
            Lens = 8192,
            AnglePitch = 220,
            Flags = 0x26,
        };
    }

    [Theory]
    [InlineData(40960, 840)]
    [InlineData(16384, 336)]
    [InlineData(53247, 1090)]
    public void FirstRightFrameCombinesTimedStepWithScrollAcceleration(int zoom, int expectedRaw)
    {
        var camera = new ClassicCamera(Profile()); camera.SetZoom(new Fp32(zoom));
        var controls = new ClassicCameraControls(camera);
        Assert.Equal(new Vector3(expectedRaw / 4096f, 0, 0),
            controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(20)));
    }

    [Fact]
    public void HeldScrollAcceleratesToSixAndCoastsForFiveReleaseFrames()
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        foreach (int raw in new[] { 840, 1160, 1480, 1800, 2120, 2120 })
        {
            Assert.Equal(raw / 4096f, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(20)).X);
        }

        foreach (int raw in new[] { 1600, 1280, 960, 640, 320, 0 })
        {
            Assert.Equal(raw / 4096f, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.None, TimeSpan.FromMilliseconds(20)).X);
        }
    }

    [Fact]
    public void SpeedScrollMultipliesTheTimedStepWithoutMultiplyingTheCoast()
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        Assert.Equal(2240 / 4096f,
            controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right | ClassicCameraKeys.Fast, TimeSpan.FromMilliseconds(20)).X);
        Assert.Equal(320 / 4096f, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.None, TimeSpan.FromMilliseconds(20)).X);
    }

    [Fact]
    public void DiagonalKeysRemainSeparateNativeCommands()
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        Assert.Equal(new Vector3(840 / 4096f, 0, 840 / 4096f),
            controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right | ClassicCameraKeys.Up, TimeSpan.FromMilliseconds(20)));
    }

    [Fact]
    public void RotationUsesMillisecondsAndFollowsThePanInTheSameFrame()
    {
        var camera = new ClassicCamera(Profile());
        var controls = new ClassicCameraControls(camera);
        Assert.Equal(new Vector3(840 / 4096f, 0, 0), controls.Advance(System.Numerics.Vector3.Zero,
            ClassicCameraKeys.Right | ClassicCameraKeys.TurnRight, TimeSpan.FromMilliseconds(20)));
        Assert.Equal(20 * 360f / 2048, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
    }

    [Fact]
    public void LongFramesCapTimedPanAtOneSecondButRetainTheNativeTurnDelta()
    {
        var camera = new ClassicCamera(Profile());
        var controls = new ClassicCameraControls(camera);
        Assert.Equal(10880 / 4096f, controls.Advance(System.Numerics.Vector3.Zero,
            ClassicCameraKeys.Right | ClassicCameraKeys.TurnRight, TimeSpan.FromSeconds(2)).X);
        Assert.Equal(2000 * 360f / 2048, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
    }

    [Fact]
    public void FractionalMillisecondsAccumulateAcrossIdleFrames()
    {
        var camera = new ClassicCamera(Profile());
        var controls = new ClassicCameraControls(camera);
        for (int i = 0; i < 3; i++)
        {
            controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.TurnRight, TimeSpan.FromTicks(15_000));
        }

        Assert.Equal(4 * 360f / 2048, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
    }

    [Theory]
    [InlineData(8, 10, 1045)]
    [InlineData(4, 20, 1480)]
    public void AuthoredTickRateAndScrollPreferenceRemainDistinct(int tickRate, int scrollSpeed, int expectedRaw)
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()), tickRate, scrollSpeed);
        Assert.Equal(expectedRaw / 4096f, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(20)).X);
    }

    [Fact]
    public void DiagonalYawKeepsNativeSignedShiftRounding()
    {
        var camera = new ClassicCamera(Profile(), new Dk2Angle(256));
        var controls = new ClassicCameraControls(camera);
        Assert.Equal(new Vector3(590 / 4096f, 0, -590 / 4096f),
            controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(20)));
    }

    [Fact]
    public void ProfileLocksSuppressPanAndTurn()
    {
        var camera = new ClassicCamera(Profile() with { Flags = 0x67 });
        var controls = new ClassicCameraControls(camera);
        Assert.Equal(Vector3.Zero, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right | ClassicCameraKeys.TurnRight,
            TimeSpan.FromMilliseconds(20)));
        Assert.Equal(0, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).YawDegrees);
    }

    [Fact]
    public void EdgeAndKeyScrollingSubmitSeparateStepsAndShareAcceleration()
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        Assert.Equal(1400 / 4096f, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Right | ClassicCameraKeys.Fast,
            TimeSpan.FromMilliseconds(20), edgeScroll: ClassicCameraKeys.Left).X);
        Assert.Equal(Vector3.Zero, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.None, TimeSpan.FromMilliseconds(20)));
    }

    [Fact]
    public void EdgeScrollingDoesNotInheritTheKeyboardSpeedModifier()
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        Assert.Equal(840 / 4096f, controls.Advance(System.Numerics.Vector3.Zero, ClassicCameraKeys.Fast,
            TimeSpan.FromMilliseconds(20), edgeScroll: ClassicCameraKeys.Right).X);
    }

    /// <summary>Holding Right until the counter is full, then the focus distance over the next second.</summary>
    private static float HeldScrollPerSecond(int framesPerSecond)
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        var frame = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / framesPerSecond);
        Vector3 focus = Vector3.Zero;
        for (int i = 0; i < framesPerSecond; i++)
        {
            focus = controls.AdvanceHostFrame(focus, ClassicCameraKeys.Right, frame);
        }

        float start = focus.X;
        for (int i = 0; i < framesPerSecond; i++)
        {
            focus = controls.AdvanceHostFrame(focus, ClassicCameraKeys.Right, frame);
        }

        return focus.X - start;
    }

    [Fact]
    public void AHostFrameOfOneNativePeriodIsOneNativeFrame()
    {
        var native = new ClassicCameraControls(new ClassicCamera(Profile()));
        var host = new ClassicCameraControls(new ClassicCamera(Profile()));
        ClassicCameraKeys[] held =
        [
            ClassicCameraKeys.Right, ClassicCameraKeys.Right, ClassicCameraKeys.Right | ClassicCameraKeys.Up, ClassicCameraKeys.Right,
            ClassicCameraKeys.None, ClassicCameraKeys.Left | ClassicCameraKeys.Fast, ClassicCameraKeys.None, ClassicCameraKeys.None,
        ];
        foreach (ClassicCameraKeys keys in held)
        {
            Assert.Equal(native.Advance(Vector3.Zero, keys, ClassicCameraControls.NativeFramePeriod, ClassicCameraKeys.Down),
                host.AdvanceHostFrame(Vector3.Zero, keys, ClassicCameraControls.NativeFramePeriod, ClassicCameraKeys.Down));
        }
    }

    [Fact]
    public void TheHeldScrollSpeedAtTheAdaptersPeriodDoesNotFollowTheHostFrameRate()
    {
        // At default zoom (times 5): the timed step is 4 * 512 a second, the coast 10 * 6 * 64 / 10 = 384 a period.
        float periodsPerSecond = (float)(TimeSpan.FromSeconds(1) / ClassicCameraControls.NativeFramePeriod);
        float perSecond = (4 * 512 + 384 * periodsPerSecond) * 5 / 4096f;
        foreach (int framesPerSecond in new[] { 20, 30, 60, 144, 165, 240 })
        {
            Assert.InRange(HeldScrollPerSecond(framesPerSecond), perSecond * 0.97f, perSecond * 1.03f);
        }
    }

    [Fact]
    public void TheCoastTailEndsWithinSixPeriodsOfLettingGo()
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        TimeSpan frame = ClassicCameraControls.NativeFramePeriod / 10;
        Vector3 focus = Vector3.Zero;
        for (int i = 0; i < 100; i++)
        {
            focus = controls.AdvanceHostFrame(focus, ClassicCameraKeys.Right, frame);
        }

        // Let go on a step: the counter stays 6 for the nine frames before the next step, then reads 5, 4, 3, 2, 1 for
        // one period each.
        float released = focus.X;
        for (int i = 0; i < 60; i++)
        {
            focus = controls.AdvanceHostFrame(focus, ClassicCameraKeys.None, frame);
        }

        float tail = focus.X - released;
        Assert.Equal(64 * (6 * 0.9f + 5 + 4 + 3 + 2 + 1) * 5 / 4096f, tail, 3);
        Assert.Equal(focus, controls.AdvanceHostFrame(focus, ClassicCameraKeys.None, frame));
    }

    [Fact]
    public void ATapShorterThanAPeriodStillCountsOnce()
    {
        var controls = new ClassicCameraControls(new ClassicCamera(Profile()));
        TimeSpan frame = ClassicCameraControls.NativeFramePeriod / 10;
        Vector3 focus = controls.AdvanceHostFrame(Vector3.Zero, ClassicCameraKeys.Right, frame);
        float tapped = focus.X;
        for (int i = 0; i < 60; i++)
        {
            focus = controls.AdvanceHostFrame(focus, ClassicCameraKeys.None, frame);
        }

        // The step after the tap counts it as 2, the next reads 1: 64 * (2 + 1) at five times zoom.
        Assert.Equal(64 * (2 + 1) * 5 / 4096f, focus.X - tapped, 3);
    }

    [Fact]
    public void AHostFrameKeepsTheFocusBoundsAndThePanLock()
    {
        var bounded = new ClassicCameraControls(new ClassicCamera(Profile()), bounds:
            new CameraFocusBounds(Vector3.Zero, new Vector3(100 / 4096f, 0, 0)));
        Vector3 focus = Vector3.Zero;
        for (int i = 0; i < 30; i++)
        {
            focus = bounded.AdvanceHostFrame(focus, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(16));
        }

        Assert.Equal(100 / 4096f, focus.X);
        var locked = new ClassicCameraControls(new ClassicCamera(Profile() with { Flags = 0x67 }));
        for (int i = 0; i < 30; i++)
        {
            Assert.Equal(Vector3.Zero, locked.AdvanceHostFrame(Vector3.Zero, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(16)));
        }
    }
}
