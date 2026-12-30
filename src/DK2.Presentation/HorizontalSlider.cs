// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Presentation;

/// <summary>The part of a horizontal slider at a point: the codes 0x005501F0 stores in widget byte <c>+0xAE</c>.</summary>
public enum SliderPart : byte { None = 0, Left = 6, Right = 7, Thumb = 8, Bar = 9 }

/// <summary>DK2's horizontal slider widget (type 3, vtable <c>0x0066EE0C</c>), whole virtual units on the 2560 x 1920 screen: arrow squares inside
/// both ends, the bar between them and a thumb on it. Used by the in-game and the front-end Options pages.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00529510.md")]
public sealed class HorizontalSlider
{
    /// <summary>The thumb's length when the widget record's <c>+0x48</c> is 0x40, and the least computed one (<c>0x0052A1F0</c>).</summary>
    public const int FixedThumb = 64, MinimumThumb = 16;

    private readonly int _x, _y, _width, _side, _minimum, _maximum;
    private readonly int _thumbWidth;
    private SliderPart _held;
    private int _grab, _left;
    private float _pressX;
    private double _nextStep = double.NaN;

    public HorizontalSlider(FrontEndRect rect, int minimum, int maximum, bool fixedThumb)
    {
        if (maximum < minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

        _x = (int)MathF.Round(rect.X);
        _y = (int)MathF.Round(rect.Y);
        _width = (int)MathF.Round(rect.Width);
        _side = (int)MathF.Round(rect.Height);
        _minimum = minimum;
        _maximum = maximum;
        _thumbWidth = fixedThumb ? FixedThumb : Math.Max(MinimumThumb, BarWidth / (maximum - minimum + 1));
        Value = minimum;
        PlaceThumb();
    }

    public int Value { get; private set; }

    /// <summary>A press is held on the slider, wherever the pointer is.</summary>
    public bool Holding
    {
        get
        {
            return _held != SliderPart.None;
        }
    }

    public FrontEndRect Left
    {
        get
        {
            return new FrontEndRect(_x, _y, _side, _side);
        }
    }

    public FrontEndRect Right
    {
        get
        {
            return new FrontEndRect(_x + _width - _side, _y, _side, _side);
        }
    }

    public FrontEndRect Bar
    {
        get
        {
            return new FrontEndRect(_x + _side, _y, BarWidth, _side);
        }
    }

    /// <summary><c>0x005299E0</c>: at the value's share of the bar less the thumb; while it is dragged, under the pointer (<c>0x005298E0</c>).</summary>
    public FrontEndRect Thumb
    {
        get
        {
            return new FrontEndRect(_left, _y, _thumbWidth, _side);
        }
    }

    private int BarWidth
    {
        get
        {
            return _width - 2 * _side;
        }
    }

    /// <summary>Takes the setting's value; a held slider keeps its own.</summary>
    public void Show(int value)
    {
        if (!Holding)
        {
            Value = Math.Clamp(value, _minimum, _maximum);
            PlaceThumb();
        }
    }

    public SliderPart HitTest(float x, float y)
    {
        return x < _x || x >= _x + _width || y < _y || y >= _y + _side ? SliderPart.None
            : x < _x + _side ? SliderPart.Left
            : x >= _x + _width - _side ? SliderPart.Right
            : x >= _left && x < _left + _thumbWidth ? SliderPart.Thumb : SliderPart.Bar;
    }

    /// <summary>A press (<c>0x00529510</c>): an arrow steps by one, the bar steps once towards the pointer, the thumb is grabbed and takes the
    /// pointer's value at once. Returns the sound's part: 0 the thumb, 1 the left arrow or the bar left of the thumb, 2 the rest; null outside.</summary>
    public GuiSoundPart? Press(float x, float y)
    {
        SliderPart part = HitTest(x, y);
        if (part == SliderPart.None)
        {
            return null;
        }

        _pressX = x;
        if (part == SliderPart.Thumb)
        {
            _grab = (int)x - _left;
            _held = part;
            Drag(x, y);
            return GuiSoundPart.Thumb;
        }

        bool left = part == SliderPart.Left || part == SliderPart.Bar && x < _left;
        _held = part;
        _nextStep = double.NaN;
        Step(left ? -1 : 1);
        return left ? GuiSoundPart.Left : GuiSoundPart.Right;
    }

    /// <summary>One update of a held slider. A grabbed thumb follows the pointer only while the pointer is on the bar (<c>0x0052979C</c>-<c>0x005297CA</c>);
    /// the value is <c>min + (x - bar) * (max - min + 1) / bar width</c>, whole units (<c>0x00529970</c>). A bar press whose step brought the thumb
    /// under the press's point follows too, by the offset of the last grab, as long as the thumb covers that point (<c>0x0052974F</c>).</summary>
    public void Drag(float x, float y)
    {
        int bar = _x + _side;
        bool follows = _held == SliderPart.Thumb || _held == SliderPart.Bar && _pressX >= _left && _pressX < _left + _thumbWidth;
        if (!follows || x < bar || x >= bar + BarWidth || y < _y || y >= _y + _side)
        {
            return;
        }

        _left = Math.Clamp((int)x - _grab, bar, bar + BarWidth - _thumbWidth);
        Value = _minimum + ((int)x - bar) * (_maximum - _minimum + 1) / BarWidth;
    }

    /// <summary>Steps a held arrow at <paramref name="now"/> seconds. DK2 tests the press's point, which movement does not change (only button
    /// events reach <c>0x0052C0A0</c>), so it goes on wherever the pointer is. DK2 steps once a GUI update; ours every
    /// <see cref="FrontEndScrollBar.HeldStepSeconds"/>, the owner's speed for the lists' arrows. True when it stepped.</summary>
    public bool Repeat(double now)
    {
        if (_held is not (SliderPart.Left or SliderPart.Right))
        {
            return false;
        }

        if (double.IsNaN(_nextStep))
        {
            _nextStep = now + FrontEndScrollBar.HeldStepSeconds;
            return false;
        }

        if (now < _nextStep)
        {
            return false;
        }

        _nextStep = now + FrontEndScrollBar.HeldStepSeconds;
        Step(_held == SliderPart.Left ? -1 : 1);
        return true;
    }

    /// <summary>Ends the press; the thumb goes to its value's place. True when the thumb was held, which has a release sound (<c>0x005298C1</c>).</summary>
    public bool Release()
    {
        bool thumb = _held == SliderPart.Thumb;
        _held = SliderPart.None;
        PlaceThumb();
        return thumb;
    }

    private void PlaceThumb()
    {
        _left = _x + _side + (_maximum == _minimum ? 0 : (Value - _minimum) * (BarWidth - _thumbWidth) / (_maximum - _minimum));
    }

    private void Step(int by)
    {
        Value = Math.Clamp(Value + by, _minimum, _maximum);
        PlaceThumb();
    }
}
