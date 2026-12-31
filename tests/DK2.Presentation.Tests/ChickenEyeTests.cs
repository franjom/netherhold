// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;

namespace DK2.Presentation.Tests;

/// <summary>The peck of a possessed Chicken's view (0x0044C5F0-0x0044C691).</summary>
public sealed class ChickenEyeTests
{
    [Fact]
    public void APeckNodsTheViewDownAndBackOverSixteenFrames_AndABirdStandingStillPecksAgainOrNever()
    {
        int pecking = 0;
        for (int x = 0x5000; x < 0x5400; x++)
        {
            var eye = new ChickenEye();
            eye.Start(0);
            List<int> pitches = [];
            for (int frame = 0; frame < 35; frame++)
            {
                eye.Advance(x, 0x6123, frame * 44);
                pitches.Add(eye.Pitch);
            }

            if (Pecks(x, 0x6123))
            {
                pecking++;
                int[] peck = [0x200, 0x200, 0x1E0, 0x1C0, 0x1A0, 0x180, 0x160, 0x140, 0x120, 0x100, 0x120, 0x140, 0x160, 0x180, 0x1A0, 0x1C0, 0x1E0];
                Assert.Equal([.. peck, .. peck, 0x200], pitches);
            }
            else
            {
                Assert.All(pitches, pitch => Assert.Equal(0x200, pitch));
            }
        }

        Assert.InRange(pecking, 20, 90);   // one in twenty of 1024
    }

    [Fact]
    public void TheNodRunsByTheClockAndNotByTheDrawnFrames()
    {
        int x = Enumerable.Range(0x5000, 0x400).First(x => Pecks(x, 0x6123));
        var slow = new ChickenEye();
        var fast = new ChickenEye();
        slow.Start(100);
        fast.Start(100);
        slow.Advance(x, 0x6123, 100 + 6 * 44);
        for (int clock = 100; clock <= 100 + 6 * 44; clock++)
        {
            fast.Advance(x, 0x6123, clock);
        }

        Assert.Equal(0x160, slow.Pitch);
        Assert.Equal(slow.Pitch, fast.Pitch);
    }

    private static bool Pecks(int x, int y)
    {
        uint sideways = Next((uint)y) % 0x2286, along = Next((uint)x) % 0x16F2;
        return Next(sideways ^ along) % 20 == 0;

        static uint Next(uint seed)
        {
            return BitOperations.RotateRight(unchecked(seed * 1664525 + 1013904223), 13);
        }
    }
}
