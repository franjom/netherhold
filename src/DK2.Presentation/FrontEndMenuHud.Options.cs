// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Settings;

namespace DK2.Presentation;

public sealed partial class FrontEndMenuHud
{
    private const string SliderThumbArt = "0-H-Scroll_Bar";
    /// <summary>A slider's three pieces (names <c>0x00550D90</c>): left arrow, right arrow, bar; then where each starts from the widget's left, in 640 x 480 units.</summary>
    private static readonly string[] SliderArt = ["1-H-Down_Arrow", "1-H-Up_Arrow", "2-H-Scroll_Bar_BG"];
    private static readonly float[] SliderArtLeft = [0, 162, 10];
    /// <summary><c>0x00536190</c>'s six pictures (names <c>0x006AD364</c>-<c>0x006AD3C4</c>) by value, then plain, pointer over, held.</summary>
    private static readonly string[] ToggleArt = ["Tick_Toggle-0", "Tick_Toggle-0-Over", "Tick_Toggle-0-Click",
        "Tick_Toggle-1", "Tick_Toggle-1-Over", "Tick_Toggle-1-Click"];
    private const ushort EnvironmentalEffectsLabel = 675, HardwareToggle = 120, HudScale = 900, SliderTextIds = 0xE000;

    private sealed class OptionSlider
    {
        public required HorizontalSlider Slider { get; init; }
        public PartGlow Glow { get; } = new PartGlow();
    }

    private readonly Dictionary<ushort, OptionSlider> _sliders = new Dictionary<ushort, OptionSlider>();
    private GameSettings? _shownOptions;
    private GameAction? _shownCapturing;
    private int _keysFirst, _shownKeysFirst;
    private FrontEndScrollBar? _keysBar;
    private bool _optionHeld;
    private ushort? _dragSlider;
    private GuiSoundSlot _grabbedSlot;

    private FrontEndWidget? WidgetById(ushort id)
    {
        foreach (FrontEndWidget widget in _widgets)
        {
            if (widget.Id.Value == id)
            {
                return widget;
            }
        }

        return null;
    }

    /// <summary>The settings pages' input: the key list's wheel, rows and bar, and a slider's grab and drag. Pressing a
    /// key to bind it is the adapter's, since the keyboard is the engine's.</summary>
    private void UpdateOptionsPointer(FrontEndPointer pointer, int wheel, double now)
    {
        OptionsPagesController? options = Model.Options;
        // Followed on every page: a button still down from the page before is no press here.
        bool press = pointer.PrimaryHeld && !_optionHeld; _optionHeld = pointer.PrimaryHeld;
        if (options == null || Model.Page != options.Page)
        {
            if (options != null && _dragSlider != null)
            {
                ReleaseSlider(options);
            }

            return;
        }

        var point = new FrontEndPoint(pointer.X, pointer.Y);
        if (Model.Page == FrontEndPage.Controls && _keysBar != null)
        {
            FrontEndRect box = LabelBox(WidgetById(150)!);
            if (box.Contains(point))
            {
                for (int i = 0; i < Math.Abs(wheel); i++)
                {
                    _keysBar.Bar.Step(-Math.Sign(wheel));
                }

                _keysFirst = _keysBar.Bar.Position;
                if (press)
                {
                    int row = _keysFirst + Math.Clamp((int)((point.Y - box.Y) / (box.Height / 5)), 0, 4);
                    options.BeginKeyCapture(KeyboardSetup.Actions[row].Action);
                }
            }
            _keysBar.Update(point, pointer.PrimaryHeld, now); _keysBar.Frame(_keysBar.HitTest(point));
            _keysFirst = _keysBar.Bar.Position;
        }
        UpdateSliders(options, point, press, pointer.PrimaryHeld, now);
    }

