// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>Menu 42's mana subsection and menu 39's mode-3 Ally opener.
/// Native static widgets at 0x00692148 supply the row, gift and slider rectangles.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/mana.md")]
public sealed class MultiplayerManaGiftHud
{
    private sealed class LabelCell
    {
        public readonly HudText Text;
        public readonly int Width, Height;

        public LabelCell(HudText text)
        {
            Text = text;
            (Width, Height) = HudTextPixels.Measure(text);
        }
    }

    private static readonly HudRect Panel = new HudRect(280, 240, 2080, 1120);
    private static readonly HudRect Gift = new HudRect(320, 900, 256, 128);
    private static readonly HudRect Slider = new HudRect(750, 940, 800, 64);
    private const int SliderSide = 64, ThumbWidth = 16, MinimumPercent = 1, MaximumPercent = 100;
    private readonly Func<int, BitmapFont> _font;
    private readonly Func<uint, string> _text;
    private readonly Func<byte, string> _name;
    private readonly PlayerId[] _players = new PlayerId[4];
    private readonly LabelCell?[] _labels = new LabelCell?[4];
    private readonly string?[] _names = new string?[4];
    private LabelCell? _title, _amountText, _minimum, _maximum;
    private HudScreen _screen;
    private HudRect _opener;
    private HudVisibility _visibility;
    private GameMode _mode;
    private PlayerId _issuer;
    private ManaAmount _mana, _shownAmount;
    private int _count, _height;
    private float _thumbOffset;
    private float _dragThumbX;
    private int _heldArrow;
    private bool _pressPending;
    private bool _dragging;

    public MultiplayerManaGiftHud(Func<int, BitmapFont> font, Func<uint, string> text, Func<byte, string> name)
    {
        _font = font;
        _text = text;
        _name = name;
    }

    public bool Open { get; private set; }
    public PlayerId SelectedPlayer { get; private set; }
    public int Percentage { get; private set; } = MinimumPercent;

    public static IEnumerable<HudImage> Images()
    {
        return ["GUI\\Tabs\\Messages\\mt-ally-00", "GUI\\Tabs\\Messages\\mt-ally-01", "GUI\\Options\\share_mana",
            "GUI\\Scroll Bars\\h-scroll_bar_bg", "GUI\\Scroll Bars\\h-scroll_bar",
            "GUI\\Scroll Bars\\h-left_arrow", "GUI\\Scroll Bars\\h-right_arrow"];
    }

    public void Capture(GameMode mode, PlayerId issuer, ManaAmount mana, IReadOnlyList<PlayerId> activePlayers)
    {
        _mode = mode;
        _issuer = issuer;
        _mana = mana;
        _count = 0;
        for (int p = 0; p < activePlayers.Count; p++)
        {
            PlayerId player = activePlayers[p];
            if (player == issuer || player == PlayerIds.Good || player == PlayerIds.Neutral)
            {
                continue;
            }

            if (_count == _players.Length)
            {
                break;
            }

            if (_players[_count] != player)
            {
                _players[_count] = player;
                _names[_count] = _name(player.Value);
                _labels[_count] = null;
            }

            _count++;
        }

        if (mode != GameMode.Multiplayer)
        {
            Close();
        }
    }

    public void Close()
    {
        Open = false;
        _dragging = false;
        _heldArrow = 0;
    }

    public void Build(HudScreen screen, HudVisibility visibility, bool collapsed, bool blocked,
        (float X, float Y, bool LeftHeld) pointer, HudFrame frame)
    {
        _screen = screen;
        _visibility = visibility;
        _opener = new HudRect(1200, 1460 + (collapsed ? ClassicCamera.CollapsedPanelTop - ClassicCamera.ExpandedPanelTop : 0), 88, 128);
        if (_mode != GameMode.Multiplayer || !visibility.ShowNormalHud || screen.Height <= 0)
        {
            return;
        }

        if (blocked)
        {
            Close();
        }

        Quad(frame, _opener.Contains(pointer.X, pointer.Y) ? "GUI\\Tabs\\Messages\\mt-ally-01" : "GUI\\Tabs\\Messages\\mt-ally-00",
            _opener, HudColor.White);
        if (!Open)
        {
            return;
        }

        if (_height != screen.Height)
        {
            _height = screen.Height;
            _title = Label(_text(58));
            _minimum = Label("1");
            _maximum = Label("100");
            _amountText = null;
            Array.Clear(_labels);
        }

        if (!pointer.LeftHeld)
        {
            _dragging = false;
            _heldArrow = 0;
        }
        else if (_dragging && Track.Contains(pointer.X, pointer.Y))
        {
            SetFromPointer(pointer.X);
        }
        else if (_heldArrow != 0 && !_pressPending
            && (_heldArrow < 0 ? LeftArrow : RightArrow).Contains(pointer.X, pointer.Y))
        {
            Percentage = Math.Clamp(Percentage + _heldArrow, MinimumPercent, MaximumPercent);
        }

        _pressPending = false;

        // The unimplemented alliance/chat controls retain their space in the native panel.
        DrawLabel(frame, _title!, 320, 240, HudColor.White);
        for (int i = 0; i < _count; i++)
        {
            _labels[i] ??= Label(_names[i] ?? "");
            HudRect row = Row(i);
            DrawLabel(frame, _labels[i]!, row.X, row.Y, RowTint(_players[i]));
        }

        Quad(frame, "GUI\\Options\\share_mana", Gift, SelectedPlayer == default ? HudColor.Grey(100) : HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-scroll_bar_bg", Track, HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-left_arrow", LeftArrow, HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-right_arrow", RightArrow, HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-scroll_bar", Thumb, HudColor.White);
        DrawLabel(frame, _minimum!, Slider.X - _screen.Virtual(33), Slider.Y, HudColor.White);
        DrawLabel(frame, _maximum!, Slider.X + Slider.Width + _screen.Virtual(3), Slider.Y, HudColor.White);
        ManaAmount amount = MultiplayerManaGiftInput.Amount(_mana, Percentage);
        if (_amountText == null || amount != _shownAmount)
        {
            _shownAmount = amount;
            _amountText = Label(amount.Value.ToString(CultureInfo.InvariantCulture));
        }

        DrawLabel(frame, _amountText, 1040, 1008, HudColor.White);
    }

