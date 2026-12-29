// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Simulation;

namespace DK2.Presentation;

[Flags]
public enum ClassicCameraKeys
{
    None = 0, Left = 1, Right = 2, Up = 4, Down = 8,
    Fast = 16, TurnLeft = 32, TurnRight = 64,
    /// <summary>Yaw Left and Right: a fixed step a pass, where the turn keys take the elapsed time.</summary>
    YawLeft = 128, YawRight = 256,
}

public readonly record struct CameraFocusBounds(Vector3 Minimum, Vector3 Maximum)
{
    public Vector3 Clamp(Vector3 focus)
    {
        return Vector3.Clamp(focus, Minimum, Maximum);
    }
}

/// <summary>Ordinary-view keyboard and edge scrolling; evidence in classic-camera.md §7.</summary>
public sealed class ClassicCameraControls
{
    private readonly ClassicCamera _camera;
    /// <summary>The camera these controls turn and zoom.</summary>
    internal ClassicCamera Camera
    {
        get
        {
            return _camera;
        }
    }

    private readonly int _ticksPerSecond;
    private int _scrollSpeed;
    public int ScrollSpeed
    {
        get
        {
            return _scrollSpeed;
        }

        set
        {
            _scrollSpeed = Math.Clamp(value, 5, 20);
        }
    }
    private CameraFocusBounds? _bounds;
    private int _horizontalCoast, _verticalCoast;
    private long _fractionalMillisecondTicks;
    private long _nativeFrameTicks, _horizontalCoastCarry, _verticalCoastCarry, _yawCarry;
    /// <summary>What one pass with Yaw Left or Right held turns (0x00406C04, 0x00406C4C).</summary>
    private const int YawStep = 0x40;
    private ClassicCameraKeys _edgesSinceStep, _keysSinceStep;
    private const int MaximumPanMilliseconds = 1000;
    private bool _mouseMotionArmed;
    private readonly record struct ScreenPan(int XRaw, int YRaw);
    private enum DirectionStep { PanAndCount, Pan, Count }

