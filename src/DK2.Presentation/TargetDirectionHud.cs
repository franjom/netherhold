// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Simulation.Steering;

namespace DK2.Presentation;

/// <summary>A marked target off the screen: where its icon sits, how far the arrow is turned from up, clockwise, and the
/// tile a press glides to.</summary>
public readonly record struct TargetDirection(HudRect Rect, Dk2Angle Turn, TilePos Tile);

/// <summary>The icons at the screen's edge that point to marked targets (<see cref="MarkedTargets"/>): the queue
/// (<c>0x0041F600</c>), its placement (<c>0x0041FEB0</c>), the draw (<c>0x0041FB40</c>), the hover (<c>0x0041FDF0</c>) and the
/// press (<c>0x0041FCF0</c>). A line from the screen's middle to the target's place on the screen is cut with a
/// border inset from the edges and round the minimap; a target inside it has no icon.</summary>
/// <remarks>DK2 writes the middle as (320, 240) pixels and half the icon as 21, right at 640 x 480 only; ours is the
/// 640 x 480 picture at any size, by the owner's decision (Q2464).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0041F600.md")]
public sealed class TargetDirectionHud
{
    private const string ArrowArt = "GUI\\Nav\\Arrow", ObjectiveArt = "GUI\\Nav\\Objective";
    private const float Size = 0xA8, HitFrom = 0x20, HitTo = 0x80;
    /// <summary>The nearest depth, in tiles, a point is projected at: one behind the camera lands far off the
    /// screen on its own side (<c>0x0059C239</c>).</summary>
    private const float NearestDepth = .1f;

    private readonly List<TargetDirection> _shown = [];
    private bool _allowInput;

    /// <summary>The target's tile under a right press (event 0xF1).</summary>
    public event Action<TilePos>? Glide;

    public IReadOnlyList<TargetDirection> Shown
    {
        get
        {
            return _shown;
        }
    }

    /// <summary>Every image the icons draw, for preloading.</summary>
    public static IEnumerable<HudImage> Images()
    {
        yield return ArrowArt;
        yield return ObjectiveArt;
    }

    /// <summary>Places and draws the icons, arrow under symbol (layers 8 and 7); none while the normal HUD is hidden.</summary>
    /// <param name="layout">The bottom-docked HUD's layout; the border reaches the window's top at any HUD scale.</param>
    /// <param name="targets">The points of <see cref="MarkedTargets.Capture"/>.</param>
    /// <param name="focus">The camera's focus, from which the arrow's bearing is taken.</param>
    public void Build(HudScaleLayout layout, HudVisibility visibility, bool collapsed, IReadOnlyList<FpPosition3> targets,
        FpPosition3 focus, in MinimapCameraView view, HudFrame frame)
    {
        _shown.Clear();
        _allowInput = visibility.AllowOrdinaryInput;
        if (!visibility.ShowNormalHud || layout.Height <= 0)
        {
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            FpPosition3 target = targets[i];
            if (!TryPlace(layout, collapsed, target, view, out Vector2 centre))
            {
                continue;
            }

            int bearing = Bearing.Of(target.X.Raw - focus.X.Raw, target.Y.Raw - focus.Y.Raw);
            var shown = new TargetDirection(new HudRect(centre.X - Size / 2, centre.Y - Size / 2, Size, Size),
                new Dk2Angle((ushort)((bearing - view.Heading.Value) & Bearing.Mask)),
                new TilePos(target.X.Raw >> 12, target.Y.Raw >> 12));
            _shown.Add(shown);
            AddTurned(frame, shown);
            frame.Add(new HudDraw(HudDrawKind.Quad, ObjectiveArt, shown.Rect, HudColor.White));
        }
    }

    /// <summary>Whether the point, in virtual units, is on an icon that takes input: over the HUD, not the world.</summary>
    public bool ContainsPointer(float x, float y)
    {
        return _allowInput && At(x, y) >= 0;
    }

    /// <summary>A press; true when an icon took it. Only the right button moves the camera.</summary>
    /// <param name="mouse">0 left, 1 right, 2 middle.</param>
    public bool PointerDown(float x, float y, int mouse)
    {
        int icon = _allowInput ? At(x, y) : -1;
        if (icon < 0)
        {
            return false;
        }

        if (mouse == 1)
        {
            Glide?.Invoke(_shown[icon].Tile);
        }

        return true;
    }

