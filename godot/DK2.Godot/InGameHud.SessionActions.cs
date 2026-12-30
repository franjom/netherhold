// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using DK2.Data.Media;
using DK2.Data.Save;
using DK2.Presentation;
using DK2.Simulation;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>Handles confirmed session actions, the campaign result prompt and scripted key presses. Maps session actions through <see cref="GameSessionRequest.ForSessionAction"/>.</summary>
public partial class InGameHud
{
    /// <summary>The script frames a handover (a restart or a loaded save) continues from, so the next instance's
    /// <c>--pointer-path</c> and <c>--key-path</c> go on where this one stopped instead of playing again; taken by
    /// <see cref="TakeCarriedScriptFrames"/>.</summary>
    private static (int Pointer, int Key)? s_carriedScriptFrames;

    private BitmapTextItem? _resultPrompt;
    private KeyScript? _keyScript;
    private int _keyFrame = -1, _nextKey;

    /// <summary>Restart reloads this scene for the same level and return page. Return to Menu
    /// uses the session and live continuation flag to select the front-end page; Quit quits.
    /// A handover already under way takes no second one.</summary>
    void IHudPressHost.StartSession(ClassicSessionAction session)
    {
        if (_context == null || _leaving || s_resume != null)
        {
            return;
        }

        if (session == ClassicSessionAction.Quit)
        {
            _leaving = true;
            GD.Print("DK2.Godot: the options menu's Quit; quitting.");
            GetTree().Quit();
            return;
        }
        bool continued = _simulation != null && (_simulation.World.Player(_viewer).Finale.Flags & FinaleRules.Continued) != 0;
        if (GameSessionRequest.ForSessionAction(session, _context, new HudResultState(Continued: continued)) is not GameSessionRequest request)
        {
            return;
        }

        if (request.Mode == GameSessionMode.FrontEnd)
        {
            LeaveForFrontEnd(request.ReturnPage, "the options menu's Return to Menu", FrontEndReturnEvent.ReturnToMenu);
            return;
        }
        s_resume = request;
        GD.Print("DK2.Godot: a Restart; reloading the scene for ", request.LevelName, " (return page ",
            request.ReturnPage.ToString(), ").");
        Callable.From(ReloadForResume).CallDeferred();
    }

    /// <summary>The quick save key: the mode's one file, no page, and the Mentor's line, queued whether or not the save
    /// succeeds (<c>0x00405FFD</c>-<c>0x00406013</c>).</summary>
    void IHudActionHost.QuickSave()
    {
        if (_simulation == null || _saves == null || _context == null || _saver == null || _leaving || s_resume != null)
        {
            return;
        }

        try
        {
            GD.Print("DK2.Godot: quick saved ", _saver.QuickSave(_simulation, _simulation.World.Carry, _context, _saves.Directory,
                _computers!.Save(), _world?.Views?.Save(_world.Focus, _glide)));
        }
        catch (Exception ex) when (IsSessionFileError(ex))
        {
            GD.PushWarning("DK2.Godot: the quick save failed: ", ex.Message);
        }

        _mixer?.QueueSpeech(SoundCategory.Mentor, new SoundId(0x3A));
    }

