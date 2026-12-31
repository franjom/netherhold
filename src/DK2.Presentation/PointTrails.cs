// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Generic;
using System.Numerics;
using DK2.Core;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>One cell of a trail's ribbon in the frame its points came in: two neighbouring points of a row and the same two of
/// the next older row, in turn round the cell, each row at its own colour.</summary>
public readonly record struct TrailCell(Vector3 A, Vector3 B, Vector3 OlderB, Vector3 OlderA, Vector3 Colour, Vector3 OlderColour);

/// <summary>The ribbons behind a creature's swing or cast (its mesh points 0-999, magenta) and behind a hastened creature (points
/// 1000-1999, cyan): the trail arm of <c>Render_MeshEffectPoints</c> (<c>0x005A3AA0</c>, 0x005A42A4-0x005A4662) and
/// <c>0x005A14E0</c>. Every run of points with consecutive ids keeps where it was over its last six drawn frames, and each
/// draws as a grid of those rows, at tint x age / 2, added to the picture. The bits are read as a clip is installed.
/// DK2 steps the rows once a drawn frame; ours step at <see cref="ClassicCameraControls.NativeFramePeriod"/> (ADR-0828, amended), the
/// newest row always where the points are now. DK2's gate on its graphics detail (above 3) is taken as passed.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/005A14E0.md")]
public sealed class PointTrails
{
    /// <summary>Rows a run keeps (0x005A4413), the first ids of its two kinds and the end of the second.</summary>
    public const int Rows = 6;
    public const uint FirstBlurPoint = 1000, PointLimit = 2000;

    /// <summary>The tints 0x005A153B and 0x005A1524 store, red, green and blue.</summary>
    public static readonly Vector3 AttackTint = new Vector3(0.5f, 0f, 0.35f), BlurTint = new Vector3(0f, 0.35f, 0.35f);

    private sealed class Run
    {
        public uint FirstId;
        public int Points, Filled;
        public bool Seen;
        public Vector3[] History = [];
    }

    private sealed class Trail
    {
        public int Revision = -1;
        public TrailMarks Marks;
        public long Frame;
        public readonly List<Run> Runs = new List<Run>();
    }

    private readonly Dictionary<CreatureId, Trail> _trails = new Dictionary<CreatureId, Trail>();
    private readonly Stack<Run> _freeRuns = new Stack<Run>();
    private readonly List<TrailCell> _cells = new List<TrailCell>();
    private long _frame, _last = long.MinValue, _carried;
    private bool _step;

    /// <summary>This frame's cells.</summary>
    public IReadOnlyList<TrailCell> Cells
    {
        get
        {
            return _cells;
        }
    }

    /// <summary>Starts a drawn frame at <paramref name="milliseconds"/> of the host's clock: at most one step of the rows.</summary>
    public void BeginFrame(long milliseconds)
    {
        _cells.Clear();
        _frame++;
        long period = (long)ClassicCameraControls.NativeFramePeriod.TotalMilliseconds;
        _carried = _last == long.MinValue ? period : _carried + Math.Max(0, milliseconds - _last);
        _last = milliseconds;
        _step = _carried >= period;
        _carried = _step ? _carried % period : _carried;
    }

    /// <summary>Whether the creature's points are wanted this frame: <paramref name="marks"/> are taken when
    /// <paramref name="revision"/>, its count of clip installs, changed. Without a mark its history is dropped (0x005A467A).</summary>
    public bool Wants(CreatureId creature, int revision, TrailMarks marks)
    {
        if (!_trails.TryGetValue(creature, out Trail? trail))
        {
            // Kept for an unmarked creature too: a mark that comes later waits for its next clip.
            _trails.Add(creature, trail = new Trail());
        }

        if (trail.Revision != revision)
        {
            trail.Revision = revision;
            trail.Marks = marks;
        }

        if (trail.Marks == TrailMarks.None)
        {
            Clear(trail);
            return false;
        }

        return true;
    }

