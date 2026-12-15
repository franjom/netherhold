// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>Draws the <see cref="DeveloperConsole"/> across the top of a level and types into it. The key left
/// of 1 opens and closes it, Escape closes it. While it is open no key press reaches the game.</summary>
public partial class DevConsole : CanvasLayer
{
    private const int FontSize = 18;
    private const float Pad = 12f;

    private readonly DeveloperConsole _console = new DeveloperConsole();
    private Func<bool> _available = () => false;
    private Func<GameMode> _mode = () => GameMode.Campaign;
    private Action _opened = () => { };
    private Action<PlayerCommand> _submit = _ => { };
    private PlayerId _player;
    /// <summary>A key has gone down since the console opened; until then repeats are of one held for the game.</summary>
    private bool _typing;
    private PanelContainer? _panel;
    private Label? _text;

    /// <param name="available">Whether a command can be queued now; the console does not open otherwise.</param>
    /// <param name="opened">Called as it opens, for the host to release the keys held for the game.</param>
    public static void Attach(Node parent, PlayerId player, Func<GameMode> mode, Func<bool> available, Action opened,
        Action<PlayerCommand> submit)
    {
        parent.AddChild(new DevConsole
        {
            Name = "DevConsole",
            Layer = DevOverlay.CanvasLayerIndex - 1,
            _player = player,
            _mode = mode,
            _available = available,
            _opened = opened,
            _submit = submit,
        });
    }

    public override void _Ready()
    {
        var style = new StyleBoxFlat { BgColor = LauncherTheme.Fade(LauncherTheme.DeepEarth, .9f) };
        style.SetContentMarginAll(Pad);
        _panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AddThemeStyleboxOverride("panel", style);
        _text = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
        _text.AddThemeFontOverride("font", GD.Load<FontFile>("res://Launcher/AlegreyaSans-Regular.ttf"));
        _text.AddThemeFontSizeOverride("font_size", FontSize);
        _text.AddThemeColorOverride("font_color", LauncherTheme.Bone);
        _panel.AddChild(_text);
        AddChild(_panel);
    }

    public override void _Input(InputEvent @event)
    {
        // Releases go on to the game, or a key held as the console opened would stay down.
        if (@event is not InputEventKey { Pressed: true } key)
        {
            return;
        }

        if (key.PhysicalKeycode == Key.Quoteleft)
        {
            if (!_console.IsOpen && !_available())
            {
                return;
            }

            if (!key.Echo)
            {
                Toggle();
            }
        }
        else if (_console.IsOpen)
        {
            _typing |= !key.Echo;
            if (_typing)
            {
                Take(key);
            }
        }
        else
        {
            return;
        }

        Show(_console);
        GetViewport().SetInputAsHandled();
    }

    private void Toggle()
    {
        if (_console.IsOpen)
        {
            _console.Close();
            return;
        }

        // Input goes to the last child first: ahead of every panel the HUD has added since.
        GetParent().MoveChild(this, -1);
        _console.Open();
        _typing = false;
        _opened();
    }

    private void Take(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.Escape:
                _console.Close();
                break;
            case Key.Backspace:
                _console.Backspace();
                break;
            case Key.Up:
                _console.Recall(-1);
                break;
            case Key.Down:
                _console.Recall(1);
                break;
            case Key.Enter or Key.KpEnter:
                if (!_available())
                {
                    _console.Close();
                }
                else if (_console.Submit(_player, _mode()) is { } command)
                {
                    _submit(command);
                }

                break;
            default:
                _console.Type((uint)key.Unicode);
                break;
        }
    }

    private void Show(DeveloperConsole console)
    {
        _panel!.Visible = console.IsOpen;
        _text!.Text = string.Join('\n', console.Output) + "\n" + console.Entry + "_";
        // The label wraps at the width it is given; without one it takes a letter's.
        _panel.CustomMinimumSize = new Vector2(GetViewport().GetVisibleRect().Size.X, 0);
        _panel.ResetSize();
    }
}
