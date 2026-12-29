// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Data.Settings;

namespace DK2.Presentation;

public readonly record struct GameShortcutContext
{
    public GameShortcutContext() { }
    public bool OrdinaryInput { get; init; } = true;
    public bool AllowOptionsKey { get; init; } = true;
    public bool OptionsVisible { get; init; }
    public bool FullMapVisible { get; init; }
    public bool EditingText { get; init; }
    public bool CapturingKey { get; init; }
    public bool Possession { get; init; }
}

/// <summary>Host binding resolution, independent of the keyboard platform and simulation.</summary>
public readonly struct GameBindingInput
{
    private readonly GameSettings _settings;
    private readonly KeyModifiers _modifiers;
    private readonly Func<KeyScanCode, bool> _held;
    private readonly Func<KeyScanCode, bool> _pressed;

    public GameBindingInput(GameSettings settings, KeyModifiers modifiers,
        Func<KeyScanCode, bool> held, Func<KeyScanCode, bool> pressed)
    {
        _settings = settings;
        _modifiers = modifiers;
        _held = held;
        _pressed = pressed;
    }

    public bool Held(GameAction action, bool exactModifiers = false)
    {
        return Matches(action, _held, exactModifiers);
    }

    public bool Pressed(GameAction action)
    {
        return Matches(action, _pressed, exact: true);
    }

    /// <summary>Shift, Control and Alt as held now.</summary>
    public KeyModifiers Modifiers
    {
        get
        {
            return _modifiers;
        }
    }

    /// <summary>Whether a key went down this frame, whatever it is bound to.</summary>
    public bool KeyPressed(KeyScanCode scan)
    {
        return _pressed(scan);
    }

    private bool Matches(GameAction action, Func<KeyScanCode, bool> read, bool exact)
    {
        if (!KeyboardSetup.IsBuilt(action))
        {
            return false;
        }

        GameKeyBinding binding = _settings.Binding(action);
        bool active = read(binding.ScanCode);
        if (action is GameAction.CameraModifier or GameAction.FastScroll)
        {
            KeyModifiers role = binding.ScanCode switch { 0x1d or 0x9d => KeyModifiers.Control, 0x2a or 0x36 => KeyModifiers.Shift, _ => KeyModifiers.None };
            if (role != KeyModifiers.None)
            {
                active = (_modifiers & role) != 0;
            }
        }
        return binding.ScanCode != 0 && (exact ? _modifiers == binding.Modifiers : (_modifiers & binding.Modifiers) == binding.Modifiers) && active;
    }
    /// <summary>The Restart key (<c>0x004053E6</c>-<c>0x00405444</c>), which of a single player's states only the open Options menu holds
    /// back: DK2 reads it before the result, camera path and ordinary-input gates, and asks no confirmation. Its refusals in
    /// multiplayer (<c>0x004053EC</c>) and during the chat edit (<c>0x00405087</c>) have no counterpart here.</summary>
    public bool RestartPressed(bool optionsVisible)
    {
        return !optionsVisible && Pressed(GameAction.Restart);
    }

    public ClassicHudAction HudShortcut(GameShortcutContext context, bool escapePressed = false)
    {
        if (!context.OrdinaryInput || context.CapturingKey || context.EditingText)
        {
            return ClassicHudAction.None;
        }

        if (context.FullMapVisible && !context.Possession)
        {
            return escapePressed || Pressed(GameAction.FullMap) ? ClassicHudAction.ToggleFullMap : ClassicHudAction.None;
        }

        if (context.AllowOptionsKey && Pressed(GameAction.Options))
        {
            return ClassicHudAction.ToggleOptions;
        }

        if (context.OptionsVisible)
        {
            return ClassicHudAction.None;
        }

        if (context.Possession)
        {
            return Pressed(GameAction.TogglePanel) ? ClassicHudAction.ToggleGui : ClassicHudAction.None;
        }

        if (Pressed(GameAction.FullMap))
        {
            return ClassicHudAction.ToggleFullMap;
        }

        if (Pressed(GameAction.TogglePanel))
        {
            return ClassicHudAction.ToggleGui;
        }

        if (Pressed(GameAction.Heart))
        {
            return ClassicHudAction.NavigateHeart;
        }

        if (Pressed(GameAction.Portal))
        {
            return ClassicHudAction.NavigatePortal;
        }

        if (Pressed(GameAction.NextFight))
        {
            return ClassicHudAction.NavigateFight;
        }

        if (Pressed(GameAction.QuickSave))
        {
            return ClassicHudAction.QuickSave;
        }

        if (Pressed(GameAction.QuickLoad))
        {
            return ClassicHudAction.QuickLoad;
        }

        if (Pressed(GameAction.Isometric))
        {
            return ClassicHudAction.ViewIsometric;
        }

        if (Pressed(GameAction.TopDown))
        {
            return ClassicHudAction.ViewTopDown;
        }

        if (Pressed(GameAction.Oblique))
        {
            return ClassicHudAction.ViewOblique;
        }

        return ClassicHudAction.None;
    }
    public ClassicCameraKeys CameraKeys
    {
        get
        {
            ClassicCameraKeys keys = ClassicCameraKeys.None;
            bool modifier = Held(GameAction.CameraModifier);
            if (Held(GameAction.RotateLeft, true) || modifier && Held(GameAction.ScrollLeft))
            {
                keys |= ClassicCameraKeys.TurnLeft;
            }

            if (Held(GameAction.RotateRight, true) || modifier && Held(GameAction.ScrollRight))
            {
                keys |= ClassicCameraKeys.TurnRight;
            }

            if (Held(GameAction.YawLeft, true))
            {
                keys |= ClassicCameraKeys.YawLeft;
            }

            if (Held(GameAction.YawRight, true))
            {
                keys |= ClassicCameraKeys.YawRight;
            }

            if (!modifier)
            {
                if (Held(GameAction.ScrollLeft))
                {
                    keys |= ClassicCameraKeys.Left;
                }

                if (Held(GameAction.ScrollRight))
                {
                    keys |= ClassicCameraKeys.Right;
                }

                if (Held(GameAction.ScrollUp))
                {
                    keys |= ClassicCameraKeys.Up;
                }

                if (Held(GameAction.ScrollDown))
                {
                    keys |= ClassicCameraKeys.Down;
                }
            }
            if (Held(GameAction.FastScroll))
            {
                keys |= ClassicCameraKeys.Fast;
            }

            return keys;
        }
    }
    public bool ZoomIn
    {
        get
        {
            return Held(GameAction.ZoomIn, true) || Held(GameAction.CameraModifier) && Held(GameAction.ScrollUp);
        }
    }

    public bool ZoomOut
    {
        get
        {
            return Held(GameAction.ZoomOut, true) || Held(GameAction.CameraModifier) && Held(GameAction.ScrollDown);
        }
    }

    // Modern host mapping only: the native sensitivity consumer remains unresolved (Q687).
    public static Vector2 HostPointerDelta(Vector2 delta, int sensitivity)
    {
        return delta * (Math.Clamp(sensitivity, 5, 20) / 10f);
    }
}