    public ClassicCameraControls(ClassicCamera camera,
        int ticksPerSecond = SimulationTiming.OriginalTicksPerGameSecond, int scrollSpeed = 10,
        CameraFocusBounds? bounds = null)
    {
        _camera = camera ?? throw new ArgumentNullException(nameof(camera));
        if (ticksPerSecond <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ticksPerSecond));
        }

        if (scrollSpeed < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scrollSpeed));
        }

        _ticksPerSecond = ticksPerSecond;
        _scrollSpeed = scrollSpeed;
        _bounds = bounds;
    }

    /// <summary>Keeps the focus at another preset's height.</summary>
    internal void SetFocusHeight(float height)
    {
        if (_bounds is CameraFocusBounds bounds)
        {
            _bounds = new CameraFocusBounds(bounds.Minimum with { Y = height }, bounds.Maximum with { Y = height });
        }
    }

    /// <summary>The period the host steps the scroll counters on. DK2 steps them, and adds the coasting offset, once per
    /// HUD update with no elapsed-time factor (0x00406DF0), so its scroll speed follows how often that runs. The period
    /// is the adapter's choice (ADR-0828), not a measured DK2 rate.</summary>
    public static readonly TimeSpan NativeFramePeriod = TimeSpan.FromMilliseconds(44);

    /// <summary>One DK2 frame of <paramref name="elapsed"/> length, as 0x004066A0 and 0x00406DF0 run it: the counters decay
    /// one step, each edge and key direction pans by the timed step and adds to its counter, then the coasting offset is
    /// added whole. A host calls <see cref="AdvanceHostFrame"/> instead.</summary>
    public Vector3 Advance(Vector3 focus, ClassicCameraKeys keys, TimeSpan elapsed,
        ClassicCameraKeys edgeScroll = ClassicCameraKeys.None)
    {
        long milliseconds = TakeMilliseconds(elapsed);
        int panMilliseconds = (int)Math.Min(MaximumPanMilliseconds, milliseconds);
        bool fast = (keys & ClassicCameraKeys.Fast) != 0;
        DecayCoast();
        focus = PanDirections(focus, edgeScroll, fast: false, panMilliseconds, DirectionStep.PanAndCount);
        focus = PanDirections(focus, keys, fast, panMilliseconds, DirectionStep.PanAndCount);
        if (_horizontalCoast != 0 || _verticalCoast != 0)
        {
            focus = ApplyPan(focus, new ScreenPan(CoastOffset(_horizontalCoast), CoastOffset(_verticalCoast)));
        }

        Turn(keys, milliseconds);
        TurnByStep(keys, NativeFramePeriod.Ticks);
        return focus;
    }

    /// <summary>One host frame of <paramref name="elapsed"/> length, at any frame rate: the timed step pans by the elapsed
    /// time as in <see cref="Advance"/>, the counters step once per <see cref="NativeFramePeriod"/>, for every direction
    /// held since the last step, and the coasting offset is added in proportion to the elapsed time, so the distance per
    /// second does not follow the host's frame rate. A host frame of exactly one period is one <see cref="Advance"/>.</summary>
    public Vector3 AdvanceHostFrame(Vector3 focus, ClassicCameraKeys keys, TimeSpan elapsed,
        ClassicCameraKeys edgeScroll = ClassicCameraKeys.None)
    {
        long milliseconds = TakeMilliseconds(elapsed);
        int panMilliseconds = (int)Math.Min(MaximumPanMilliseconds, milliseconds);
        bool fast = (keys & ClassicCameraKeys.Fast) != 0;
        focus = PanDirections(focus, edgeScroll, fast: false, panMilliseconds, DirectionStep.Pan);
        focus = PanDirections(focus, keys, fast, panMilliseconds, DirectionStep.Pan);
        long coastTicks = Math.Min(elapsed.Ticks, MaximumPanMilliseconds * TimeSpan.TicksPerMillisecond);
        _edgesSinceStep |= edgeScroll;
        _keysSinceStep |= keys;
        _nativeFrameTicks += coastTicks;
        bool stepped = _nativeFrameTicks >= NativeFramePeriod.Ticks;
        for (; _nativeFrameTicks >= NativeFramePeriod.Ticks; _nativeFrameTicks -= NativeFramePeriod.Ticks)
        {
            DecayCoast();
            PanDirections(focus, _edgesSinceStep, fast: false, panMilliseconds, DirectionStep.Count);
            PanDirections(focus, _keysSinceStep, fast, panMilliseconds, DirectionStep.Count);
            _edgesSinceStep = edgeScroll;
            _keysSinceStep = keys;
        }

        if (stepped)
        {
            _edgesSinceStep = ClassicCameraKeys.None;
            _keysSinceStep = ClassicCameraKeys.None;
        }

        int horizontal = ScaledCoast(_horizontalCoast, coastTicks, ref _horizontalCoastCarry);
        int vertical = ScaledCoast(_verticalCoast, coastTicks, ref _verticalCoastCarry);
        if (horizontal != 0 || vertical != 0)
        {
            focus = ApplyPan(focus, new ScreenPan(horizontal, vertical));
        }

        Turn(keys, milliseconds);
        TurnByStep(keys, coastTicks);
        return focus;
    }

    /// <summary>The whole milliseconds of <paramref name="elapsed"/>, carrying the fraction to the next frame.</summary>
    private long TakeMilliseconds(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        }

        long milliseconds = elapsed.Ticks / TimeSpan.TicksPerMillisecond;
        _fractionalMillisecondTicks += elapsed.Ticks % TimeSpan.TicksPerMillisecond;
        milliseconds += _fractionalMillisecondTicks / TimeSpan.TicksPerMillisecond;
        _fractionalMillisecondTicks %= TimeSpan.TicksPerMillisecond;
        return milliseconds;
    }

    private void DecayCoast()
    {
        _horizontalCoast -= Math.Sign(_horizontalCoast);
        _verticalCoast -= Math.Sign(_verticalCoast);
    }

    /// <summary>The coasting packet's screen offset for one counter, per DK2 frame (0x00406DF0).</summary>
    private int CoastOffset(int coast)
    {
        return unchecked(_scrollSpeed * coast * 64) / 10;
    }

    /// <summary>The share of one counter's per-frame coasting offset that <paramref name="elapsedTicks"/> covers; the
    /// remainder is carried so short frames add up to the whole offset.</summary>
    private int ScaledCoast(int coast, long elapsedTicks, ref long carry)
    {
        long scaled = CoastOffset(coast) * elapsedTicks + carry;
        carry = scaled % NativeFramePeriod.Ticks;
        return (int)(scaled / NativeFramePeriod.Ticks);
    }

    private void Turn(ClassicCameraKeys keys, long milliseconds)
    {
        int turn = (int)(milliseconds & 2047);
        if ((keys & ClassicCameraKeys.TurnLeft) != 0)
        {
            _camera.Rotate(new Dk2Angle(unchecked((ushort)-turn)));
        }

        if ((keys & ClassicCameraKeys.TurnRight) != 0)
        {
            _camera.Rotate(new Dk2Angle((ushort)turn));
        }
    }

    /// <summary>The yaw keys' share of their per-pass step (0x00406BF1-0x00406C81) for <paramref name="elapsedTicks"/>, the
    /// remainder carried; the pass is <see cref="NativeFramePeriod"/> as for the coasting offset.</summary>
    private void TurnByStep(ClassicCameraKeys keys, long elapsedTicks)
    {
        int direction = ((keys & ClassicCameraKeys.YawRight) != 0 ? 1 : 0) - ((keys & ClassicCameraKeys.YawLeft) != 0 ? 1 : 0);
        if (direction == 0)
        {
            _yawCarry = 0;
            return;
        }

        long scaled = direction * YawStep * elapsedTicks + _yawCarry;
        _yawCarry = scaled % NativeFramePeriod.Ticks;
        _camera.Rotate(new Dk2Angle(unchecked((ushort)(scaled / NativeFramePeriod.Ticks))));
    }

    private Vector3 ApplyPan(Vector3 focus, ScreenPan pan)
    {
        if (_camera.PanLocked)
        {
            return focus;
        }

        focus += TransformPan(pan);
        return _bounds is { } bounds ? bounds.Clamp(focus) : focus;
    }

    private Vector3 PanDirections(Vector3 focus, ClassicCameraKeys directions, bool fast, int panMilliseconds, DirectionStep step)
    {
        if ((directions & ClassicCameraKeys.Left) != 0)
        {
            focus = PanDirection(focus, -1, 0, fast, panMilliseconds, step);
        }

        if ((directions & ClassicCameraKeys.Right) != 0)
        {
            focus = PanDirection(focus, 1, 0, fast, panMilliseconds, step);
        }

        if ((directions & ClassicCameraKeys.Up) != 0)
        {
            focus = PanDirection(focus, 0, -1, fast, panMilliseconds, step);
        }

        if ((directions & ClassicCameraKeys.Down) != 0)
        {
            focus = PanDirection(focus, 0, 1, fast, panMilliseconds, step);
        }

        return focus;
    }

    /// <summary>One direction packet (0x00407070, action 126): the timed pan, and two steps on its counter.</summary>
    private Vector3 PanDirection(Vector3 focus, int horizontal, int vertical, bool fast, int panMilliseconds, DirectionStep step)
    {
        if (step != DirectionStep.Count)
        {
            int x = unchecked(_ticksPerSecond * panMilliseconds * horizontal * 512) / 1000;
            int y = unchecked(_ticksPerSecond * panMilliseconds * vertical * 512) / 1000;
            if (fast) { x = unchecked(x * 8); y = unchecked(y * 8); }
            focus = ApplyPan(focus, new ScreenPan(x, y));
        }

        if (step != DirectionStep.Pan)
        {
            _horizontalCoast = Math.Clamp(_horizontalCoast + horizontal * 2, -6, 6);
            _verticalCoast = Math.Clamp(_verticalCoast + vertical * 2, -6, 6);
        }

        return focus;
    }

    /// <summary>Native screen deltas (right/down), after host sensitivity. X takes priority over Z;
    /// the first held frame arms the motion latch. Ordinary presets lock the vertical X angle.</summary>
    public void AdvancePointer(Vector2 delta, bool rotateHeld, bool zoomHeld)
    {
        if (!rotateHeld && !zoomHeld) { _mouseMotionArmed = false; return; }
        if (!_mouseMotionArmed) { _mouseMotionArmed = true; return; }
        if (rotateHeld)
        {
            _camera.Rotate(new Dk2Angle(unchecked((ushort)(-8 * (int)delta.X))));
        }
        else if (delta.Y > 0)
        {
            _camera.ZoomIn();
        }
        else if (delta.Y < 0)
        {
            _camera.ZoomOut();
        }
    }

    private Vector3 TransformPan(ScreenPan pan)
    {
        if (_camera.PanLocked)
        {
            return Vector3.Zero;
        }

        int sine = TrapRules.Sine(_camera.Yaw.Value), cosine = TrapRules.Cosine(_camera.Yaw.Value);
        int x = unchecked(((pan.XRaw * cosine) >> 16) - ((pan.YRaw * sine) >> 16));
        int y = unchecked(((pan.YRaw * cosine) >> 16) + ((pan.XRaw * sine) >> 16));
        x = unchecked(_camera.Zoom.Raw * x) >> 13;
        y = unchecked(_camera.Zoom.Raw * y) >> 13;
        // Ordinary presets fix focus height; the fast-scroll packet's vertical bit clamps away.
        return new Vector3(x / (float)Fp32.One, 0, -y / (float)Fp32.One);
    }
}