    /// <summary>The page's sliders (<see cref="HorizontalSlider"/>): a held one goes on until the release wherever the pointer is.</summary>
    private void UpdateSliders(OptionsPagesController options, FrontEndPoint point, bool press, bool held, double now)
    {
        if (!held)
        {
            ReleaseSlider(options);
        }

        float x = point.X * FrontEndBox.VirtualPerUnit, y = point.Y * FrontEndBox.VirtualPerUnit;
        for (int i = 0; i < _widgets.Count + _resultWidgets.Count; i++)
        {
            FrontEndWidget widget = i < _widgets.Count ? _widgets[i] : _resultWidgets[i - _widgets.Count];
            ushort id = widget.Id.Value;
            if (!IsSlider(id) || !options.Supports(id))
            {
                continue;
            }

            OptionSlider shown = SliderOf(widget, options);
            HorizontalSlider slider = shown.Slider;
            slider.Show(options.Value(id));
            if (_dragSlider == id)
            {
                slider.Drag(x, y);
                slider.Repeat(now);
                options.SetWidget(id, slider.Value);
            }
            else if (press && slider.Press(x, y) is GuiSoundPart part)
            {
                // Each part asks its table part in the widget's slot (27; Speech, 141, has 0 and is silent); only the thumb starts the test sound.
                var slot = (GuiSoundSlot)widget.SoundSlot;
                options.Sounds.AddIfAny(GuiSoundSlots.Press(slot, part));
                if (part == GuiSoundPart.Thumb)
                {
                    options.BeginSliderDrag(id);
                    _grabbedSlot = slot;
                }

                _dragSlider = id;
                options.SetWidget(id, slider.Value);
            }

            shown.Glow.Advance(slider.HitTest(x, y) switch
            {
                SliderPart.Left => 0,
                SliderPart.Right => 1,
                SliderPart.Thumb or SliderPart.Bar => 2,
                _ => -1,
            });
        }
    }

    private void ReleaseSlider(OptionsPagesController options)
    {
        if (_dragSlider is ushort id)
        {
            _sliders[id].Slider.Release();
        }

        _dragSlider = null; options.EndSliderDrag();
        // The grab's release (0x005298C1): slot 27's 0x305, which has no samples in the parchment.
        options.Sounds.AddIfAny(GuiSoundSlots.Release(_grabbedSlot));
        _grabbedSlot = GuiSoundSlot.None;
    }

    private static bool IsSlider(ushort id)
    {
        return id is 126 or 128 or 139 or 141 or 143 or 144 or 154 or 156 or 158 or HudScale;
    }

    private OptionSlider SliderOf(FrontEndWidget widget, OptionsPagesController options)
    {
        ushort id = widget.Id.Value;
        if (!_sliders.TryGetValue(id, out OptionSlider? slider))
        {
            FrontEndRect box = LabelBox(widget);
            const int unit = FrontEndBox.VirtualPerUnit;
            (int lo, int hi) = options.Range(id);
            var rect = new FrontEndRect(box.X * unit, box.Y * unit, box.Width * unit, box.Height * unit);
            slider = new OptionSlider { Slider = new HorizontalSlider(rect, lo, hi, fixedThumb: true) };
            _sliders.Add(id, slider);
        }

        return slider;
    }

