// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.PlayerRuns;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>
/// A watched campaign player's thinking and hand, over the level (ours, not DK2's; a debugging aid): a text panel at the
/// left under the resource counters with the tick, the player's gold, Imps and fighters as it last saw them and each
/// routine's latest note (<see cref="PlayerThinkingBoard"/>), and a ring where each pickup (L), drop (D), slap (S) and
/// cast (C) happened, fading out. F9 shows or hides both; it starts shown. The text is rebuilt when a decision comes in, and
/// otherwise four times a second.
/// </summary>
public partial class CampaignPlayerOverlay : CanvasLayer
{
    /// <summary>Over the HUD, under the developer overlay (<see cref="DevOverlay.CanvasLayerIndex"/>).</summary>
    public const int CanvasLayerIndex = 120;
    private const long TextRefreshMilliseconds = 250;
    private const int MaxMarks = 64;

    private Label? _text;
    private Marks? _marks;
    private long _textAt = long.MinValue;

    /// <summary>Whether the overlay shows (F9).</summary>
    public bool Shown { get; private set; } = true;

    public static CampaignPlayerOverlay Attach(Node parent)
    {
        var overlay = new CampaignPlayerOverlay { Name = "CampaignPlayerOverlay", Layer = CanvasLayerIndex };
        parent.AddChild(overlay);
        return overlay;
    }

    public override void _Ready()
    {
        _marks = new Marks { Name = "Marks", MouseFilter = Control.MouseFilterEnum.Ignore };
        _marks.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_marks);
        var panel = new StyleBoxFlat { BgColor = new Color(0, 0, 0, .62f) };
        panel.SetContentMarginAll(8);
        _text = new Label { Name = "Thinking", Position = new Vector2(12, 96), MouseFilter = Control.MouseFilterEnum.Ignore };
        _text.AddThemeStyleboxOverride("normal", panel);
        _text.AddThemeFontSizeOverride("font_size", 13);
        _text.AddThemeColorOverride("font_color", new Color(.92f, .9f, .78f));
        AddChild(_text);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F9 })
        {
            Shown = !Shown;
            Visible = Shown;
            _textAt = long.MinValue;
        }
    }

    /// <summary>Whether the text is due: a new decision, or the tick's refresh.</summary>
    public bool WantsText(bool decided, long milliseconds)
    {
        if (!decided && milliseconds - _textAt < TextRefreshMilliseconds)
        {
            return false;
        }

        _textAt = milliseconds;
        return true;
    }

    public void SetText(string text)
    {
        if (_text != null)
        {
            _text.Text = text;
        }
    }

    public void BeginMarks()
    {
        if (_marks != null)
        {
            _marks.Count = 0;
        }
    }

    /// <summary>A mark at <paramref name="at"/> (screen pixels), <paramref name="strength"/> 1 when new, 0 when gone.</summary>
    public void AddMark(PlayerHandMarkKind kind, Vector2 at, float strength)
    {
        if (_marks == null || _marks.Count == MaxMarks)
        {
            return;
        }

        _marks.Kinds[_marks.Count] = kind;
        _marks.Points[_marks.Count] = at;
        _marks.Strengths[_marks.Count] = strength;
        _marks.Count++;
    }

    public void EndMarks()
    {
        _marks?.QueueRedraw();
    }

    /// <summary>The rings, drawn from reused buffers.</summary>
    private sealed partial class Marks : Control
    {
        private static readonly string[] Letters = ["L", "D", "S", "C"];
        private static readonly Color[] Colours =
            [new Color(.35f, .85f, 1f), new Color(1f, .8f, .25f), new Color(1f, .35f, .3f), new Color(.75f, .45f, 1f)];

        public readonly PlayerHandMarkKind[] Kinds = new PlayerHandMarkKind[MaxMarks];
        public readonly Vector2[] Points = new Vector2[MaxMarks];
        public readonly float[] Strengths = new float[MaxMarks];
        public int Count;

        public Marks()
        {
        }

        public override void _Draw()
        {
            Font font = ThemeDB.FallbackFont;
            for (int i = 0; i < Count; i++)
            {
                int kind = (int)Kinds[i];
                Color colour = Colours[kind] with { A = Mathf.Clamp(Strengths[i], 0f, 1f) };
                float radius = 14f + 10f * (1f - Strengths[i]);
                DrawArc(Points[i], radius, 0f, Mathf.Tau, 32, colour, 3f, antialiased: true);
                DrawString(font, Points[i] + new Vector2(-4f, 5f), Letters[kind], HorizontalAlignment.Left, -1, 14, colour);
            }
        }
    }
}
