// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation;

/// <summary>One gift row of menu 42: its button and the percentage slider beside it. The mana row (widgets
/// <c>0x00692828</c> on) and the gold row (<c>0x00692918</c> on) are the same three widgets, 160 units apart.</summary>
internal sealed class MultiplayerGiftControl
{
    private const int SliderSide = 64, ThumbWidth = 16, MinimumPercent = 1, MaximumPercent = 100;
    private readonly HudRect _slider;
    private float _thumbOffset;
    private float _dragThumbX;
    private int _heldArrow;
    private bool _pressPending;

    public MultiplayerGiftControl(HudImage image, int top)
    {
        Image = image;
        Button = new HudRect(320, top, 256, 128);
        _slider = new HudRect(750, top + 40, 800, SliderSide);
        AmountPosition = (1040, top + 108);
    }

    public HudImage Image { get; }
    public HudRect Button { get; }
    public (float X, float Y) AmountPosition { get; }
    public int Percentage { get; private set; } = MinimumPercent;
    public bool Dragging { get; private set; }

    public HudRect LeftArrow
    {
        get { return new HudRect(_slider.X, _slider.Y, SliderSide, SliderSide); }
    }

    public HudRect RightArrow
    {
        get { return new HudRect(_slider.X + _slider.Width - SliderSide, _slider.Y, SliderSide, SliderSide); }
    }

    public HudRect Track
    {
        get { return new HudRect(_slider.X + SliderSide, _slider.Y, _slider.Width - 2 * SliderSide, SliderSide); }
    }

    public HudRect Thumb
    {
        get { return new HudRect(Dragging ? _dragThumbX : Track.X + (Percentage - MinimumPercent) * (Track.Width - ThumbWidth) / (MaximumPercent - MinimumPercent), _slider.Y, ThumbWidth, SliderSide); }
    }

    public HudRect Slider
    {
        get { return _slider; }
    }

    public void Release()
    {
        Dragging = false;
        _heldArrow = 0;
        _pressPending = false;
    }

    /// <summary>Follows the pointer for one frame while a press is held on the slider.</summary>
    public void Hold((float X, float Y, bool LeftHeld) pointer)
    {
        if (!pointer.LeftHeld)
        {
            Dragging = false;
            _heldArrow = 0;
        }
        else if (Dragging && Track.Contains(pointer.X, pointer.Y))
        {
            SetFromPointer(pointer.X);
        }
        else if (_heldArrow != 0 && !_pressPending
            && (_heldArrow < 0 ? LeftArrow : RightArrow).Contains(pointer.X, pointer.Y))
        {
            Step(_heldArrow);
        }

        _pressPending = false;
    }

    public void PressSlider(float x, float y)
    {
        if (LeftArrow.Contains(x, y) || RightArrow.Contains(x, y))
        {
            _heldArrow = LeftArrow.Contains(x, y) ? -1 : 1;
            _pressPending = true;
            Step(_heldArrow);
        }
        else if (Thumb.Contains(x, y))
        {
            _thumbOffset = x - Thumb.X;
            _dragThumbX = Thumb.X;
            Dragging = true;
            SetFromPointer(x);
        }
        else if (_slider.Contains(x, y))
        {
            Step(x < Thumb.X ? -1 : 1);
        }
    }

    private void Step(int by)
    {
        Percentage = Math.Clamp(Percentage + by, MinimumPercent, MaximumPercent);
    }

    private void SetFromPointer(float x)
    {
        _dragThumbX = Math.Clamp(x - _thumbOffset, Track.X, Track.X + Track.Width - ThumbWidth);
        Percentage = Math.Clamp(MinimumPercent + (int)((x - Track.X) * (MaximumPercent - MinimumPercent + 1)
            / Track.Width), MinimumPercent, MaximumPercent);
    }
}
