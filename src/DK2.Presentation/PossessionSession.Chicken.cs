// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>A possessed Chicken: the view rides on the bird, which keeps its own will. The keys, the mouse and the
/// panel do nothing (each asks for a creature); the right button leaves.</summary>
public sealed partial class PossessionSession
{
    private int _birdId;
    private ChickenEye _eye;

    /// <summary>The possessed Chicken whose view this is, or 0.</summary>
    public int PossessedObjectId
    {
        get
        {
            return _birdId;
        }
    }

    /// <summary>The object whose model is left out, by the rule of <see cref="HiddenCreatureId"/>, or 0.</summary>
    public int HiddenObjectId
    {
        get
        {
            return _flight.Active ? 0 : _birdId;
        }
    }

    /// <summary>The view on the bird as it is drawn this frame (<c>0x0044C504</c>-<c>0x0044C6CE</c>): its point between
    /// its two last turns, its height added, facing its heading. Call before the camera is placed.</summary>
    public void Follow(in ObjectView bird, float fraction)
    {
        if (_birdId == 0 || bird.Id != _birdId || _flight.Active)
        {
            return;
        }

        fraction = PoseInterpolator.Clamp01(fraction);
        int x = Between(bird.PreviousPosX, bird.PosX, fraction), y = Between(bird.PreviousPosY, bird.PosY, fraction);
        _eye.Advance(x, y, _birdClock);
        _view.Place(x, y, Between(bird.PreviousHeight, bird.Height, fraction) + _database.ObjectById(bird.ObjectTypeId)!.Height.Raw,
            bird.PreviousHeading + (int)(PoseInterpolator.ShortestArc(bird.PreviousHeading, bird.Heading) * fraction), _eye.Pitch);
    }

    private long _birdClock;

    private static int Between(int previous, int current, float fraction)
    {
        return previous + (int)((current - previous) * fraction);
    }

    private PossessionUpdate UpdateBird(WorldState world, PlayerId viewer, ObjectState bird, in PossessionInput input,
        ClassicCamera? ordinary, Vector3 ordinaryFocus, ICollection<PlayerCommand> commands)
    {
        bool entered = _birdId != bird.Id;
        _birdId = bird.Id;
        _birdClock = input.ClockMilliseconds;
        if (entered)
        {
            _sniper.Reset();
            _controls.Reset();
            _view.Place(bird.PosX, bird.PosY, FloorHeightRules.At(world, _database, bird.PosX, bird.PosY)
                + _database.ObjectById(bird.ObjectTypeId)!.Height.Raw, bird.Heading, PossessionView.Horizon);
            if (ordinary != null)
            {
                _flight.Start(_ending == Ending.None ? ordinary.State(ordinaryFocus) : _flight.Active ? _flight.State : _flight.Target,
                    PossessionFlight.FirstPerson(_view, _preset), input.ClockMilliseconds);
            }
            else
            {
                _flight.Cancel();
            }

            _ending = Ending.None;
            _eye.Start(input.ClockMilliseconds);
        }

        bool flying = _flight.Active;
        if (flying && _flight.Step(input.ClockMilliseconds))
        {
            _eye.Start(input.ClockMilliseconds);
        }

        PointerLockWanted = input.Allowed;
        if (!flying && input.Allowed)
        {
            RequestLeave(viewer, input, commands);
        }

        return new PossessionUpdate(entered, false, null);
    }

    // The bird is let go (mode 3), or it is gone (0x0049B6C1, mode 11 from a landed view only).
    private PossessionUpdate EndBird(WorldState world, in PossessionInput input, ClassicCamera? ordinary, Vector3 ordinaryFocus)
    {
        bool gone = world.ObjectById(_birdId) is null;
        if (ordinary == null)
        {
            Reset();
            return new PossessionUpdate(false, true, null);
        }

        if (gone && RequestObjectDeathView(world, input.ClockMilliseconds))
        {
            return new PossessionUpdate(false, true, null);
        }

        CameraFlightState from = _flight.Active ? _flight.State : PossessionFlight.FirstPerson(_view, _preset);
        Reset();
        return new PossessionUpdate(false, true, BeginFlyOut(from, ordinary, ordinaryFocus, world, input.ClockMilliseconds));
    }
}
