// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Data.Campaign;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>One frame's inputs to <see cref="CampaignResultFlow.Update"/>, read by the adapter: the viewer, whether the
/// scripted camera path plays, the wall clock in milliseconds, the speech state the win screen waits on (null with
/// speech audio off or no player) and the Space and Escape presses of this frame. <paramref name="SpaceTaken"/>: the
/// player is in first person or typing in a text field, where Space does not leave a level played on (0x00405309, 0x00405316).</summary>
public readonly record struct CampaignResultFrame(
    PlayerId Viewer, bool PathPlaying, double NowMilliseconds, bool? SpeechPlaying, bool SpacePressed, bool EscapePressed,
    bool SpaceTaken = false);

/// <summary>A campaign or MPD level started from the front end: its verdict and return to the front end. Each frame:
/// the carry, the statistics once per player in verdict order, the HUD's result state, the result once, nothing while a
/// camera path plays, a loss leaves, the win keys, then Space leaves. The adapter switches to the front end when
/// <see cref="Update"/> returns true.</summary>
public sealed class CampaignResultFlow
{
    private readonly SessionContext _context;
    private readonly CampaignProfileStore _profiles;
    private readonly Action _loadProfile;
    private readonly ClassicHudControls _hud;
    private readonly bool[] _statisticsRecorded = new bool[8];
    /// <summary>The player indices sampled this frame, reused so a frame allocates nothing.</summary>
    private readonly List<int> _sampled = new List<int>(8);