    /// <summary>The quick load key: continues the mode's quick save; with none, nothing happens.</summary>
    void IHudActionHost.QuickLoad()
    {
        if (_saves == null || _context == null || _loader == null || _leaving || s_resume != null)
        {
            return;
        }

        string path = SavedSessionFile.QuickPath(_saves.Directory, (byte)_context.Mode);
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            s_resume = _loader.QuickLoad(path, _viewer);
            GD.Print("DK2.Godot: loaded ", path, "; reloading the scene to continue it.");
            Callable.From(ReloadForResume).CallDeferred();
        }
        catch (Exception ex) when (IsSessionFileError(ex))
        {
            GD.PushWarning("DK2.Godot: the quick load failed: ", ex.Message);
        }
    }

    /// <summary>The three view keys, and a script's request outside a possession.</summary>
    void IHudActionHost.ChangeView(ClassicCameraMode mode)
    {
        if (_world?.Views is CameraViews views)
        {
            _world.Focus = views.Request(mode, _world.Focus, (long)(_elapsed * 1000));
        }
    }

    // During a possession DK2 leaves the creature for the view it came from (0x0044A61F-0x0044A7AA); not built (Q2231).
    private void ScriptView(CameraModeId mode)
    {
        if (mode.Value is 3 or 4 or 5 && !PossessionCameraHeld)
        {
            ((IHudActionHost)this).ChangeView((ClassicCameraMode)mode.Value);
        }
    }

    /// <summary>The played HUD under the keeper's view, with ordinary input off while the view moves.</summary>
    private HudVisibility KeeperHud()
    {
        return ViewGate(_scriptedView!.PlayedHud(_hudControls, KeeperView));
    }

    // Dungeon, and no gate, for a level without a camera.
    private ClassicCameraMode KeeperView
    {
        get
        {
            return _world?.Views?.Mode ?? ClassicCameraMode.Dungeon;
        }
    }

    private HudVisibility ViewGate(HudVisibility camera)
    {
        return _world?.Views?.Gate(camera) ?? camera;
    }

    private static bool IsSessionFileError(Exception ex)
    {
        return ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException;
    }

    /// <summary>Hands the script frames to the instance a reload makes.</summary>
    private void CarryScriptFrames()
    {
        s_carriedScriptFrames = (_scriptFrame, _keyFrame);
    }

    /// <summary>The frames a handover carried, once; a fresh start begins at -1.</summary>
    private void TakeCarriedScriptFrames()
    {
        if (s_carriedScriptFrames is (int pointer, int key))
        {
            (_scriptFrame, _keyFrame) = (pointer, key);
        }

        s_carriedScriptFrames = null;
    }

    private void OpenResultPrompt(CanvasLayer layer, FontFile? face)
    {
        _resultPrompt = new BitmapTextItem(layer.GetCanvas()) { ReplacementFont = face };
    }

    /// <summary>Once the result is recorded, the flow's line
    /// (<see cref="CampaignResultFlow.Prompt"/>) in <see cref="SubtitleLayout.ResultPromptBox"/>, over the win screen.</summary>
    private void DrawResultPrompt()
    {
        if (_resultPrompt == null || _resultFlow == null || _simulation == null || _scriptedView == null)
        {
            return;
        }

        UpdateWinBlackout();
        string? text = _resultFlow.ResultRecorded ? _resultFlow.Prompt(_simulation.World, _viewer, _scriptedView.PathPlaying, ResultText) : null;
        Vector2 size = GetViewport().GetVisibleRect().Size;
        int width = (int)size.X, height = (int)size.Y;
        DrawWinScreen(text != null, width, height);
        _resultPrompt.Show(text == null ? null : SubtitleFont(height), text, SubtitleLayout.ResultPromptBox(width, height),
            SubtitleLayout.ResultPromptScale);
    }

    /// <summary>Text.str by id for the result line, or null for the shipped English.</summary>
    private string? ResultText(uint id)
    {
        return _sources?.Strings is { } strings && strings.TryResolve(id, out string text) ? text : null;
    }

    private void CloseResultPrompt()
    {
        _resultPrompt?.Dispose();
        _resultPrompt = null;
    }

    /// <summary>The <c>--key-path</c> check (<see cref="KeyScript"/>): each tap is a press and a release of the named Godot
    /// key pushed into the viewport on its frame, so it reaches <see cref="_Input"/> as a real key does and the OS keyboard is
    /// never touched. Frames count from this scene's first, as <c>--pointer-path</c>'s do.</summary>
    private void OpenKeyScript(string[] args)
    {
        string? text = LaunchArguments.Value(args, "--key-path");
        _keyScript = KeyScript.Parse(text);
        if (text != null && _keyScript == null)
        {
            GD.PushWarning("DK2.Godot: --key-path is malformed (KeyScript.Parse); no key is tapped.");
        }

        if (_keyScript == null)
        {
            return;
        }

        foreach (KeyScriptKey tap in _keyScript.Keys)
        {
            if (!Enum.TryParse(tap.Key, ignoreCase: false, out Key _))
            {
                GD.PushWarning("DK2.Godot: --key-path names ", tap.Key, ", which is no Godot key; it is skipped.");
            }
        }
    }

    private void PlayKeyScript()
    {
        if (_keyScript == null)
        {
            return;
        }

        int frame = ++_keyFrame;
        IReadOnlyList<KeyScriptKey> keys = _keyScript.Keys;
        _nextKey = _keyScript.FirstAtOrAfter(frame, _nextKey);
        Viewport viewport = GetViewport();
        for (; _nextKey < keys.Count && keys[_nextKey].Frame == frame; _nextKey++)
        {
            if (!Enum.TryParse(keys[_nextKey].Key, ignoreCase: false, out Key key))
            {
                continue;
            }

            viewport.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
            viewport.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
            GD.Print("DK2.Godot: scripted key ", key.ToString(), " on frame ", frame.ToString(CultureInfo.InvariantCulture), ", tick ",
                _simulation?.World.CurrentTick.Value ?? 0);
        }
    }
}
