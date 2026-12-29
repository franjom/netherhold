// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using System.Text;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.PlayerRuns;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Players;
using Godot;

namespace DK2.GodotAdapter;

/// <summary>
/// The watched campaign player (<c>-- --campaign-player 3 [--playbook file] [--player-out dir]</c>): the harness's
/// campaign player plays the viewer's keeper while the person at the screen watches. The level starts on the harness's
/// random stream (<see cref="CampaignPlayerSetup.LevelRandom"/>), the controller is built as the harness builds it
/// (<see cref="CampaignPlayerSetup"/>), and every tick's input is the controller's (<see cref="WatchedPlayerRun"/>), so
/// the game is the harness's game at any speed. The camera, the map, the panels, speed and pause still answer; the
/// pointer's world and HUD commands do not (<see cref="WorldPointerFrame.Watching"/>), and any command the HUD still
/// queues is dropped while the controller plays. F9 shows or hides what it is thinking (<see cref="CampaignPlayerOverlay"/>).
/// </summary>
public partial class InGameHud
{
    /// <summary>How long a hand mark stays on screen, in real milliseconds.</summary>
    private const long HandMarkMilliseconds = 2500;

    private WatchedPlayerLaunch? _playerLaunch;
    private WatchedPlayerRun? _watched;
    private ComputerKeepers? _computers;
    private PlayerThinkingBoard? _thinking;
    private CampaignPlayerOverlay? _playerOverlay;
    private string? _playerOutput;
    private readonly List<PlayerHandMark> _newHandMarks = [];
    private readonly List<(PlayerHandMark Mark, long Shown)> _handMarks = [];
    private int _ownerCommandsDropped;

    /// <summary>Whether a controller plays the viewer's keeper now; once it has stopped the watcher's input is the game's
    /// again.</summary>
    private bool Watching
    {
        get
        {
            return _watched?.Playing == true;
        }
    }

    /// <summary>Reads <c>--campaign-player</c> before the level loads; a watched run starts a level from its beginning.</summary>
    private void ReadCampaignPlayerLaunch(string[] args, GameSessionRequest? resume)
    {
        // Godot runs in the project's folder: a relative path names a file from the repository's root, as the harness's do.
        string project = ProjectSettings.GlobalizePath("res://");
        _playerLaunch = WatchedPlayerLaunch.Parse(args, WatchedPlayerLaunch.RepositoryRoot(project) ?? project);
        if (_playerLaunch == null)
        {
            return;
        }

        // A restart (a request with no saved state) starts the level afresh and is watched again; a loaded save is not.
        if (resume?.Resume != null || _context!.ImportedTerrain != null)
        {
            throw new InvalidOperationException("--campaign-player plays a level from its start, not a save.");
        }

        if (_playerLaunch.Spec.Player != _viewer)
        {
            throw new InvalidOperationException(
                $"--campaign-player {_playerLaunch.Spec.Player.Value} is not this level's viewer, keeper {_viewer.Value}.");
        }
    }

    /// <summary>The level's random stream: the harness's under a watched run, so <c>--seed</c> starts the harness's game.</summary>
    private static SimRandom CampaignPlayerRandom(ulong seed)
    {
        if (seed > uint.MaxValue)
        {
            throw new InvalidOperationException($"--campaign-player needs a 32-bit seed, as the harness's random: dk2 does; {seed} is not one.");
        }

        return CampaignPlayerSetup.LevelRandom(seed);
    }