    private void RebuildOptionLabels()
    {
        _shownOptions = Model.Options?.Pending; _shownKeysFirst = _keysFirst;
        _shownCapturing = Model.Options?.CapturingAction;
        if (Model.Options == null || Model.Page != Model.Options.Page)
        {
            return;
        }

        foreach (FrontEndWidget widget in _widgets)
        {
            ushort id = widget.Id.Value;
            string? text = id == 133 ? _sources.Text(new uint[] { 0, 1443, 281, 1442 }[Model.Options.Pending.SoundQuality])
                : id == 135 ? _sources.Text(Model.Options.Pending.Headphones ? 1465u : 111u)
                : id == 676 || id == 677 || id == 678 ? _sources.Text(Model.Options.Value(id) == 0 ? 110u : 109u) : null;
            if (text == null)
            {
                continue;
            }

            AddLabel(widget, text, FrontEndLabelStyles.FontFor(FrontEndDrawKind.OptionText),
                FrontEndTextAlignment.Left, FrontEndVerticalAlignment.Centre, false);
        }
        if (Model.Page == FrontEndPage.Controls)
        {
            FrontEndWidget template = WidgetById(150)!;
            if (_keysBar == null) { _keysBar = FrontEndScrollBar.Beside(template.DrawRect, 0); _keysBar.Bar.Arm(KeyboardSetup.Actions.Count - 5); }
            for (int i = 0; i < 5 && _keysFirst + i < KeyboardSetup.Actions.Count; i++)
            {
                KeyboardAction row = KeyboardSetup.Actions[_keysFirst + i];
                GameKeyBinding binding = Model.Options.Pending.Binding(row.Action);
                string[] text = [ _sources.Text(row.TextId), binding.Modifiers == KeyModifiers.None ? "" : binding.Modifiers.ToString(),
                    Model.Options.CapturingAction == row.Action ? _sources.Text(1475)
                        : binding.ScanCode == 0 ? "-" : _keyName(binding.ScanCode) ];
                FrontEndRect raw = template.DrawRect;
                float[] start = [0, 306 * 4, 454 * 4, raw.Width];
                for (int column = 0; column < 3; column++)
                {
                    FrontEndWidget widget = template with { Id = new FrontEndWidgetId((ushort)(800 + column * 5 + i)),
                        Draw = FrontEndDrawKind.PlainText, TextId = 0, Primary = new FrontEndAction(FrontEndActionKind.None, default),
                        DrawRect = new FrontEndRect(raw.X + start[column], raw.Y + i * raw.Height / 5,
                            start[column + 1] - start[column], raw.Height / 5) };
                    _resultWidgets.Add(widget);
                    AddLabel(widget, text[column], new FrontEndFont(FrontEndFontFamily.FrontEnd, 14),
                        FrontEndTextAlignment.Left, FrontEndVerticalAlignment.Centre, true);
                }
            }
        }

        if (Model.Page == FrontEndPage.Graphics)
        {
            FrontEndWidget template = WidgetById(125)!;
            FrontEndWidget scale = template with { Id = new FrontEndWidgetId(900), TextId = 0,
                DrawRect = new FrontEndRect(1616, 1300, 680, 48), Draw = FrontEndDrawKind.None };
            _resultWidgets.Add(scale);
            FrontEndWidget caption = template with { Id = new FrontEndWidgetId(901), TextId = 0,
                DrawRect = new FrontEndRect(80, 1260, 1300, 100), Draw = FrontEndDrawKind.PlainText };
            _resultWidgets.Add(caption);
            float fitting = _hudFit(Model.Options.Pending.UiScale);
            AddLabel(caption, $"HUD scale {Model.Options.Pending.UiScale}% (fits {(int)Math.Round(fitting)}%)",
                new FrontEndFont(FrontEndFontFamily.FrontEnd, 14), FrontEndTextAlignment.Left, FrontEndVerticalAlignment.Centre, true);
            FrontEndWidget unavailable = template with { Id = new FrontEndWidgetId(991), TextId = 0,
                DrawRect = new FrontEndRect(80, 1430, 2250, 80), Draw = FrontEndDrawKind.PlainText };
            _resultWidgets.Add(unavailable);
            AddLabel(unavailable, "Water and environment mapping cannot be changed.",
                new FrontEndFont(FrontEndFontFamily.FrontEnd, 14), FrontEndTextAlignment.Left, FrontEndVerticalAlignment.Centre, true);
            FrontEndWidget note = template with { Id = new FrontEndWidgetId(990), TextId = 0,
                DrawRect = new FrontEndRect(80, 1540, 1900, 100), Draw = FrontEndDrawKind.PlainText };
            _resultWidgets.Add(note);
            AddLabel(note, "Set the display mode in the launcher.",
                new FrontEndFont(FrontEndFontFamily.FrontEnd, 14), FrontEndTextAlignment.Left, FrontEndVerticalAlignment.Centre, true);
        }

        RebuildSliderTexts(Model.Options);
    }

    /// <summary>The three numbers of <c>0x00550D90</c> beside and above each slider, FONT_FRONTEND12 in grey 191: the least value ends 2 units
    /// left of it, the greatest starts 2 right of it, the current one is centred over it.</summary>
    private void RebuildSliderTexts(OptionsPagesController options)
    {
        int own = _resultWidgets.Count;
        for (int i = 0; i < _widgets.Count + own; i++)
        {
            FrontEndWidget widget = i < _widgets.Count ? _widgets[i] : _resultWidgets[i - _widgets.Count];
            ushort id = widget.Id.Value;
            if (!IsSlider(id))
            {
                continue;
            }

            (int lo, int hi) = options.Range(id);
            FrontEndRect at = widget.DrawRect;
            SliderText(widget, 0, SliderNumber(id, lo), new FrontEndRect(at.X - 256, at.Y - 24, 252, 96), FrontEndTextAlignment.Right);
            SliderText(widget, 1, SliderNumber(id, hi), new FrontEndRect(at.X + at.Width + 8, at.Y - 24, 200, 96), FrontEndTextAlignment.Left);
            SliderText(widget, 2, SliderNumber(id, options.Value(id)) + (id is 154 or 156 or 158 or HudScale ? "%" : ""),
                new FrontEndRect(at.X - 24, at.Y - 80, at.Width, 80), FrontEndTextAlignment.Centre, FrontEndVerticalAlignment.Top);
        }
    }

    private void SliderText(FrontEndWidget slider, int which, string text, FrontEndRect rect, FrontEndTextAlignment alignment,
        FrontEndVerticalAlignment vertical = FrontEndVerticalAlignment.Centre)
    {
        FrontEndWidget widget = slider with { Id = new FrontEndWidgetId((ushort)(SliderTextIds + slider.Id.Value * 4 + which)), DrawRect = rect,
            Draw = FrontEndDrawKind.PlainText, DrawArgument1 = 0, DrawArgument2 = 3 << 16, TextId = 0, Primary = default };
        _resultWidgets.Add(widget);
        AddLabel(widget, text, new FrontEndFont(FrontEndFontFamily.FrontEnd, 12), alignment, vertical, false);
    }