    private int At(float x, float y)
    {
        for (int i = 0; i < _shown.Count; i++)
        {
            HudRect rect = _shown[i].Rect;
            if (new HudRect(rect.X + HitFrom, rect.Y + HitFrom, HitTo - HitFrom, HitTo - HitFrom).Contains(x, y))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool TryPlace(HudScaleLayout layout, bool collapsed, FpPosition3 target, in MinimapCameraView view, out Vector2 centre)
    {
        HudScreen screen = layout.Screen;
        float width = screen.VirtualWidth, top = 1920 - 1920 / layout.Factor;
        // The queue replaces the target's own height with one tile (0x0041F73E, 0x0041F83B).
        Vector2 point = Project(view, new Vector3(target.X.Raw / (float)Fp32.One, 1, -target.Y.Raw / (float)Fp32.One));
        var end = new Vector2(point.X * width, top + point.Y * (1920 - top));

        // 0x0041F480: clockwise from the top left, the two lower-left corners keeping clear of the minimap.
        float bottom = (collapsed ? ClassicCamera.CollapsedPanelTop : ClassicCamera.ExpandedPanelTop) - 0x40;
        var middle = new Vector2(width / 2, (top + 1920) / 2);
        if (middle.Y >= bottom)
        {
            // Ours: an enlarged HUD on a very wide window covers the screen's middle, which DK2's never does.
            middle.Y = (top + 0xE0 + bottom) / 2;
        }

        ReadOnlySpan<Vector2> border =
        [
            new Vector2(0x40, top + 0xE0), new Vector2(screen.FromRight(0x9C0), top + 0xE0), new Vector2(screen.FromRight(0x9C0), bottom),
            new Vector2(0x248, bottom), new Vector2(0x220, 0x578), new Vector2(0x40, 0x550), new Vector2(0x40, top + 0xE0),
        ];
        for (int i = 0; i + 1 < border.Length; i++)
        {
            if (TryCross(border[i], border[i + 1], end, middle, out centre))
            {
                return true;
            }
        }

        centre = default;
        return false;
    }

    /// <summary>The point where two segments cross (<c>0x0041F920</c>): each one's ends lie on different sides of the other.</summary>
    private static bool TryCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 at)
    {
        at = default;
        double fromC = Side(a, b, c), fromD = Side(a, b, d);
        if (Math.Sign(fromC) == Math.Sign(fromD) || Math.Sign(Side(c, d, a)) == Math.Sign(Side(c, d, b)))
        {
            return false;
        }

        // From the near end: the far one can lie thousands of screens away.
        at = Vector2.Lerp(d, c, (float)(fromD / (fromD - fromC)));
        return true;
    }

    private static double Side(Vector2 a, Vector2 b, Vector2 point)
    {
        return ((double)b.X - a.X) * ((double)point.Y - a.Y) - ((double)b.Y - a.Y) * ((double)point.X - a.X);
    }

    /// <summary>A point's place in the view, 0 to 1 from the top left (<c>0x0059C1D0</c>), off that range when out of sight.</summary>
    private static Vector2 Project(in MinimapCameraView view, Vector3 point)
    {
        var forward = Vector3.Normalize(view.Forward);
        var right = Vector3.Normalize(Vector3.Cross(view.Up, forward));
        var up = Vector3.Cross(forward, right);
        Vector3 offset = point - view.Position;
        float reach = Math.Max(Vector3.Dot(offset, forward), NearestDepth) * MathF.Tan(view.VerticalFieldOfView * (MathF.PI / 360f));
        return new Vector2((Vector3.Dot(offset, right) / (reach * view.Aspect) + 1) / 2,
            (1 - Vector3.Dot(offset, up) / reach - view.ProjectionCentreShift) / 2);
    }

    private static void AddTurned(HudFrame frame, in TargetDirection shown)
    {
        (float sin, float cos) = MathF.SinCos(shown.Turn.Value * (MathF.PI / Bearing.HalfTurn));
        HudRect rect = shown.Rect;
        HudVertex topLeft = Corner(0, 0), topRight = Corner(1, 0), bottomRight = Corner(1, 1), bottomLeft = Corner(0, 1);
        frame.AddTriangles(ArrowArt, [topLeft, topRight, bottomRight, topLeft, bottomRight, bottomLeft], HudColor.White);

        HudVertex Corner(float u, float v)
        {
            float x = (u - .5f) * rect.Width, y = (v - .5f) * rect.Height;
            return new HudVertex(rect.X + rect.Width / 2 + cos * x - sin * y, rect.Y + rect.Height / 2 + sin * x + cos * y, u, v);
        }
    }
}
