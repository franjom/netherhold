// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Data.Save;

namespace DK2.Presentation;

/// <summary>The keeper's three views, Isometric, Top Down and Oblique (keys F1 to F3, <c>0x0040606B</c>-<c>0x004061CF</c>): the
/// level's camera presets 3, 5 and 4, and the timed move between them (<c>Camera_SetMode</c> <c>0x0044AF9F</c>-<c>0x0044B255</c>).
/// Asking for the current view runs the move too, as in DK2.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/classic-camera.md#10-the-three-view-keys-2026-12-29")]
public sealed class CameraViews
{
    /// <summary>The length of a move inside one mode class (<c>0x0044ADF5</c>-<c>0x0044AE05</c>).</summary>
    public const int MoveMilliseconds = 500;

    private readonly ClassicCamera _camera;
    private readonly ClassicCameraControls _controls;
    private readonly IReadOnlyList<CameraThing> _presets;
    private readonly float _zoomOutLimitScale;
    private readonly PossessionFlight _flight = new PossessionFlight();

    public CameraViews(ClassicCamera camera, ClassicCameraControls controls, IReadOnlyList<CameraThing> presets, float zoomOutLimitScale)
    {
        _camera = camera ?? throw new ArgumentNullException(nameof(camera));
        _controls = controls ?? throw new ArgumentNullException(nameof(controls));
        _presets = presets ?? throw new ArgumentNullException(nameof(presets));
        _zoomOutLimitScale = zoomOutLimitScale;
    }

    public ClassicCameraMode Mode { get; private set; } = ClassicCameraMode.Dungeon;

    /// <summary>A move runs (<c>+0xDD8</c>): the picture is the move's, and ordinary input waits (<c>0x0044D590</c>).</summary>
    public bool Moving
    {
        get
        {
            return _flight.Active;
        }
    }

    /// <summary>Starts the move to <paramref name="mode"/>. The camera and its controls are the new view's from the start. Returns
    /// the focus, over the same point at the preset's height; unchanged when the level has no such preset.</summary>
    public Vector3 Request(ClassicCameraMode mode, Vector3 focus, long nowMilliseconds)
    {
        if (ClassicCameraSetup.Preset(_presets, mode) is not CameraThing preset)
        {
            return focus;
        }

        CameraFlightState from = _flight.Active ? _flight.State : _camera.State(focus);
        _camera.Use(preset with { MaxZoom = ClassicCameraSetup.ZoomOutLimit(preset.MaxZoom, _zoomOutLimitScale) });
        // One raw unit under the preset's height, as the ordinary view's 4095. DK2 bounds it by the clip box (0x0044AFBC), whose
        // top is that height in presets 3 and 4; Top Down's box is empty and gives -1 there, 0 here.
        focus.Y = Math.Max(0, preset.Z - 1) / (float)Fp32.One;
        _controls.SetFocusHeight(focus.Y);
        _flight.Start(from, _camera.State(focus), nowMilliseconds, MoveMilliseconds);
        Mode = mode;
        return focus;
    }

    /// <summary>The camera over <paramref name="focus"/> as a saved game keeps it (<c>0x004499A0</c>). DK2 keeps a running
    /// move, <paramref name="glide"/> or timed zoom with its end on the system's clock, so after a load the
    /// first frame puts it at its target (<c>0x0044CA56</c>-<c>0x0044CA70</c>), except after a restart of the computer, when it creeps
    /// there. Ours keeps the target.</summary>
    public SavedCamera Save(Vector3 focus, CameraGlide glide)
    {
        if (glide is null)
        {
            throw new ArgumentNullException(nameof(glide));
        }

        focus = glide.Active ? glide.Target with { Y = focus.Y } : focus;
        CameraFlightState state = _camera.State(focus);
        return new SavedCamera(state.X, state.Y, state.Z, _camera.SavedZoom.Raw, (ushort)state.Yaw, (byte)Mode);
    }

    /// <summary>Puts a saved camera back at once (<c>0x004499E0</c>) and returns its focus.</summary>
    public Vector3 Restore(SavedCamera saved)
    {
        if (saved is null)
        {
            throw new ArgumentNullException(nameof(saved));
        }

        var mode = (ClassicCameraMode)saved.View;
        if (ClassicCameraSetup.Preset(_presets, mode) is CameraThing preset)
        {
            _camera.Use(preset with { MaxZoom = ClassicCameraSetup.ZoomOutLimit(preset.MaxZoom, _zoomOutLimitScale) });
            _camera.RestoreZoom(new Fp32(saved.Zoom));
            Mode = mode;
        }

        _camera.Face(new Dk2Angle(saved.Yaw));
        float height = saved.Height / (float)Fp32.One;
        _controls.SetFocusHeight(height);
        return new Vector3(saved.X / (float)Fp32.One, height, -saved.Y / (float)Fp32.One);
    }

    public void Step(long nowMilliseconds)
    {
        _flight.Step(nowMilliseconds);
    }

    /// <summary>The move's picture, or null when none runs.</summary>
    public ClassicCameraPose? Pose(CameraViewport viewport)
    {
        return _flight.Active ? _camera.Pose(_flight.State, viewport, firstPersonShare: 0) : null;
    }

    /// <summary><paramref name="camera"/> with ordinary input off while a move runs.</summary>
    public HudVisibility Gate(HudVisibility camera)
    {
        return camera with { AllowOrdinaryInput = camera.AllowOrdinaryInput && !Moving };
    }
}