    /// <summary>The number a slider shows for a value: gamma in tens, the game and scroll speeds in steps of 25 percent, the mouse speed in tens
    /// of percent, the rest as it is.</summary>
    private static string SliderNumber(ushort id, int value)
    {
        return (id switch
        {
            126 => value / 10,
            154 => value * 25,
            156 => value * 10,
            158 => (value - 4) * 25,
            _ => value,
        }).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private void DrawOptions(HudFrame frame)
    {
        OptionsPagesController? options = Model.Options;
        if (options == null || Model.Page != options.Page)
        {
            return;
        }

        if (Model.Page == FrontEndPage.Controls && _keysBar != null)
        {
            DrawBar(frame, _keysBar);
        }

        for (int i = 0; i < _widgets.Count + _resultWidgets.Count; i++)
        {
            FrontEndWidget widget = i < _widgets.Count ? _widgets[i] : _resultWidgets[i - _widgets.Count];
            ushort id = widget.Id.Value;
            if (IsSlider(id))
            {
                DrawSlider(frame, widget, options);
            }
            else if (id is 116 or 118 or HardwareToggle or 137 or 152)
            {
                DrawToggle(frame, widget, options);
            }
        }
    }

    /// <summary><c>0x00536190</c>: the picture at the widget's corner in its own size. One we cannot change is faded and has only the plain form.</summary>
    private void DrawToggle(HudFrame frame, FrontEndWidget widget, OptionsPagesController options)
    {
        ushort id = widget.Id.Value;
        bool supported = options.Supports(id);
        FrontEndWidgetState state = Model.State(widget);
        int form = !supported ? 0 : state.Pressed ? 2 : state.Hovered ? 1 : 0;
        string art = ToggleArt[(options.Value(id) != 0 ? 3 : 0) + form];
        (int width, int height) = RequireSize(art);
        FrontEndRect box = LabelBox(widget);
        frame.Add(new HudDraw(HudDrawKind.Quad, art, Virtual(new FrontEndRect(box.X, box.Y, width, height)), SupportedTint(supported)));
    }

    /// <summary><c>0x00550D90</c>: each piece's light, then the pieces, then the thumb cut from its picture's corner.</summary>
    private void DrawSlider(HudFrame frame, FrontEndWidget widget, OptionsPagesController options)
    {
        ushort id = widget.Id.Value;
        bool supported = options.Supports(id);
        OptionSlider shown = SliderOf(widget, options);
        shown.Slider.Show(options.Value(id));
        HudColor tint = SupportedTint(supported);
        FrontEndRect box = LabelBox(widget);
        const int pad = FrontEndScrollBar.GlowPadding;
        for (int part = 0; part < SliderArt.Length; part++)
        {
            DrawGlow(frame, SliderArt[part], new FrontEndPoint(box.X + SliderArtLeft[part] - pad, box.Y - 8), supported ? shown.Glow.Frame(part) : -1);
        }

        for (int part = 0; part < SliderArt.Length; part++)
        {
            DrawPiece(frame, SliderArt[part], new FrontEndPoint(box.X + SliderArtLeft[part] - pad, box.Y - 8), tint);
        }

        (int thumbWidth, int thumbHeight) = RequireSize(SliderThumbArt);
        const float unit = FrontEndBox.VirtualPerUnit;
        FrontEndRect thumb = shown.Slider.Thumb;
        float width = Math.Min(thumb.Width / unit, thumbWidth), height = Math.Min(thumb.Height / unit, thumbHeight);
        frame.Add(new HudDraw(HudDrawKind.Quad, SliderThumbArt, new HudRect(thumb.X, thumb.Y, width * unit, height * unit), tint,
            Uv: new HudRect(0, 0, width / thumbWidth, height / thumbHeight)));
    }

    /// <summary>A label or number of a setting this program cannot change.</summary>
    private bool IsUnsupportedOptionText(ushort id)
    {
        if (Model.Options is not OptionsPagesController options || Model.Page != options.Page)
        {
            return false;
        }

        ushort setting = id switch
        {
            115 or 117 or 119 or 127 or 136 => (ushort)(id + 1),
            >= SliderTextIds and < 0xF000 => (ushort)((id - SliderTextIds) / 4),
            _ => 0,
        };
        return setting != 0 && !options.Supports(setting);
    }

    private static HudColor SupportedTint(bool supported)
    {
        return supported ? HudColor.White : new HudColor(255, 255, 255, Faded);
    }
}