    /// <summary>Starts the level's computer keepers (Q1913). Under a watched run, builds the controller as the harness's
    /// <c>run --campaign-player</c> does and opens the run on the level's first tick. The controller reads the game's database without the level's variables, as the harness passes it.</summary>
    private void OpenCampaignPlayer(string install, CampaignLevelData level, string levelName, ulong seed, byte[]? keepers)
    {
        _computers = ComputerKeepers.ForLevel(level.Players, _simulation!.World, _viewer, seed, keepers);
        if (_playerLaunch == null)
        {
            return;
        }

        // The repository's knowledge/ is found above the Godot project, as the harness finds it above a scenario.
        string project = ProjectSettings.GlobalizePath("res://project.godot");
        CampaignPlayerSpec spec = CampaignPlayerSetup.Prepare(_playerLaunch.Spec, CampaignPlayerSetup.CampaignPrefix + levelName,
            project, install, durationTicks: null, warning => GD.PushWarning("DK2.Godot campaign player: playbook: ", warning));
        var runId = new PlayerRunId(string.Create(CultureInfo.InvariantCulture,
            $"godot-{levelName}-seed{seed}-{DateTime.UtcNow:yyyyMMdd'T'HHmmss'Z'}"));
        GameDatabase controllerDatabase = GameDatabaseLoader.Load(install);
        PlayerRunOptions options = CampaignPlayerSetup.PlayerRunFor(controllerDatabase, spec, runId, stopRequested: null);
        _playerOutput = _playerLaunch.OutputDirectory == null ? null : Path.Combine(_playerLaunch.OutputDirectory, runId.Value);
        _watched = new WatchedPlayerRun(_simulation!.Database, options, recordHashes: _playerOutput != null);
        _watched.Open(_simulation);
        IEnumerable<CreatureTypeId> workers = level.Database.Creatures.Values
            .Where(c => (c.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker).Select(c => new CreatureTypeId(c.CreatureId));
        _thinking = new PlayerThinkingBoard(_watched.Coordinator, workers);
        _playerOverlay = CampaignPlayerOverlay.Attach(this);
        GD.Print("DK2.Godot campaign player: keeper ", spec.Player.Value.ToString(CultureInfo.InvariantCulture), " plays ", levelName,
            " seed ", seed.ToString(CultureInfo.InvariantCulture), " (playbook ", spec.Playbook ?? "none", ", knowledge ",
            spec.KnowledgeDirectory ?? "none", ", max ticks ", spec.MaxTicks.ToString(CultureInfo.InvariantCulture), ")",
            _playerOutput == null ? "" : ", tables to " + _playerOutput);
    }

    /// <summary>The input of the next tick: the controller's while it plays (and the frame's own commands are dropped),
    /// the frame's once it has stopped; with either, what the computer keepers decided after the last tick.</summary>
    private InputFrame TickInput(in FrameTicks ticks, int index)
    {
        if (_watched == null || !_watched.Playing)
        {
            return _computers!.TakeInput(ticks.InputFor(index));
        }

        if (index == 0 && ticks.FirstInput.Commands != null)
        {
            DropOwnerCommands(ticks.FirstInput);
        }

        InputFrame input = _watched.TakeInput();
        if (_watched.LastInput.Count > 0)
        {
            PlayerHandMarks.Describe(_watched.LastInput, _simulation!.World, _newHandMarks);
        }

        return _computers!.TakeInput(input, controlled: true);
    }

    /// <summary>After each tick, the computer keepers and the controller decide the next one's input.</summary>
    private void TickCompleted()
    {
        _computers!.Completed(_simulation!);
        if (_watched == null)
        {
            return;
        }

        bool playing = _watched.Playing;
        _watched.Completed(_simulation!);
        if (playing && !_watched.Playing)
        {
            GD.Print("DK2.Godot campaign player: stopped at tick ", _simulation!.World.CurrentTick.Value.ToString(CultureInfo.InvariantCulture),
                ": ", _watched.Ended);
            WriteCampaignPlayerTables();
        }
    }

    private void DropOwnerCommands(InputFrame owner)
    {
        foreach (PlayerCommand command in owner.All)
        {
            if (_ownerCommandsDropped++ < 8)
            {
                GD.Print("DK2.Godot campaign player: dropped the watcher's ", command.GetType().Name, "; the controller plays this keeper.");
            }
        }
    }

    /// <summary>The overlay's frame: the thinking text when a decision came in (or the tick moved, four times a second at
    /// most), and the hand marks placed under this frame's camera.</summary>
    private void UpdateCampaignPlayerOverlay(long milliseconds)
    {
        if (_playerOverlay == null || _thinking == null || _watched == null || _world == null)
        {
            return;
        }

        foreach (PlayerHandMark mark in _newHandMarks)
        {
            _handMarks.Add((mark, milliseconds));
        }

        _newHandMarks.Clear();
        int kept = 0;
        for (int i = 0; i < _handMarks.Count; i++)
        {
            if (milliseconds - _handMarks[i].Shown <= HandMarkMilliseconds)
            {
                _handMarks[kept++] = _handMarks[i];
            }
        }

        _handMarks.RemoveRange(kept, _handMarks.Count - kept);
        if (!_playerOverlay.Shown)
        {
            return;
        }

        if (_playerOverlay.WantsText(_thinking.Update(), milliseconds))
        {
            _playerOverlay.SetText(_thinking.Describe(_simulation!.World.CurrentTick, _watched.Ended));
        }

        _playerOverlay.BeginMarks();
        foreach ((PlayerHandMark mark, long shown) in _handMarks)
        {
            if (_world.TryTileScreenPoint(mark.Tile, out Vector2 at))
            {
                _playerOverlay.AddMark(mark.Kind, at, 1f - (milliseconds - shown) / (float)HandMarkMilliseconds);
            }
        }

        _playerOverlay.EndMarks();
    }

    /// <summary>Writes the run's tables (the harness's <c>player-*.tsv</c>, <c>player-map.txt</c> and <c>hashes.tsv</c>) to
    /// the <c>--player-out</c> folder, once: when the controller stops, or when the level is left.</summary>
    private void WriteCampaignPlayerTables()
    {
        if (_watched == null || _playerOutput == null)
        {
            return;
        }

        string directory = _playerOutput;
        _playerOutput = null;
        try
        {
            if (Directory.Exists(directory) || File.Exists(directory))
            {
                throw new IOException($"'{directory}' exists; evidence is never overwritten.");
            }

            PlayerRunCoordinator player = _watched.Coordinator;
            PlayerRunTables.Write(directory, player.Decisions);
            player.Diagnostics.Write(directory, player.Decisions);
            player.Diagnostics.WriteMap(directory, player.LastObservation);
            var hashes = new StringBuilder();
            for (int i = 0; i < _watched.Hashes.Count; i++)
            {
                // As the harness's File.WriteAllLines writes it, so the two files compare byte for byte.
                hashes.Append(CultureInfo.InvariantCulture, $"{i}\t{_watched.Hashes[i]:x16}").Append(System.Environment.NewLine);
            }

            PlayerRunTables.WriteNew(Path.Combine(directory, "hashes.tsv"), Encoding.UTF8.GetBytes(hashes.ToString()));
            GD.Print("DK2.Godot campaign player: wrote ", player.Decisions.Count.ToString(CultureInfo.InvariantCulture), " decisions and ",
                _watched.Hashes.Count.ToString(CultureInfo.InvariantCulture), " hashes to ", directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushError("DK2.Godot campaign player: the tables could not be written: ", ex.Message);
        }
    }

    /// <summary>Leaving the level ends the run and writes what it has.</summary>
    private void CloseCampaignPlayer()
    {
        if (_watched == null)
        {
            return;
        }

        _watched.Finish();
        WriteCampaignPlayerTables();
        _watched = null;
        _thinking = null;
        _playerOverlay = null;
        _ownerCommandsDropped = 0;
    }
}