    /// <param name="loadProfile">Loads the live profile into <paramref name="profiles"/> as the adapter does it.</param>
    public CampaignResultFlow(SessionContext context, CampaignProfileStore profiles, Action loadProfile, ClassicHudControls hud)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _loadProfile = loadProfile ?? throw new ArgumentNullException(nameof(loadProfile));
        _hud = hud ?? throw new ArgumentNullException(nameof(hud));
    }

    /// <summary>The session's <see cref="SessionContext.LaunchedFromFrontEnd"/>: only such a level records a result here.</summary>
    public bool LaunchedFromFrontEnd
    {
        get
        {
            return _context.LaunchedFromFrontEnd;
        }
    }

    /// <summary>The level's ticks per game second, which the statistics' times are read in.</summary>
    public int LevelTicksPerSecond { get; set; }

    /// <summary>The win screen whose continue the win keys wait on; null for none.</summary>
    public WinScreen? WinScreen { get; set; }

    /// <summary>The verdict has been seen (and, with a played slot, written to the profile).</summary>
    public bool ResultRecorded { get; private set; }

    /// <summary>Escape asked to carry on playing and the win screen has not finished.</summary>
    public bool ContinueRequested { get; private set; }

    /// <summary>At level start, before the first turn: the profile and the played slot, the hidden lands' spell; a restored
    /// save counts its carry as written, and a fresh start brings the stored transfer creature in and clears it from the profile.</summary>
    public void Prepare(GameSimulation simulation, PlayerId viewer, bool resumed)
    {
        if (simulation is null)
        {
            throw new ArgumentNullException(nameof(simulation));
        }

        if (!_context.LaunchedFromFrontEnd)
        {
            return;
        }

        _loadProfile();
        if (_context.Mode == GameSessionMode.MyPetDungeon) { return; }
        _context.PlaySlotOf(_profiles.Profile!);
        // 0x0050C643: four secret levels won make the Chicken spell available, on a restored save too.
        SecretLevelRewardRules.Grant(simulation.World, viewer, _profiles.Profile!.SecretLevelsCompleted);
        if (resumed) { _context.CarryApplied = simulation.World.Carry; return; }
        if (_profiles.Profile!.TransferCreatureId == 0)
        {
            return;
        }
        // 0x0050C67D: the stored creature arrives before the first turn; both values clear whatever happens.
        TransferCreatureRules.Arrive(simulation, viewer, _profiles.Profile.TransferCreatureId, _profiles.Profile.TransferCreatureLevel);
        _profiles.Profile = _profiles.Profile with { TransferCreatureId = 0, TransferCreatureLevel = 0 };
        _profiles.Save();
    }

    /// <summary>0x004BE630's local-player arms when the verdict lands. A loss then leaves for the front end by itself
    /// (0x00403A52-0x00403AD0), a win with Space. The old
    /// runner's comment said Space posts action 1, whose world flag (+0x723B, 0x00510E90) ends the session; the code
    /// switches the session directly, and this keeps the code's behaviour.</summary>
    /// <returns>True when the adapter must switch to the front end now.</returns>
    public bool Update(WorldState world, GameDatabase database, in CampaignResultFrame frame, List<PlayerCommand> pending)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (!_context.LaunchedFromFrontEnd)
        {
            return PlayedOnLeaves(world, frame) || LossLeaves(world, frame);
        }

        if (_context.PlayedSlot != CampaignSlot.None)
        {
            _context.ApplyCarry(_profiles, world.Carry);
        }

        RecordLevelStatistics(world, database);
        byte status = world.Player(frame.Viewer).Status;
        bool ended = PlayerStatus.HasEnded(status);
        _hud.UpdateResult(new HudResultState(HasResult: ended), frame.PathPlaying ? CameraModeId.ScriptedPath : default);
        if (!ended)
        {
            return PlayedOnLeaves(world, frame);
        }

        if (!ResultRecorded && _context.Mode == GameSessionMode.MyPetDungeon)
        {
            if (PetDungeonLevelId.TryCreate(_profiles.Profile!.PetDungeonLevelNumber, out PetDungeonLevelId level)
                && string.Equals(_context.LevelName, level.LevelName, StringComparison.OrdinalIgnoreCase))
            {
                CampaignProfile result = PetDungeonProgression.RecordResult(_profiles.Profile, level, status == PlayerStatus.Won);
                if (!ReferenceEquals(result, _profiles.Profile)) { _profiles.Profile = result; _profiles.Save(); }
            }
        }
        else if (!ResultRecorded && _context.PlayedSlot != CampaignSlot.None)
        {
            _profiles.Profile = CampaignProgression.RecordResult(_profiles.Profile!, _context.PlayedSlot, won: status == PlayerStatus.Won);
            _profiles.Save();
        }
        ResultRecorded = true;
        if (PlayedOnLeaves(world, frame))
        {
            return true;
        }

        if (status != PlayerStatus.Won)
        {
            return LossLeaves(world, frame);
        }

        if (frame.PathPlaying || UpdateWinKeys(frame, pending))
        {
            return false;
        }

        return !ContinueRequested && frame.SpacePressed;
    }

    /// <summary>0x00403A52-0x00403AD0: outside multiplayer a result other than won posts the leave on the first frame without
    /// a camera path, however the level was started. A player who had won and carried on (0x00403A5E) waits for
    /// <see cref="PlayedOnLeaves"/> instead.</summary>
    private static bool LossLeaves(WorldState world, in CampaignResultFrame frame)
    {
        ref PlayerState player = ref world.Player(frame.Viewer);
        if (player.Status is PlayerStatus.Playing or PlayerStatus.Won || world.GameMode == GameMode.Multiplayer)
        {
            return false;
        }

        return (player.Finale.Flags & FinaleRules.Continued) == 0 && !frame.PathPlaying;
    }

    /// <summary>0x004052FC-0x00405348: a player who carried on after a result leaves with Space whatever the status, a
    /// camera path or not (the path's skip is later, 0x00405362).</summary>
    private static bool PlayedOnLeaves(WorldState world, in CampaignResultFrame frame)
    {
        return frame.SpacePressed && !frame.SpaceTaken && (world.Player(frame.Viewer).Finale.Flags & FinaleRules.Continued) != 0;
    }

    /// <summary>Text.str 1643, "Press SPACE to proceed": the won campaign level's line while a camera path plays, and on a
    /// secret level.</summary>
    public const uint ProceedTextId = 1643;

    /// <summary>Text.str 2901, "Press Space to go to Debriefing Screen or Escape to continue.": the won level's line.</summary>
    public const uint DebriefOrContinueTextId = 2901;

    /// <summary>The line under the result, or null while none shows; the adapter draws the win screen with it. A win follows
    /// <c>Interface_DrawOverlay</c> (<c>0x00404040</c>-<c>0x004041FB</c>): in the campaign (mode 1), <see cref="ProceedTextId"/>
    /// while a camera path plays (camera mode 0x12), nothing once Escape has asked to continue (<c>+0x109E</c>), otherwise
    /// <see cref="ProceedTextId"/> on a secret level (global <c>0x0075A661</c>) and <see cref="DebriefOrContinueTextId"/> on
    /// any other. A loss has none.</summary>
    /// <param name="text">Text.str by id; null, or a missing entry, gives the shipped English.</param>
    public string? Prompt(WorldState world, PlayerId viewer, bool pathPlaying, Func<uint, string?>? text = null)
    {
        if (!_context.LaunchedFromFrontEnd || !ResultRecorded)
        {
            return null;
        }

        byte status = (world ?? throw new ArgumentNullException(nameof(world))).Player(viewer).Status;
        if (status != PlayerStatus.Won)
        {
            return null;
        }

        if (pathPlaying || _profiles.Profile!.SecretLevelNumber != 0)
        {
            return text?.Invoke(ProceedTextId) ?? "Press SPACE to proceed";
        }

        return ContinueRequested ? null
            : text?.Invoke(DebriefOrContinueTextId) ?? "Press Space to go to Debriefing Screen or Escape to continue.";
    }

    /// <summary>Whether a spoken line's subtitle may show: until the player has a result, and always in My Pet Dungeon
    /// (<c>0x0040404F</c>-<c>0x00404060</c>). With a result DK2 draws the result's line there, or nothing.</summary>
    public static bool ShowsSubtitle(WorldState world, PlayerId viewer)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        return world.Player(viewer).Status == PlayerStatus.Playing || world.GameMode == GameMode.MyPetDungeon;
    }

    /// <summary>0x004BE630's shared tail for each player as its verdict is sampled, in verdict order (the turn it
    /// ended, then the player id).</summary>
    private void RecordLevelStatistics(WorldState world, GameDatabase database)
    {
        if (_context.PlayedSlot == CampaignSlot.None)
        {
            return;
        }

        _sampled.Clear();
        for (int i = 0; i < world.PlayerCount; i++)
        {
            ref PlayerState candidate = ref world.PlayerAtIndex(i);
            if (!candidate.Statistics.Sampled || candidate.PlayerId.Value >= _statisticsRecorded.Length
                || _statisticsRecorded[candidate.PlayerId.Value])
            {
                continue;
            }
            // A stable insertion by (StatusTick, PlayerId), as the old OrderBy/ThenBy sorted them.
            int at = _sampled.Count;
            while (at > 0 && Before(ref candidate, ref world.PlayerAtIndex(_sampled[at - 1])))
            {
                at--;
            }

            _sampled.Insert(at, i);
        }
        if (_sampled.Count == 0)
        {
            return;
        }

        foreach (int index in _sampled)
        {
            ref PlayerState player = ref world.PlayerAtIndex(index);
            _statisticsRecorded[player.PlayerId.Value] = true;
            LevelStatisticsBlock block = LevelStatisticsRules.Block(player, LevelTicksPerSecond);
            uint? rank = player.Status is PlayerStatus.Won or PlayerStatus.Lost
                ? KeeperRank.Compute(block, LevelStatisticsRules.NativeEndTurn(player.Statistics), LevelTicksPerSecond,
                    database[VariableTypeId.AverageTime], database[VariableTypeId.LevelRating])
                : (uint?)null;
            _profiles.Profile = CampaignProgression.RecordStatistics(_profiles.Profile!, player.PlayerId, block, _context.PlayedSlot, rank);
        }
        _profiles.Save();
    }

    private static bool Before(ref PlayerState a, ref PlayerState b)
    {
        return a.StatusTick.Value < b.StatusTick.Value || a.StatusTick.Value == b.StatusTick.Value && a.PlayerId.Value < b.PlayerId.Value;
    }

    /// <summary>The won campaign result's keys (<c>0x004054F0</c>) and the win screen's update (<c>0x0042C390</c>).
    /// Space leaves unless a continue is pending; Escape continues at once when the screen is done (or there is none) and
    /// always in My Pet Dungeon, else reveals the map and waits for it; on a secret level Escape does nothing. Returns true when the frame's keys
    /// were taken.</summary>
    private bool UpdateWinKeys(in CampaignResultFrame frame, List<PlayerCommand> pending)
    {
        PlayerId player = frame.Viewer;
        bool secret = _profiles.Profile!.SecretLevelNumber != 0;
        if (WinScreen != null && WinScreen.Update(frame.NowMilliseconds, frame.PathPlaying, ContinueRequested, frame.SpeechPlaying))
        {
            Continue(player, pending);
            return true;
        }
        if (secret || ContinueRequested || !frame.EscapePressed)
        {
            return false;
        }

        // Only the campaign (mode 1, 0x0040551E) tests the win screen; My Pet Dungeon's celebration never starts one.
        if (_context.Mode == GameSessionMode.MyPetDungeon || WinScreen == null || WinScreen.Started && WinScreen.Done)
        {
            // The done arm (0x004055E3): action 134 at 0x00405664, +0x13DA at 0x00405668, then action 75 at 0x00405697.
            Continue(player, pending);
            pending.Add(new RevealMapCommand(player));
        }
        else
        {
            // The waiting arm: action 75 only, and the continue waits for the screen (+0x109E bit 0x100000).
            pending.Add(new RevealMapCommand(player));
            ContinueRequested = true;
        }
        return true;
    }

    private void Continue(PlayerId player, List<PlayerCommand> pending)
    {
        pending.Add(new ContinueAfterResultCommand(player));
        WinScreen?.Close();
        ContinueRequested = false;
    }
}
