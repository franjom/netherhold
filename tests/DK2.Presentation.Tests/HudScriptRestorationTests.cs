// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class HudScriptRestorationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScriptShowForcesGuiVisibleAndPreservesAnOpenModal(bool options)
    {
        var controls = new ClassicHudControls();
        if (options)
        {
            controls.Apply(ClassicHudAction.ToggleOptions);
        }
        else
        {
            controls.Apply(ClassicHudAction.ToggleGui);
        }

        ScriptedViewDirector director = Director(controls);
        Letterbox(director, true);
        director.Update(0, 0);
        Assert.False(controls.GuiVisible);
        Letterbox(director, false);
        director.Update(100, 0);
        Assert.True(controls.GuiVisible);
        Assert.Equal(options, controls.OptionsVisible);
        Assert.True(controls.Visibility(director.HudFor(ClassicCameraMode.Dungeon)).ShowNormalHud);
    }

    [Fact]
    public void EndingAPathDoesNotRestoreAManuallyHiddenGui()
    {
        var controls = new ClassicHudControls();
        controls.Apply(ClassicHudAction.ToggleGui);
        ScriptedViewDirector director = Director(controls);
        StartPath(director);
        director.Update(0, 0);
        Assert.True(director.Skip());
        Assert.Equal(0, director.LetterboxRequestCount);
        Assert.False(controls.GuiVisible);
        Assert.False(controls.Visibility(director.HudFor(ClassicCameraMode.Dungeon)).ShowNormalHud);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedScriptAndPathRestoreOnlyAfterBothRelease(bool scriptEndsFirst)
    {
        var controls = new ClassicHudControls();
        controls.Apply(ClassicHudAction.ToggleOptions);
        ScriptedViewDirector director = Director(controls);
        Letterbox(director, true);
        StartPath(director);
        director.Update(0, 0);
        Assert.Equal(2, director.LetterboxRequestCount);
        if (scriptEndsFirst)
        {
            Letterbox(director, false);
            director.Update(100, 0);
        }
        else
        {
            Assert.True(director.Skip());
        }

        Assert.Equal(1, director.LetterboxRequestCount);
        Assert.False(controls.Visibility(director.HudFor(ClassicCameraMode.Dungeon)).ShowNormalHud);
        if (scriptEndsFirst)
        {
            Assert.True(director.Skip());
        }
        else
        {
            Letterbox(director, false);
            director.Update(100, 0);
        }
        Assert.True(controls.OptionsVisible);
        Assert.True(controls.Visibility(director.HudFor(ClassicCameraMode.Dungeon)).ShowNormalHud);
    }

    [Fact]
    public void OtherPlayersLetterboxCannotChangeTheViewersGui()
    {
        var controls = new ClassicHudControls();
        ScriptedViewDirector director = Director(controls);
        Letterbox(director, true, new PlayerId(4));
        director.Update(0, 0);
        Assert.True(controls.GuiVisible);
        Assert.Equal(0, director.LetterboxRequestCount);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(11)]
    public void PossessionCountsBalancedLetterboxRequestsWithoutAnimatingAndRestoresGui(ushort mode)
    {
        var controls = new ClassicHudControls();
        ScriptedViewDirector director = Director(controls);
        Letterbox(director, true);
        director.Update(0, 0, new CameraModeId(mode));
        director.Update(2500, 0, new CameraModeId(mode));
        Assert.Equal(1, director.LetterboxRequestCount);
        Assert.Equal(0, director.LetterboxBar);
        Letterbox(director, false);
        director.Update(3000, 0, new CameraModeId(mode));
        director.Update(6000, 0);
        Assert.Equal(0, director.LetterboxRequestCount);
        Assert.Equal(0, director.LetterboxBar);
        Assert.True(controls.GuiVisible);
        Assert.True(director.HudFor(ClassicCameraMode.Dungeon).ShowNormalHud);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(11)]
    public void RestrictedCameraModesDiscardMoves(int mode)
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        director.Emit(new SimEvent(default, "test", "view", "")
        {
            ScriptedView = new ScriptedViewRequest(ScriptedViewKind.CameraMove, PlayerIds.FirstKeeper, 0, new TilePos(3, 4), false),
        });
        director.Update(0, 0, new CameraModeId((ushort)mode));
        director.Update(1, 0);
        Assert.False(director.TryTakeCameraMove(out _));
    }

    [Fact]
    public void ModeOneStillAnimatesLetterbox()
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        Letterbox(director, true);
        director.Update(0, 0, new CameraModeId(1));
        director.Update(2000, 0, new CameraModeId(1));
        Assert.Equal(0.125f, director.LetterboxBar);
    }

    [Fact]
    public void ModeChangeRestoresViewportEvenWhenForceOffAnimationIsSuppressed()
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        Letterbox(director, true);
        Letterbox(director, true);
        director.Update(0, 0);
        director.Update(2000, 0);
        director.Emit(new SimEvent(default, "test", "force_off", "")
        {
            ScriptedView = new ScriptedViewRequest(ScriptedViewKind.Letterbox, PlayerIds.FirstKeeper, 2, default, false),
        });
        director.Update(3000, 0, new CameraModeId(10));
        Assert.Equal(0, director.LetterboxRequestCount);
        // Our binary-derived expectations, not owner measurements of this possession case.
        director.Update(4000, 0, new CameraModeId(10));
        Assert.Equal(0.0625f, director.LetterboxBar);
        director.Update(5000, 0, new CameraModeId(10));
        Assert.Equal(0, director.LetterboxBar);
    }

    [Theory]
    [InlineData(3, 4, 500)]
    [InlineData(3, 10, 2000)]
    [InlineData(7, 3, 0)]
    public void ModeChangeRetargetsFullViewportWithoutChangingRaisedCount(ushort from, ushort to, int duration)
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        Letterbox(director, true);
        director.Update(0, 0, new CameraModeId(from));
        director.Update(2000, 0, new CameraModeId(from));
        director.Update(3000, 0, new CameraModeId(to));
        // Expected interpolation from the binary timing rule, not a native gameplay capture.
        if (duration > 0)
        {
            director.Update(3000 + duration / 2, 0, new CameraModeId(to));
            Assert.Equal(0.0625f, director.LetterboxBar);
        }
        director.Update(3000 + duration, 0, new CameraModeId(to));
        Assert.Equal(0, director.LetterboxBar);
        director.Update(3001 + duration, 0, new CameraModeId(to));
        Assert.Equal(new CameraModeId(to).IsPossession ? 0 : 0.125f, director.LetterboxBar);
        Assert.Equal(1, director.LetterboxRequestCount);
    }

    [Fact]
    public void EqualFullViewportTargetDoesNotRestartItsBlendOnAnotherModeChange()
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        Letterbox(director, true);
        director.Update(0, 0, new CameraModeId(3));
        director.Update(2000, 0, new CameraModeId(3));
        director.Update(3000, 0, new CameraModeId(10));
        director.Update(4000, 0, new CameraModeId(3));
        director.Update(5000, 0, new CameraModeId(3));
        Assert.Equal(0, director.LetterboxBar);
        director.Update(5001, 0, new CameraModeId(3));
        Assert.Equal(0.125f, director.LetterboxBar);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameModeRequestRestoresFullViewportAndDefersUntilAPathEnds(bool duringPath)
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        Letterbox(director, true);
        if (duringPath)
        {
            StartPath(director);
        }

        var asked = new List<ushort>();
        director.CameraModeRequested += mode => asked.Add(mode.Value);
        director.Update(0, 0, new CameraModeId(3));
        director.Update(2000, 0, new CameraModeId(3));
        director.Emit(new SimEvent(default, "test", "mode", "")
        {
            ScriptedView = new ScriptedViewRequest(ScriptedViewKind.CameraMode, PlayerIds.FirstKeeper, 3, default, false),
        });
        director.Update(3000, 0, new CameraModeId(3));
        if (duringPath)
        {
            director.Update(3500, 0, new CameraModeId(3));
            Assert.Equal(0.125f, director.LetterboxBar);
            Assert.Empty(asked);
            Assert.True(director.Skip());
        }
        Assert.Equal([3], asked);
        int started = duringPath ? 3500 : 3000;
        // Binary-derived expected interpolation, not an owner measurement.
        director.Update(started + 250, 0, new CameraModeId(3));
        Assert.Equal(0.0625f, director.LetterboxBar);
        director.Update(started + 500, 0, new CameraModeId(3));
        Assert.Equal(0, director.LetterboxBar);
        director.Update(started + 501, 0, new CameraModeId(3));
        Assert.Equal(0.125f, director.LetterboxBar);
        Assert.Equal(1, director.LetterboxRequestCount);
    }

    [Fact]
    public void PathEndAfterForceOffLeavesNegativeCountAndHidesHudUntilMatchingRaise()
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        StartPath(director);
        director.Update(0, 0, new CameraModeId(3));
        director.Emit(new SimEvent(default, "test", "force_off", "")
        {
            ScriptedView = new ScriptedViewRequest(ScriptedViewKind.Letterbox, PlayerIds.FirstKeeper, 2, default, false),
        });
        director.Update(100, 0, new CameraModeId(3));
        Assert.Equal(0, director.LetterboxRequestCount);
        Assert.True(director.Skip());
        Assert.Equal(-1, director.LetterboxRequestCount);
        Assert.False(director.HudFor(ClassicCameraMode.Dungeon).ShowNormalHud);
        Letterbox(director, true);
        director.Update(200, 0, new CameraModeId(3));
        Assert.Equal(0, director.LetterboxRequestCount);
        Assert.True(director.HudFor(ClassicCameraMode.Dungeon).ShowNormalHud);
    }

    [InstallFact]
    public void ShippedLevel14HasAnOffWithoutAnExplicitOnAndStartsPath214()
    {
        List<TriggerRecord> records = GameDatabaseLoader.LoadCampaignTriggers(Dk2InstallGate.Path, "Level14")!;
        TriggerRecord letterbox = Assert.Single(records, r => r.Tag == 214 && r.Type == 38);
        Assert.Equal(65500, letterbox.TriggerId);
        Assert.Equal(0, letterbox.Parameters["Available"]);
        Assert.Contains(records, r => r.Tag == 214 && r.Type == 31 && r.Parameters["PathId"] == 214);
    }

    [Fact]
    public void SuppressedLetterboxCountUsesSignedWordArithmetic()
    {
        var letterbox = new CinematicLetterbox();
        letterbox.Lower(0, animate: false);
        Assert.Equal(-1, letterbox.RequestCount);
        for (int i = 0; i < 32769; i++)
        {
            letterbox.Raise(0, animate: false);
        }

        Assert.Equal(-32768, letterbox.RequestCount);
        letterbox.Lower(0, animate: false);
        Assert.Equal(32767, letterbox.RequestCount);
        Assert.Equal(0.125f, letterbox.Bar(3000));
    }

    [Theory]
    [InlineData(3, 0.125f)]
    [InlineData(10, 0f)]
    public void NegativeLetterboxCountUsesTheIdleModeRule(ushort mode, float expected)
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        Letterbox(director, false);
        director.Update(0, 0, new CameraModeId(mode));
        director.Update(1, 0, new CameraModeId(mode));
        Assert.Equal(-1, director.LetterboxRequestCount);
        Assert.Equal(expected, director.LetterboxBar);
    }

    [Fact]
    public void ScriptedModeSurvivesAnUnchangedSampledDungeonMode()
    {
        ScriptedViewDirector director = Director(new ClassicHudControls());
        director.Update(0, 0, new CameraModeId(3));
        director.Emit(new SimEvent(default, "test", "mode", "")
        {
            ScriptedView = new ScriptedViewRequest(ScriptedViewKind.CameraMode, PlayerIds.FirstKeeper, 1, default, false),
        });
        director.Update(100, 0, new CameraModeId(3));
        director.Emit(new SimEvent(default, "test", "move", "")
        {
            ScriptedView = new ScriptedViewRequest(ScriptedViewKind.CameraMove, PlayerIds.FirstKeeper, 0, new TilePos(3, 4), false),
        });
        director.Update(200, 0, new CameraModeId(3));
        Assert.False(director.TryTakeCameraMove(out _));
    }

    private static ScriptedViewDirector Director(ClassicHudControls controls)
    {
        var rotation = new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1);
        KcsFrame[] frames = [new KcsFrame(0, 0, -3, rotation, 1, 12000), new KcsFrame(0, 0, -3, rotation, 1, 12000)];
        var director = new ScriptedViewDirector(PlayerIds.FirstKeeper, _ => frames, _ => null);
        director.GuiVisibilityRequested += controls.SetGuiVisible;
        return director;
    }

    private static void StartPath(ScriptedViewDirector director)
    {
        director.Emit(
        new SimEvent(default, "test", "path", "")
        {
            ScriptedView = new ScriptedViewRequest(ScriptedViewKind.CameraPath,
                PlayerIds.FirstKeeper, 1, default, false),
        });
    }

    private static void Letterbox(ScriptedViewDirector director, bool enabled, PlayerId? player = null)
    {
        var request = new ScriptedViewRequest(ScriptedViewKind.Letterbox,
            player ?? PlayerIds.FirstKeeper, 0, default, enabled);
        director.Emit(new SimEvent(default, "test", "letterbox", "") { ScriptedView = request });
    }
}
