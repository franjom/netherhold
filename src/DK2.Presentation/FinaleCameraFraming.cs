// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;

namespace DK2.Presentation;

/// <summary>
/// The remake's framing of the finale's Reaper paths (100, the landing, and 101, the pickup), by the owner's choice
/// (Q907, 2026-12-06): the path still moves the eye as DK2's does, but the view aims at the Reaper's body and the eye
/// never stands inside rock, against it or behind it. DK2 plays the paths as authored, so on Level 1 its pickup path
/// looks at the Reaper's horns, a wall and the ceiling for a while (the owner's recording of the original); this is a
/// deliberate improvement over the original, not a reading of it. The adapter eases the eye between frames
/// (<see cref="Ease"/>) so a changing obstruction does not make it jump.
/// </summary>
public static class FinaleCameraFraming
{
    /// <summary>The landing's path (state 230) and the pickup's (state 233), campaign-win-sequence.md §3.</summary>
    public static bool Frames(int? pathId)
    {
        return pathId is 100 or 101;
    }

    /// <summary>Where the view aims above the Reaper's feet, in tiles: about its chest.</summary>
    public const float AimHeight = 0.9f;

    /// <summary>How far below the drawn head the view aims, in tiles, when the head is known.</summary>
    public const float HeadToChest = 0.5f;

    /// <summary>The top of a wall in rendering units: a floor stands at 1 and walls run from 1 to 2 (ADR-0411).</summary>
    public const float WallTop = 2f;

    /// <summary>How far the eye keeps from any rock, sideways and above a wall's top, in tiles, so the near plane never
    /// cuts into a wall.</summary>
    public const float Clearance = 0.35f;

    /// <summary>The nearest the eye comes to the aim point, in tiles: outside the Reaper's own body and horns.</summary>
    public const float NearestEye = 1.6f;

    /// <summary>The most the eye rises to see over the walls, in tiles.</summary>
    public const float HighestRise = 4f;

    /// <summary>How fast the adapter's eye follows the framed one: the fraction left after a second is e^-Rate.</summary>
    public const float EaseRate = 6f;

    private const float Step = 0.05f, RiseStep = 0.1f;

    /// <summary>The path's pose aimed at <paramref name="subjectFeet"/> (rendering coordinates: x east, y up, z north
    /// negated) with the eye placed clear of rock (<see cref="PlaceEye"/>).</summary>
    /// <param name="solid">Whether tile (x, y) is solid rock or wall.</param>
    public static CameraPathPose Frame(in CameraPathPose path, Vector3 subjectFeet, Func<int, int, bool> solid)
    {
        ArgumentNullException.ThrowIfNull(solid);
        Vector3 aim = AimAt(subjectFeet);
        return Aim(path, PlaceEye(path.Position, aim, solid), aim);
    }

    /// <summary>The aim point above <paramref name="subjectFeet"/>.</summary>
    public static Vector3 AimAt(Vector3 subjectFeet)
    {
        return subjectFeet + new Vector3(0, AimHeight, 0);
    }

    /// <summary>The path's pose at <paramref name="eye"/>, looking at <paramref name="aim"/> with the world's up.</summary>
    public static CameraPathPose Aim(in CameraPathPose path, Vector3 eye, Vector3 aim)
    {
        Vector3 toAim = aim - eye;
        if (toAim.LengthSquared() < 1e-6f)
        {
            return path;
        }

        var forward = Vector3.Normalize(toAim);
        var right = Vector3.Cross(forward, Vector3.UnitY);
        if (right.LengthSquared() < 1e-6f)
        {
            return path with { Position = eye, Forward = forward };
        }

        var up = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(right), forward));
        return path with { Position = eye, Forward = forward, Up = up };
    }

    /// <summary>The eye <paramref name="seconds"/> after <paramref name="previous"/>, moving toward
    /// <paramref name="target"/> at <see cref="EaseRate"/>.</summary>
    public static Vector3 Ease(Vector3 previous, Vector3 target, float seconds)
    {
        float keep = MathF.Exp(-EaseRate * MathF.Max(0f, seconds));
        return target + ((previous - target) * keep);
    }

    /// <summary>Where the eye goes: the path's, pushed out to <see cref="NearestEye"/> from the aim point; when rock lies
    /// between or beside it, raised in small steps up to <see cref="HighestRise"/> until it sees over the walls and stands
    /// clear; failing that, pulled in toward the aim point to the first clear place, never nearer than
    /// <see cref="NearestEye"/>.</summary>
    public static Vector3 PlaceEye(Vector3 eye, Vector3 aim, Func<int, int, bool> solid)
    {
        ArgumentNullException.ThrowIfNull(solid);
        Vector3 outward = eye - aim;
        float length = outward.Length();
        if (length < 1e-4f)
        {
            return eye;
        }

        if (length < NearestEye)
        {
            eye = aim + (outward / length * NearestEye);
        }

        for (float rise = 0; rise <= HighestRise; rise += RiseStep)
        {
            Vector3 candidate = eye + new Vector3(0, rise, 0);
            if (StandsClear(candidate, solid) && FirstBlocked(candidate, aim, solid) is null)
            {
                return candidate;
            }
        }

        return ClearEye(eye, aim, solid);
    }

    /// <summary>The eye moved toward <paramref name="aim"/> to the first place, coming in from the eye, that stands clear
    /// with nothing solid between it and the aim point; never nearer than <see cref="NearestEye"/>.</summary>
    public static Vector3 ClearEye(Vector3 eye, Vector3 aim, Func<int, int, bool> solid)
    {
        ArgumentNullException.ThrowIfNull(solid);
        Vector3 outward = eye - aim;
        float length = outward.Length();
        if (length <= NearestEye)
        {
            return eye;
        }

        Vector3 direction = outward / length;
        for (float s = length; s > NearestEye; s -= Step)
        {
            Vector3 candidate = aim + (direction * s);
            if (StandsClear(candidate, solid) && FirstBlocked(candidate, aim, solid) is null)
            {
                return candidate;
            }
        }

        return aim + (direction * NearestEye);
    }

    /// <summary>Whether the eye keeps <see cref="Clearance"/> from rock: no solid tile reaches within that distance of it,
    /// sideways, unless the eye stands that far above the wall top.</summary>
    public static bool StandsClear(Vector3 eye, Func<int, int, bool> solid)
    {
        ArgumentNullException.ThrowIfNull(solid);
        if (eye.Y >= WallTop + Clearance)
        {
            return true;
        }

        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                float x = eye.X + (dx * Clearance), z = eye.Z + (dz * Clearance);
                if (solid((int)MathF.Floor(x), (int)MathF.Floor(-z)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>The distance from <paramref name="aim"/> of the first sample toward <paramref name="eye"/> inside a solid
    /// tile below the wall top plus <see cref="Clearance"/>, or null when the line is clear.</summary>
    private static float? FirstBlocked(Vector3 eye, Vector3 aim, Func<int, int, bool> solid)
    {
        Vector3 outward = eye - aim;
        float length = outward.Length();
        if (length < 1e-4f)
        {
            return null;
        }

        Vector3 direction = outward / length;
        for (float s = Step; s <= length; s += Step)
        {
            Vector3 sample = aim + (direction * s);
            if (sample.Y < WallTop + Clearance && solid((int)MathF.Floor(sample.X), (int)MathF.Floor(-sample.Z)))
            {
                return s;
            }
        }

        return null;
    }
}