    public bool ContainsPointer(float x, float y)
    {
        return _mode == GameMode.Multiplayer && _visibility.ShowNormalHud
            && (_opener.Contains(x, y) || Open && (Panel.Contains(x, y) || _dragging));
    }

    public bool PointerDown(float x, float y, int button, out GiveManaCommand? command)
    {
        command = null;
        if (_mode != GameMode.Multiplayer || !_visibility.ShowNormalHud || !_visibility.AllowOrdinaryInput || button != 0)
        {
            return false;
        }

        _heldArrow = 0;
        _dragging = false;
        _pressPending = false;

        if (_opener.Contains(x, y))
        {
            Open = !Open;
            return true;
        }

        if (Open && new HudRect(_opener.X - _opener.Width, _opener.Y, _opener.Width, _opener.Height).Contains(x, y))
        {
            Close();
            return false;
        }

        if (!Open || !Panel.Contains(x, y))
        {
            return false;
        }

        for (int i = 0; i < _count; i++)
        {
            if (Row(i).Contains(x, y))
            {
                SelectedPlayer = _players[i];
                return true;
            }
        }

        if (Gift.Contains(x, y))
        {
            command = MultiplayerManaGiftInput.Press(_mode, _issuer, SelectedPlayer, _mana, Percentage);
        }
        else if (LeftArrow.Contains(x, y))
        {
            Percentage = Math.Max(MinimumPercent, Percentage - 1);
            _heldArrow = -1;
            _pressPending = true;
        }
        else if (RightArrow.Contains(x, y))
        {
            Percentage = Math.Min(MaximumPercent, Percentage + 1);
            _heldArrow = 1;
            _pressPending = true;
        }
        else if (Slider.Contains(x, y))
        {
            if (Thumb.Contains(x, y))
            {
                _thumbOffset = x - Thumb.X;
                _dragThumbX = Thumb.X;
                _dragging = true;
                SetFromPointer(x);
            }
            else
            {
                Percentage = Math.Clamp(Percentage + (x < Thumb.X ? -1 : 1), MinimumPercent, MaximumPercent);
            }
        }

        return true;
    }

    private static HudRect Row(int index)
    {
        return new HudRect(320, 360 + index * 100, 600, 80);
    }

    private HudColor RowTint(PlayerId player)
    {
        (byte red, byte green, byte blue) = ClassicKeeperPalette.Colour(player);
        if (player == SelectedPlayer)
        {
            return new HudColor((byte)Math.Min(255, red + 128), (byte)Math.Min(255, green + 128), (byte)Math.Min(255, blue + 128));
        }

        return new HudColor(red, green, blue);
    }

    private HudRect LeftArrow
    {
        get { return new HudRect(Slider.X, Slider.Y, SliderSide, SliderSide); }
    }

    private HudRect RightArrow
    {
        get { return new HudRect(Slider.X + Slider.Width - SliderSide, Slider.Y, SliderSide, SliderSide); }
    }

    private static HudRect Track
    {
        get { return new HudRect(Slider.X + SliderSide, Slider.Y, Slider.Width - 2 * SliderSide, SliderSide); }
    }

    private HudRect Thumb
    {
        get { return new HudRect(_dragging ? _dragThumbX : Track.X + (Percentage - MinimumPercent) * (Track.Width - ThumbWidth) / (MaximumPercent - MinimumPercent), Slider.Y, ThumbWidth, SliderSide); }
    }

    private void SetFromPointer(float x)
    {
        _dragThumbX = Math.Clamp(x - _thumbOffset, Track.X, Track.X + Track.Width - ThumbWidth);
        Percentage = Math.Clamp(MinimumPercent + (int)((x - Track.X) * (MaximumPercent - MinimumPercent + 1)
            / Track.Width), MinimumPercent, MaximumPercent);
    }

    private LabelCell Label(string text)
    {
        return new LabelCell(new HudText(_font(_screen.Height), text, 0));
    }

    private void DrawLabel(HudFrame frame, LabelCell cell, float x, float y, HudColor tint)
    {
        Quad(frame, HudImage.Of(cell.Text), new HudRect(x, y, _screen.Virtual(cell.Width), _screen.Virtual(cell.Height)), tint);
    }

    private static void Quad(HudFrame frame, HudImage image, HudRect rect, HudColor tint)
    {
        frame.Add(new HudDraw(HudDrawKind.Quad, image, rect, tint));
    }
}
