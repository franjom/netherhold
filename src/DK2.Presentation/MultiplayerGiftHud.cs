// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>Menu 42's mana and gold gifts and menu 39's mode-3 Ally opener.
/// Native static widgets at 0x00692148 supply the row, gift and slider rectangles.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/mana.md")]
public sealed class MultiplayerGiftHud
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
    private readonly MultiplayerGiftControl _manaGift = new MultiplayerGiftControl("GUI\\Options\\share_mana", 900);
    private readonly MultiplayerGiftControl _goldGift = new MultiplayerGiftControl("GUI\\Options\\share_gold", 1060);
    private readonly Func<int, BitmapFont> _font;
    private readonly Func<uint, string> _text;
    private readonly Func<byte, string> _name;
    private readonly PlayerId[] _players = new PlayerId[4];
    private readonly LabelCell?[] _labels = new LabelCell?[4];
    private readonly string?[] _names = new string?[4];
    private LabelCell? _title, _manaText, _goldText, _minimum, _maximum;
    private HudScreen _screen;
    private HudRect _opener;
    private HudVisibility _visibility;
    private GameMode _mode;
    private PlayerId _issuer;
    private ManaAmount _mana;
    private GoldAmount _gold;
    private int _shownMana, _shownGold;
    private int _count, _height;

    public MultiplayerGiftHud(Func<int, BitmapFont> font, Func<uint, string> text, Func<byte, string> name)
    {
        _font = font;
        _text = text;
        _name = name;
    }

    public bool Open { get; private set; }
    public PlayerId SelectedPlayer { get; private set; }

    public int ManaPercentage
    {
        get { return _manaGift.Percentage; }
    }

    public int GoldPercentage
    {
        get { return _goldGift.Percentage; }
    }

    public static IEnumerable<HudImage> Images()
    {
        return ["GUI\\Tabs\\Messages\\mt-ally-00", "GUI\\Tabs\\Messages\\mt-ally-01", "GUI\\Options\\share_mana", "GUI\\Options\\share_gold",
            "GUI\\Scroll Bars\\h-scroll_bar_bg", "GUI\\Scroll Bars\\h-scroll_bar",
            "GUI\\Scroll Bars\\h-left_arrow", "GUI\\Scroll Bars\\h-right_arrow"];
    }

    public void Capture(GameMode mode, PlayerId issuer, ManaAmount mana, GoldAmount gold, IReadOnlyList<PlayerId> activePlayers)
    {
        _mode = mode;
        _issuer = issuer;
        _mana = mana;
        _gold = gold;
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
        _manaGift.Release();
        _goldGift.Release();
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
            _manaText = _goldText = null;
            Array.Clear(_labels);
        }

        _manaGift.Hold(pointer);
        _goldGift.Hold(pointer);

        // The unimplemented alliance/chat controls retain their space in the native panel.
        DrawLabel(frame, _title!, 320, 240, HudColor.White);
        for (int i = 0; i < _count; i++)
        {
            _labels[i] ??= Label(_names[i] ?? "");
            HudRect row = Row(i);
            DrawLabel(frame, _labels[i]!, row.X, row.Y, RowTint(_players[i]));
        }

        DrawGift(frame, _manaGift, MultiplayerGiftInput.Amount(_mana, _manaGift.Percentage).Value, ref _shownMana, ref _manaText);
        DrawGift(frame, _goldGift, MultiplayerGiftInput.Amount(_gold, _goldGift.Percentage).Value, ref _shownGold, ref _goldText);
    }

    private void DrawGift(HudFrame frame, MultiplayerGiftControl gift, int amount, ref int shown, ref LabelCell? text)
    {
        Quad(frame, gift.Image, gift.Button, SelectedPlayer == default ? HudColor.Grey(100) : HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-scroll_bar_bg", gift.Track, HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-left_arrow", gift.LeftArrow, HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-right_arrow", gift.RightArrow, HudColor.White);
        Quad(frame, "GUI\\Scroll Bars\\h-scroll_bar", gift.Thumb, HudColor.White);
        DrawLabel(frame, _minimum!, gift.Slider.X - _screen.Virtual(33), gift.Slider.Y, HudColor.White);
        DrawLabel(frame, _maximum!, gift.Slider.X + gift.Slider.Width + _screen.Virtual(3), gift.Slider.Y, HudColor.White);
        if (text == null || amount != shown)
        {
            shown = amount;
            text = Label(amount.ToString(CultureInfo.InvariantCulture));
        }

        DrawLabel(frame, text, gift.AmountPosition.X, gift.AmountPosition.Y, HudColor.White);
    }

    public bool ContainsPointer(float x, float y)
    {
        return _mode == GameMode.Multiplayer && _visibility.ShowNormalHud
            && (_opener.Contains(x, y) || Open && (Panel.Contains(x, y) || _manaGift.Dragging || _goldGift.Dragging));
    }

    public bool PointerDown(float x, float y, int button, out PlayerCommand? command)
    {
        command = null;
        if (_mode != GameMode.Multiplayer || !_visibility.ShowNormalHud || !_visibility.AllowOrdinaryInput || button != 0)
        {
            return false;
        }

        _manaGift.Release();
        _goldGift.Release();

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

        if (_manaGift.Button.Contains(x, y))
        {
            command = MultiplayerGiftInput.Press(_mode, _issuer, SelectedPlayer, _mana, _manaGift.Percentage);
        }
        else if (_goldGift.Button.Contains(x, y))
        {
            command = MultiplayerGiftInput.Press(_mode, _issuer, SelectedPlayer, _gold, _goldGift.Percentage);
        }
        else
        {
            _manaGift.PressSlider(x, y);
            _goldGift.PressSlider(x, y);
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
