// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;

namespace DK2.Presentation;

/// <summary>The last level's rewards as a campaign level opens (interface <c>+0x4CDE</c>, started on turn 2 at <c>0x0050A4A2</c>):
/// one at a time (<c>0x0042BC70</c>) the item's tablet shrinks from the middle of the screen into its panel tab while the
/// Mentor names it. It waits while the HUD is hidden, a letterbox is up, a camera path plays or the game is paused
/// (<c>0x0042C3B4</c>-<c>0x0042C42D</c>, <c>0x0044D620</c>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/campaign-win-sequence.md")]
public sealed class StartRewards
{
    /// <summary>The turn the rewards start on.</summary>
    public const int StartTurn = 2;

    private const double FrameMilliseconds = 1000 / WinScreen.TabletFramesPerSecond;
    private readonly byte[] _rewards;
    private readonly Vector3[] _points;
    private readonly Random _random;
    private int _step;
    private bool _placed;
    private double _nextFrame;

    /// <param name="rewards"><see cref="RewardsOf"/>.</param>
    /// <param name="points">The Tablet mesh's control points, where its sparkles start.</param>
    public StartRewards(byte[] rewards, Vector3[]? points = null, Random? random = null)
    {
        _rewards = rewards ?? throw new ArgumentNullException(nameof(rewards));
        _points = points ?? [];
        _random = random ?? new Random();
        Tablet.ReserveSparkles(_points.Length);
    }

    /// <summary>A line to queue, by its Speech.str id.</summary>
    public event Action<uint>? SpeechRequested;

    /// <summary>The item on its way, or null.</summary>
    public RewardItem? Current { get; private set; }

    public RewardTablet Tablet { get; } = new RewardTablet(endScale: 0, holdMilliseconds: 0);

    /// <summary>World <c>+0x9B80</c>..<c>+0x9B84</c>: the level's PreviousRewards, then byte 25605.</summary>
    public static byte[] RewardsOf(LevelDef level)
    {
        byte[] bytes = new byte[5];
        level.PreviousRewards.Span[..Math.Min(4, level.PreviousRewards.Length)].CopyTo(bytes);
        if (level.Unknown_6403.Length > 2)
        {
            bytes[4] = level.Unknown_6403.Span[2];
        }

        return bytes;
    }

    /// <summary>The tab an item flies to (the table at <c>0x0068EB70</c>). In DK2 a talisman (30, 49 to 51) goes to another panel
    /// and an item the table gives no tab (31, 38, 46) to the panel's first (<c>0x00426D04</c>); no shipped level opens with either.</summary>
    public static BottomPanelCategory TabOf(byte item)
    {
        return item switch
        {
            5 or 6 or 8 or 12 or 18 or 19 or 21 or 24 or 27 or 29 or 39 or 41 or 42 or 43 or 48 => BottomPanelCategory.Rooms,
            7 or 9 or 10 or 11 or 13 or 16 or 22 or 23 or 25 or 28 or 30 or 34 or 37 or 40 or 45 => BottomPanelCategory.Spells,
            _ => BottomPanelCategory.Workshop,
        };
    }

    public void Start()
    {
        _step = 0;
        Show();
    }

    /// <summary>Ends it: the win screen takes the tablet over.</summary>
    public void Close()
    {
        Current = null;
    }

    /// <summary>One drawn frame.</summary>
    /// <param name="shown">Whether the HUD shows with no letterbox, camera path or pause.</param>
    /// <param name="linePlaying">Whether the item's line still plays or waits.</param>
    /// <param name="tabCentre">A tab's middle in screen pixels.</param>
    /// <returns>Whether the tablet is to be drawn.</returns>
    public bool Update(double now, bool shown, bool linePlaying, HudScreen screen, Func<BottomPanelCategory, Vector2> tabCentre)
    {
        if (tabCentre is null)
        {
            throw new ArgumentNullException(nameof(tabCentre));
        }

        if (Current is not RewardItem item || !shown || screen.Height <= 0)
        {
            return false;
        }

        if (!_placed)
        {
            _placed = true;
            float unit = screen.Height / TabletDrawList.ReferenceHeight;
            Vector2 target = tabCentre(TabOf(item.Id)) / unit;
            Tablet.Start(RewardTablet.CentreX * screen.Width / unit, RewardTablet.CentreY * screen.Height / unit,
                RewardTablet.FinalScale, target.X, target.Y, startsAt: 0);
            _nextFrame = now;
            if (item.SpeechTextId != 0)
            {
                SpeechRequested?.Invoke(item.SpeechTextId);
            }
        }

        // The win screen's stand-in for DK2's frame rate, with its limit on the frames made up.
        if (now - _nextFrame > 4 * FrameMilliseconds)
        {
            _nextFrame = now;
        }

        for (; now >= _nextFrame; _nextFrame += FrameMilliseconds)
        {
            Tablet.DrawFrame(now, _points, _random);
        }

        if (Tablet.Done && !linePlaying)
        {
            _step++;
            Show();
        }

        return Current != null;
    }

    private void Show()
    {
        byte id = _step < _rewards.Length ? _rewards[_step] : (byte)0;
        Current = id == 0 || id >= WinScreen.Items.Count ? null : WinScreen.Items[id];
        _placed = false;
    }
}
