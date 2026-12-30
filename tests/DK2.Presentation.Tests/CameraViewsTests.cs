// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Data.Save;

namespace DK2.Presentation.Tests;

/// <summary>Q2300: the move between the Isometric, Top Down and Oblique views (0x0044AF9F-0x0044B255), on the presets of the
/// shipped GlobalVariables.kwd.</summary>
public class CameraViewsTests
{
    private static readonly CameraViewport Viewport = new CameraViewport(1600, 1600, 1200);
    private static readonly Vector3 Focus = new Vector3(10.5f, 4095f / 4096, -12.5f);

    private readonly ClassicCamera _camera;
    private readonly ClassicCameraControls _controls;
    private readonly CameraViews _views;

    public CameraViewsTests()
    {
        CameraThing[] presets = [Preset(3, 4096, 40960, 53248, 8192, 220, 20480), Preset(4, 4096, 118784, 212992, 40960, 240, 65536),
            Preset(5, 0, 24576, 53248, 8192, 0, 20480)];
        _camera = new ClassicCamera(presets[0], new Dk2Angle(259));
        _controls = new ClassicCameraControls(_camera, 4, 5, CameraFocus.Bounds(30, 30));
        _views = new CameraViews(_camera, _controls, presets, 1);
    }

    private static CameraThing Preset(ushort id, int z, int zoom, int maxZoom, int lens, ushort pitch, int distance)
    {
        return new CameraThing(new byte[84])
        {
            CameraId = id, Z = z, Zoom = zoom, MinZoom = 16384, MaxZoom = maxZoom, Lens = lens, AnglePitch = pitch,
            ViewDistance = distance, Flags = 0x26,
        };
    }

    [Theory]
    [InlineData(ClassicCameraMode.Dungeon, 40960, 8192, 220, 4095)]
    [InlineData(ClassicCameraMode.TopDown, 40960, 8192, 0, 0)]
    [InlineData(ClassicCameraMode.Overhead, 204800, 40960, 240, 4095)]
    public void AViewKeepsThePointAndScalesTheZoomByTheLens(ClassicCameraMode mode, int zoom, int lens, int pitch, int height)
    {
        CameraFlightState state = _camera.State(_views.Request(mode, Focus, 1000));
        Assert.Equal((43008, 51200, height, zoom, lens, 256, pitch),
            (state.X, state.Y, state.Z, state.Zoom, state.Lens, state.Yaw, state.Pitch));
        Assert.Equal(mode, _views.Mode);
    }

    // A won level's zoom (0x5800) is no preset's own; the load gives back what was saved, whatever the view's limits (0x004499E0).
    [Theory]
    [InlineData(ClassicCameraMode.Dungeon, 22528)]
    [InlineData(ClassicCameraMode.TopDown, 45000)]
    [InlineData(ClassicCameraMode.Overhead, 213500)]
    public void ASavedCameraComesBackWithoutAMove(ClassicCameraMode mode, int zoom)
    {
        Vector3 focus = _views.Request(mode, Focus, 0);
        _camera.Face(new Dk2Angle(777));
        _camera.ZoomTo(new Fp32(zoom), 1, 0);
        _camera.AdvanceZoom(1);
        ClassicCameraPose before = _camera.Pose(focus, Viewport);

        var other = new CameraViewsTests();
        Vector3 back = other._views.Restore(_views.Save(focus, new CameraGlide()));

        Assert.Equal(focus, back);
        Assert.Equal(before, other._camera.Pose(back, Viewport));
        Assert.Equal((mode, zoom, 777), (other._views.Mode, other._camera.Zoom.Raw, (int)other._camera.Yaw.Value));
        Assert.False(other._views.Moving);
        Assert.Equal(focus.Y, other._controls.Advance(back, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(44)).Y);
    }