    /// <summary>One drawn creature's tagged points below <see cref="PointLimit"/>, in file order, after <see cref="Wants"/>.
    /// A run found again by its first id keeps its own length, as DK2's does.</summary>
    public void Draw(CreatureId creature, IReadOnlyList<LightningControlPoint> points)
    {
        if (points is null)
        {
            throw new ArgumentNullException(nameof(points));
        }

        if (!_trails.TryGetValue(creature, out Trail? trail))
        {
            return;
        }

        // A creature left out of a frame starts afresh (0x005A42C3-0x005A42ED).
        if (trail.Frame != _frame - 1)
        {
            Clear(trail);
        }

        trail.Frame = _frame;
        foreach (Run run in trail.Runs)
        {
            run.Seen = false;
        }

        int index = 0;
        while (index < points.Count)
        {
            uint id = points[index].Id;
            if (id >= PointLimit)
            {
                index++;
                continue;
            }

            Run run = RunOf(trail, points, index);
            Record(run, points, index);
            index += run.Points;
            bool blur = id >= FirstBlurPoint;
            if (run.Points > 1 && (trail.Marks & (blur ? TrailMarks.SpeedBlur : TrailMarks.Attack)) != 0)
            {
                AddCells(run, blur ? BlurTint : AttackTint);
            }
        }

        for (int i = trail.Runs.Count - 1; i >= 0; i--)
        {
            if (!trail.Runs[i].Seen)
            {
                _freeRuns.Push(trail.Runs[i]);
                trail.Runs.RemoveAt(i);
            }
        }
    }

    /// <summary>A creature no longer drawn.</summary>
    public void Forget(CreatureId creature)
    {
        if (_trails.Remove(creature, out Trail? trail))
        {
            Clear(trail);
        }
    }

    private void Clear(Trail trail)
    {
        foreach (Run run in trail.Runs)
        {
            _freeRuns.Push(run);
        }

        trail.Runs.Clear();
    }

    private Run RunOf(Trail trail, IReadOnlyList<LightningControlPoint> points, int index)
    {
        uint id = points[index].Id;
        foreach (Run kept in trail.Runs)
        {
            if (kept.FirstId == id && !kept.Seen)
            {
                kept.Seen = true;
                return kept;
            }
        }

        int end = index + 1;
        while (end < points.Count && points[end].Id == points[end - 1].Id + 1)
        {
            end++;
        }

        Run run = _freeRuns.Count > 0 ? _freeRuns.Pop() : new Run();
        run.FirstId = id;
        run.Points = end - index;
        run.Filled = 0;
        run.Seen = true;
        if (run.History.Length < Rows * run.Points)
        {
            run.History = new Vector3[Rows * run.Points];
        }

        trail.Runs.Add(run);
        return run;
    }

    // Shifts the rows when the frame steps and writes the points into the newest.
    private void Record(Run run, IReadOnlyList<LightningControlPoint> points, int index)
    {
        if (_step || run.Filled == 0)
        {
            Array.Copy(run.History, 0, run.History, run.Points, (Rows - 1) * run.Points);
            run.Filled = Math.Min(run.Filled + 1, Rows);
        }

        for (int i = 0; i < run.Points; i++)
        {
            run.History[i] = points[Math.Min(index + i, points.Count - 1)].Position;
        }
    }

    private void AddCells(Run run, Vector3 tint)
    {
        for (int row = 0; row + 1 < run.Filled; row++)
        {
            Vector3 colour = tint * (0.5f * (run.Filled - row) / run.Filled);
            Vector3 older = tint * (0.5f * (run.Filled - row - 1) / run.Filled);
            int at = row * run.Points, next = at + run.Points;
            for (int i = 0; i + 1 < run.Points; i++)
            {
                _cells.Add(new TrailCell(run.History[at + i], run.History[at + i + 1], run.History[next + i + 1],
                    run.History[next + i], colour, older));
            }
        }
    }
}
