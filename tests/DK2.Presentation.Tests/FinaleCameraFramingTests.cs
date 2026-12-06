// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Presentation;

namespace DK2.Presentation.Tests;

/// <summary>The finale paths' framing (Q907, the owner's choice): aimed at the Reaper, the eye kept out of rock.</summary>
public class FinaleCameraFramingTests
{
    // Rendering coordinates: tile (x, y) spans x..x+1 and z -y-1..-y; floors stand at height 1.
    private static readonly Vector3 Feet = new Vector3(5.5f, 1f, -5.5f);

    [Fact]
    public void OnlyTheLandingAndPickupPathsAreFramed()
    {
        Assert.True(FinaleCameraFraming.Frames(100));
        Assert.True(FinaleCameraFraming.Frames(101));
        Assert.False(FinaleCameraFraming.Frames(102));
        Assert.False(FinaleCameraFraming.Frames(null));
    }

    [Fact]
    public void AClearViewKeepsTheEyeAndAimsAtTheReapersChest()
    {
        var path = new CameraPathPose(new Vector3(5.5f, 3f, -2.5f), Vector3.UnitY, Vector3.UnitZ, 1f, 8f);

        CameraPathPose framed = FinaleCameraFraming.Frame(path, Feet, (_, _) => false);

        Assert.Equal(path.Position, framed.Position);
        Vector3 aim = Feet + new Vector3(0, FinaleCameraFraming.AimHeight, 0);
        Assert.True(Vector3.Distance(Vector3.Normalize(aim - path.Position), framed.Forward) < 1e-5f);
        Assert.True(framed.Up.Y > 0);
        Assert.Equal(path.FieldOfView, framed.FieldOfView);
    }

    [Fact]
    public void AnEyeBehindAWallRisesToSeeOverItRatherThanMovingIntoTheReaper()
    {
        // Rock fills row y = 3 (z between -4 and -3); the eye stands low beyond it, at row 2, north of the Reaper at row 5.
        var path = new CameraPathPose(new Vector3(5.5f, 1.5f, -2.5f), -Vector3.UnitZ, Vector3.UnitY, 1f, 8f);
        static bool Solid(int x, int y)
        {
            return y == 3;
        }

        CameraPathPose framed = FinaleCameraFraming.Frame(path, Feet, Solid);

        Assert.True(framed.Position.Y > path.Position.Y, $"the eye stays low at height {framed.Position.Y}");
        Assert.Equal(path.Position.X, framed.Position.X);
        Assert.Equal(path.Position.Z, framed.Position.Z);
    }

    [Fact]
    public void AnEyeInsideTheReapersBodyIsPushedOutToTheNearestDistance()
    {
        Vector3 aim = Feet + new Vector3(0, FinaleCameraFraming.AimHeight, 0);
        Vector3 close = aim + new Vector3(0.3f, 0, 0);

        Vector3 placed = FinaleCameraFraming.PlaceEye(close, aim, (_, _) => false);

        Assert.True(MathF.Abs(Vector3.Distance(placed, aim) - FinaleCameraFraming.NearestEye) < 1e-4f);
    }

    [Fact]
    public void RockBelowTheWallTopOnlyBlocksAndAnEyeAboveTheWallsSeesOverThem()
    {
        var high = new Vector3(5.5f, 4f, -1.5f);
        static bool Solid(int x, int y)
        {
            return y == 3;
        }
        Vector3 aim = Feet + new Vector3(0, FinaleCameraFraming.AimHeight, 0);

        // From high above, the line crosses row 3 above the wall top, so the eye keeps its place.
        Assert.Equal(high, FinaleCameraFraming.ClearEye(high, aim, Solid));
    }
}