    // The end of a timed zoom or glide is on the system's clock, so a load finds it passed (0x0044CA56-0x0044CA70).
    [Fact]
    public void ASaveDuringAGlideAndAZoomKeepsWhereTheyEnd()
    {
        var glide = new CameraGlide();
        glide.Start(Focus, new TilePos(20, 5), 30, 30, 0);
        _camera.ZoomTo(new Fp32(22528), 1000, 0);
        _camera.AdvanceZoom(500);
        SavedCamera saved = _views.Save(glide.Advance(Focus, 10), glide);
        Assert.Equal(new SavedCamera(83968, 22528, 4095, 22528, 259, 3), saved);
    }

    [Fact]
    public void TheScaledZoomStaysInsideTheNewViewsLimits()
    {
        _camera.SetZoom(new Fp32(53247));
        _views.Request(ClassicCameraMode.Overhead, Focus, 0);
        Assert.Equal(212991, _camera.Zoom.Raw);
        _views.Request(ClassicCameraMode.Dungeon, Focus, 1000);
        Assert.Equal(42598, _camera.Zoom.Raw);
    }

    [Theory]
    [InlineData(ClassicCameraMode.TopDown)]
    [InlineData(ClassicCameraMode.Dungeon)]
    public void TheMoveTakesHalfASecondAndHoldsOrdinaryInputBack(ClassicCameraMode mode)
    {
        var open = new HudVisibility(true, true);
        Vector3 focus = _views.Request(mode, Focus, 1000);
        ClassicCameraPose start = _views.Pose(Viewport)!.Value;
        Assert.Equal(90f - 220 * 360f / 2048, start.PitchDegrees, 3);
        Assert.Equal(new HudVisibility(true, false), _views.Gate(open));
        _views.Step(1250);
        float target = mode == ClassicCameraMode.TopDown ? 0 : 220;
        Assert.Equal(90f - (220 + target) / 2 * 360f / 2048, _views.Pose(Viewport)!.Value.PitchDegrees, 3);
        _views.Step(1499);
        Assert.True(_views.Moving);
        _views.Step(1500);
        Assert.Null(_views.Pose(Viewport));
        Assert.Equal(open, _views.Gate(open));
        Assert.Equal(90f - target * 360f / 2048, _camera.Pose(focus, Viewport).PitchDegrees, 3);
    }

    [Fact]
    public void PanningAfterAChangeStaysAtTheNewHeight()
    {
        Vector3 focus = _views.Request(ClassicCameraMode.TopDown, Focus, 0);
        Vector3 panned = _controls.Advance(focus, ClassicCameraKeys.Right, TimeSpan.FromMilliseconds(44));
        Assert.NotEqual(focus.X, panned.X);
        Assert.Equal(0, panned.Y);
    }

    [Fact]
    public void ARequestDuringAMoveGoesOnFromWhereThePictureIs()
    {
        Vector3 focus = _views.Request(ClassicCameraMode.TopDown, Focus, 0);
        _views.Step(250);
        ClassicCameraPose middle = _views.Pose(Viewport)!.Value;
        _views.Request(ClassicCameraMode.Dungeon, focus, 250);
        Assert.Equal(middle, _views.Pose(Viewport)!.Value);
        _views.Step(749);
        Assert.True(_views.Moving);
        _views.Step(750);
        Assert.False(_views.Moving);
    }

    [Fact]
    public void AMissingPresetChangesNothing()
    {
        var views = new CameraViews(_camera, _controls, [], 1);
        Assert.Equal(Focus, views.Request(ClassicCameraMode.TopDown, Focus, 0));
        Assert.False(views.Moving);
        Assert.Equal(40960, _camera.Zoom.Raw);
    }

    [Fact]
    public void AGlideWaitsForTheMoveAndKeepsTheNewHeight()
    {
        var glide = new CameraGlide();
        glide.Start(Focus, new TilePos(20, 12), 30, 30, 0);
        Vector3 before = glide.Advance(Focus, 100);
        glide.Delay(500);
        Vector3 after = glide.Advance(before with { Y = 0 }, 600);
        Assert.Equal(before with { Y = 0 }, after);
    }
}
