// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;

namespace DK2.Presentation;

public readonly record struct LightningControlPoint(uint Id, Vector3 Position)
{
    /// <summary>A point in the renderer's world frame (Y up) as DK2's world point, (x, −z, y).</summary>
    public static LightningControlPoint FromRenderWorld(uint id, Vector3 render)
    {
        return new LightningControlPoint(id, new Vector3(render.X, -render.Z, render.Y));
    }
}
public readonly record struct LightningSegment(Vector3 Start, Vector3 End);

public sealed class LightningCracklePairs
{
    private readonly IRandomAlgorithm _random;

    public LightningCracklePairs(IRandomAlgorithm random)
    {
        _random = random;
    }

    private readonly List<LightningControlPoint> _points = new List<LightningControlPoint>();

    public void ChooseInto(IReadOnlyList<LightningControlPoint> controlPoints, List<LightningSegment> output)
    {
        output.Clear();
        _points.Clear();
        for (int i = 0; i < controlPoints.Count; i++)
        {
            if (controlPoints[i].Id < 2000)
            {
                _points.Add(controlPoints[i]);
            }
        }

        ScanInto(output);
    }

    /// <summary>The mesh-point pass of a thing whose <c>+0x92</c> bit 0 is set (<c>0x005A406D</c>): each run of consecutive
    /// points with an id in [<paramref name="first"/>, <paramref name="end"/>) is scanned <paramref name="passes"/> times,
    /// each scan the pair scan of <see cref="ChooseInto"/> over that run, so three scans draw three times the bolts.</summary>
    public void ChooseRunsInto(IReadOnlyList<LightningControlPoint> controlPoints, uint first, uint end, int passes,
        List<LightningSegment> output)
    {
        output.Clear();
        int at = 0;
        while (at < controlPoints.Count)
        {
            if (controlPoints[at].Id < first || controlPoints[at].Id >= end)
            {
                at++;
                continue;
            }

            _points.Clear();
            while (at < controlPoints.Count && controlPoints[at].Id >= first && controlPoints[at].Id < end)
            {
                _points.Add(controlPoints[at++]);
            }

            for (int pass = 0; pass < passes; pass++)
            {
                ScanInto(output);
            }
        }
    }

    private void ScanInto(List<LightningSegment> output)
    {
        for (int i = _points.Count - 1; i > 0; i--)
        {
            int previous = i;
            for (int j = i - 1; j >= 0; j--)
            {
                if (unchecked(_points[previous].Id - _points[j].Id) > 1)
                {
                    if (_random.NextInt(8 * i) == 1)
                    {
                        output.Add(new LightningSegment(_points[j].Position, _points[i].Position));
                    }
                }
                else
                {
                    previous = j;
                }
            }
        }
    }

    public IEnumerable<LightningSegment> Choose(IReadOnlyList<LightningControlPoint> controlPoints)
    {
        LightningControlPoint[] points = [.. controlPoints.Where(p => p.Id < 2000)];
        for (int i = points.Length - 1; i > 0; i--)
        {
            int previous = i;
            for (int j = i - 1; j >= 0; j--)
            {
                if (unchecked(points[previous].Id - points[j].Id) > 1)
                {
                    if (_random.NextInt(8 * i) == 1)
                    {
                        yield return new LightningSegment(points[j].Position, points[i].Position);
                    }
                }
                else
                {
                    previous = j;
                }
            }
        }
    }
}
