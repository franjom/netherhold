// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Players;

namespace DK2.PlayerRuns;

/// <summary>A controlled-player run (campaign player plan, task 4). Limits are test policy, not
/// DK2 rules; task 6 exposes them on the command line.</summary>
public sealed record PlayerRunOptions
{
    public PlayerRunOptions(IPlayerController controller, PlayerId player, PlayerRunId runId)
    {
        Controller = controller ?? throw new ArgumentNullException(nameof(controller));
        if (!runId.IsValid)
        {
            throw new ArgumentException("A player run needs a run id.", nameof(runId));
        }

        Player = player;
        RunId = runId;
    }

    public IPlayerController Controller { get; }
    public PlayerId Player { get; }
    public PlayerRunId RunId { get; }

    /// <summary>The run stops after this many ticks even if the scenario lasts longer.</summary>
    public int MaxTicks { get; init; } = 14400;

    /// <summary>A decision may advance at most this many ticks.</summary>
    public int MaxAdvanceTicks { get; init; } = 40;

    /// <summary>While the player possesses a creature a decision may advance at most this many ticks (a turn each): the
    /// first-person view is steered and fired turn by turn, so the controller is asked often. A longer advance is
    /// shortened to it, not refused; a possession that begins in a long advance cuts it short.</summary>
    public int PossessedMaxAdvanceTicks { get; init; } = DefaultPossessedMaxAdvanceTicks;

    public const int DefaultPossessedMaxAdvanceTicks = 2;

    /// <summary>Ticks simulated after a win, with no decisions, for the Horned Reaper finale to reach
    /// the gem; 0 skips it.</summary>
    public int FinaleTicks { get; init; } = 400;

    public PlayerSessionLimits Limits { get; init; } = new PlayerSessionLimits();

    /// <summary>Asked after every tick; a reason stops the run as cancelled (the host's wall-time or
    /// output budget). Null never stops it.</summary>
    public Func<string?>? StopRequested { get; init; }

    /// <summary>Called with the world and each observation before the controller sees it: for an authoring
    /// tool (<c>playbook-available</c>) reading what the level offers, never for a player. Null for none.</summary>
    public Action<WorldState, PlayerObservation>? Observed { get; init; }

    /// <summary>A controller's name for the journal; the controller's type name by default.</summary>
    public string ControllerName
    {
        get
        {
            return Controller.GetType().FullName ?? Controller.GetType().Name;
        }
    }

    internal void Validate()
    {
        if (MaxTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxTicks));
        }

        if (MaxAdvanceTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxAdvanceTicks));
        }

        if (FinaleTicks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(FinaleTicks));
        }

        if (PossessedMaxAdvanceTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(PossessedMaxAdvanceTicks));
        }
    }
}

/// <summary>Why a player run stopped.</summary>
public enum PlayerRunStop : byte
{
    /// <summary>Still running, or the scenario's duration or the tick limit ended it with no result.</summary>
    None,
    Won,
    Defeated,
    ControllerLimited,
    Cancelled,
}

/// <summary>What the post-win window saw of the Horned Reaper finale.</summary>
public enum PlayerFinaleCoverage : byte
{
    /// <summary>No win, or the window was 0.</summary>
    Unchecked,
    /// <summary>The Reaper picked up the gem (<see cref="PlayerRunCoordinator.FinalePickupTick"/>).</summary>
    ReachedPickup,
    /// <summary>The window ended first: a suspected anomaly, not a defeat.</summary>
    NotReached,
    /// <summary>The level has no Portal Gem for the Reaper to fetch (Levels 10, 11A-C, 12, 13, 17:
    /// campaign-win-sequence.md §2), or the finale never began for this player.</summary>
    NotApplicable,
    /// <summary>The run's tick budget ended the window first; the win stands, the finale is unchecked.</summary>
    CutShort,
}

/// <summary>One decision, for the run's decision log.</summary>
public sealed record PlayerDecisionRecord(GameTick Tick, PlayerRevision Revision, int AdvanceTicks, string Reason,
    IReadOnlyList<PlayerRequest> Requests, IReadOnlyList<PlayerReceipt> Receipts, int Commands)
{
    /// <summary>The controller's own account of the decision (diagnostics; see <see cref="PlayerDecision.Thoughts"/>).</summary>
    public IReadOnlyList<PlayerThought> Thoughts { get; init; } = [];

    /// <summary>The numbers the controller decided on (diagnostics; see <see cref="PlayerDecision.Beliefs"/>).</summary>
    public IReadOnlyList<PlayerBelief> Beliefs { get; init; } = [];
}

/// <summary>
/// Drives one controlled player inside its host's single tick loop (the harness's ScenarioRunner, the Godot adapter's
/// watched run through <see cref="WatchedPlayerRun"/>). After each
/// completed tick it watches the player's own result; when the controller's advance has run out it
/// captures an observation, asks for a decision, submits the requests and drains the admitted
/// commands for the next input frame (a decision after input tick t sees stamp t+1 and its commands
/// enter frame t+1). After a win it stops deciding, refuses everything, and simulates the finale
/// window; a defeat or a controller limitation stops the run at once. A controller that throws or
/// returns nothing is a controller limitation, never an engine failure. Replay never creates one.
/// Not thread-safe: the host's loop calls it serially, <see cref="Cancel"/> included.
/// </summary>
public sealed class PlayerRunCoordinator
{
    private readonly PlayerRunOptions _options;
    private readonly PlayerObservationBuilder _builder;
    private readonly PlayerSession _session;
    private readonly List<PlayerDecisionRecord> _decisions = [];
    private readonly PlayerRunDiagnostics _diagnostics;
    private long _revision, _nextActionId = 1;
    private long _nextDecisionTick;
    private long _finaleEndTick = -1;
    private readonly List<PlayerCommand> _clientCommands = [];

    public PlayerRunCoordinator(GameDatabase database, PlayerRunOptions options)
    {
        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        _options = options ?? throw new ArgumentNullException(nameof(options));
        options.Validate();
        _builder = new PlayerObservationBuilder(database, options.Player);
        _diagnostics = new PlayerRunDiagnostics(database, options.Player);
        _session = new PlayerSession(options.RunId, options.Player, new PlayerActionAdapter(database, options.Player), options.Limits);
        _builder.PossessionClient = _session.Possession;
    }

    public PlayerRunOptions Options
    {
        get
        {
            return _options;
        }
    }

    public PlayerSession Session
    {
        get
        {
            return _session;
        }
    }

    public IReadOnlyList<PlayerDecisionRecord> Decisions
    {
        get
        {
            return _decisions;
        }
    }

    /// <summary>The host's privileged view of the run (ground truth beside what the controller saw).</summary>
    public PlayerRunDiagnostics Diagnostics
    {
        get
        {
            return _diagnostics;
        }
    }

    /// <summary>The journal header key that marks a player run (<see cref="JournalKeys"/>).</summary>
    public const string PlayerRunSchemaKey = "player.run.schema";

    public PlayerRunStop Stop { get; private set; }
    public bool Stopped
    {
        get
        {
            return Stop != PlayerRunStop.None;
        }
    }

    /// <summary>The controller limitation that stopped the run, if one did.</summary>
    public string? Limitation { get; private set; }
    /// <summary>The input tick whose completion showed the player's result, if it ended.</summary>
    public GameTick? ResultTick { get; private set; }
    public PlayerFinaleCoverage Finale { get; private set; }
    public GameTick? FinalePickupTick { get; private set; }

    /// <summary>The last observation the controller was given, for the verdict's development summary.</summary>
    public PlayerObservation? LastObservation { get; private set; }

    private int _eventsRead;
    private Func<int, string?>? _line;

    /// <summary>Gives the observation the level's briefing and the level string table its Mentor lines are read from
    /// (schema 11); a scenario map has neither.</summary>
    public void Brief(PlayerBriefing? briefing, Func<int, string?>? line)
    {
        _builder.Briefing = briefing;
        _line = line;
    }

    /// <summary>Hears the scripted Mentor lines among the events the simulation emitted since the last call.</summary>
    public void Hear(IReadOnlyList<SimEvent> events)
    {
        foreach (PlayerSpeech speech in SpeechesFor(events, ref _eventsRead, _options.Player, _line))
        {
            _builder.Hear(speech);
        }
    }

    /// <summary>The Mentor lines among <paramref name="events"/> from index <paramref name="read"/> on, which it advances
    /// past them: a Speech request to <paramref name="player"/> (as the viewer's director takes it; a MentorSpeech is a
    /// sound with no subtitle), its line the request's value minus one, as the subtitles read it. Lines are heard in full,
    /// one after another: a later line does not cut an earlier one off (owner, 2026-11-18).</summary>
    public static List<PlayerSpeech> SpeechesFor(IReadOnlyList<SimEvent> events, ref int read, PlayerId player, Func<int, string?>? line)
    {
        var heard = new List<PlayerSpeech>();
        for (; read < events.Count; read++)
        {
            if (events[read].ScriptedView is { Kind: ScriptedViewKind.Speech } request && request.Player == player)
        {
                heard.Add(new PlayerSpeech(events[read].Tick, request.Value - 1, line?.Invoke(request.Value - 1)));
            }
        }

        return heard;
    }

    /// <summary>Called after input tick <paramref name="completedTick"/> completed. Returns the
    /// commands for the next input frame; with <paramref name="anotherTick"/> false it only records the
    /// result, since no frame follows to carry a decision.</summary>
    public IReadOnlyList<PlayerCommand> AfterTick(WorldState world, GameTick completedTick, bool anotherTick = true)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (Stopped)
        {
            return [];
        }

        _diagnostics.AfterTick(world, completedTick);
        ref readonly PlayerState player = ref world.Player(_options.Player);
        // A result already in the world comes first: a budget stop on the winning tick keeps the win.
        if (_finaleEndTick < 0 && player.Status == PlayerStatus.Playing && _options.StopRequested?.Invoke() is string why)
        {
            Limitation = why;
            Cancel();
            return [];
        }

        if (_finaleEndTick >= 0)
        {
            if (_options.StopRequested?.Invoke() is string late)
        {
                Limitation = late;
                Cancel();
                return [];
            }
            return FinaleTick(player, completedTick);
        }
        if (player.Status != PlayerStatus.Playing)
        {
            ResultTick = completedTick;
            _session.Cancel();
            if (player.Status != PlayerStatus.Won)
        {
                return Halt(PlayerRunStop.Defeated);
            }

            if (_options.FinaleTicks == 0)
        {
                return Halt(PlayerRunStop.Won);
            }

            _finaleEndTick = completedTick.Value + _options.FinaleTicks;
            return FinaleTick(player, completedTick);
        }

        if (!anotherTick)
        {
            return [];
        }
        // A possession that began inside a long advance: ask again within the possessed advance.
        bool possessing = player.PossessedCreatureId != 0;
        if (possessing && _nextDecisionTick > completedTick.Value + _options.PossessedMaxAdvanceTicks)
        {
            _nextDecisionTick = completedTick.Value + _options.PossessedMaxAdvanceTicks;
        }

        IReadOnlyList<PlayerCommand> decided = completedTick.Value < _nextDecisionTick ? [] : Decide(world, completedTick);
        if (Stopped)
        {
            return decided;
        }

        // The possessing client runs its turn every tick, decision or not: the once-a-turn pose, then the Fire its frames
        // made. It follows the decision, so a steer or attack just decided acts this turn; its commands lead the frame,
        // as the pose does in FrameDriver.TakeTicks.
        _clientCommands.Clear();
        _session.Possession.Tick(world, _clientCommands);
        if (_clientCommands.Count == 0)
        {
            return decided;
        }

        foreach (PlayerCommand command in _clientCommands)
        {
            if (!HumanCommandPolicy.AllowsInPlay(command))
        {
                throw new InvalidOperationException($"{command.GetType().Name} is not a command a human issues in play.");
            }
        }

        var frame = new List<PlayerCommand>(_clientCommands.Count + decided.Count);
        frame.AddRange(_clientCommands);
        frame.AddRange(decided);
        return frame;
    }

    /// <summary>Ends the run when the loop does: a win whose finale window was still open stands as
    /// Won (<see cref="PlayerFinaleCoverage.CutShort"/>); a run that reached its tick budget without a
    /// result keeps <see cref="PlayerRunStop.None"/>. Anything queued is withdrawn.</summary>
    public IReadOnlyList<PlayerReceipt> Finish()
    {
        if (!Stopped && _finaleEndTick >= 0)
        {
            CutFinaleShort();
        }

        return _session.Cancel();
    }

    /// <summary>Stops the run on an outside request (task 6's cancel control). A win already shown
    /// stands; the finale is then cut short.</summary>
    public IReadOnlyList<PlayerReceipt> Cancel()
    {
        if (!Stopped)
        {
            if (_finaleEndTick >= 0)
        {
                CutFinaleShort();
            }
            else
        {
                Stop = PlayerRunStop.Cancelled;
            }
        }
        return _session.Cancel();
    }

    private void CutFinaleShort()
    {
        Finale = PlayerFinaleCoverage.CutShort;
        Stop = PlayerRunStop.Won;
    }

    private IReadOnlyList<PlayerCommand> Decide(WorldState world, GameTick completedTick)
    {
        var stamp = new PlayerStamp(_options.RunId, _options.Player, world.CurrentTick, new PlayerRevision(++_revision));
        PlayerObservationCapture capture = _builder.Capture(world, stamp, _session.TakeReceipts());
        _session.Observe(capture);
        LastObservation = capture.Observation;
        _diagnostics.Observe(capture.Observation);
        _options.Observed?.Invoke(world, capture.Observation);

        PlayerDecision? decision;
        try { decision = _options.Controller.Decide(capture.Observation); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Limit($"the controller threw {ex.GetType().Name}: {ex.Message}");
        }
        if (decision is null)
        {
            return Limit("the controller returned no decision");
        }

        if (decision.IsLimitation)
        {
            return Limit(decision.Reason);
        }

        if (decision.AdvanceTicks > _options.MaxAdvanceTicks)
        {
            return Limit($"advance of {decision.AdvanceTicks} ticks exceeds {_options.MaxAdvanceTicks}");
        }

        if (decision.Actions.Count > _options.Limits.MaxRequestsPerObservation)
        {
            return Limit($"{decision.Actions.Count} actions in one decision exceed {_options.Limits.MaxRequestsPerObservation}");
        }

        var requests = new PlayerRequest[decision.Actions.Count];
        var receipts = new PlayerReceipt[requests.Length];
        for (int i = 0; i < requests.Length; i++)
        {
            requests[i] = new PlayerRequest(stamp, new PlayerActionId(_nextActionId++), decision.Actions[i]);
            receipts[i] = _session.Submit(requests[i]);
        }
        // Commands built from this observation enter the very next frame (task 3's contract).
        IReadOnlyList<PlayerCommand> commands = _session.Drain(world.CurrentTick);
        // The log keeps each request's receipt as the session now holds it (Submitted, with its frame).
        for (int i = 0; i < receipts.Length; i++)
        {
            if (_session.TryGetReceipt(requests[i].Id, out PlayerReceipt held))
        {
                receipts[i] = held;
            }
        }
        // A possessed view is steered turn by turn: the advance is shortened, and the log keeps what ran.
        int advance = capture.Observation.Possession is null ? decision.AdvanceTicks
            : Math.Min(decision.AdvanceTicks, _options.PossessedMaxAdvanceTicks);
        _decisions.Add(new PlayerDecisionRecord(stamp.Tick, stamp.Revision, advance, decision.Reason,
            requests, receipts, commands.Count) { Thoughts = decision.Thoughts, Beliefs = decision.Beliefs });
        _nextDecisionTick = completedTick.Value + advance;
        return commands;
    }

    private IReadOnlyList<PlayerCommand> FinaleTick(in PlayerState player, GameTick completedTick)
    {
        PlayerFinale finale = player.Finale;
        if (finale.PickupTick > 0)
        {
            Finale = PlayerFinaleCoverage.ReachedPickup;
            FinalePickupTick = new GameTick(finale.PickupTick);
            return Halt(PlayerRunStop.Won);
        }
        // The finale begins on the verdict's own tick (FinaleRules.OnVerdict); with no gem it never
        // records one, and no Reaper will come for it.
        if (finale.GemObjectId == 0)
        {
            Finale = PlayerFinaleCoverage.NotApplicable;
            return Halt(PlayerRunStop.Won);
        }
        if (completedTick.Value >= _finaleEndTick)
        {
            Finale = PlayerFinaleCoverage.NotReached;
            return Halt(PlayerRunStop.Won);
        }
        return [];
    }

    private IReadOnlyList<PlayerCommand> Limit(string why)
    {
        Limitation = why;
        _session.Cancel();
        return Halt(PlayerRunStop.ControllerLimited);
    }

    private IReadOnlyList<PlayerCommand> Halt(PlayerRunStop stop)
    {
        Stop = stop;
        return [];
    }

    /// <summary>The journal's end reason: "completed" only for a win (task 4), so a replay or a
    /// listing can never take another outcome for a pass.</summary>
    public string EndReason(int ticksRun)
    {
        return Stop switch
        {
            PlayerRunStop.Won => "completed",
            PlayerRunStop.Defeated => "player:defeated",
            PlayerRunStop.ControllerLimited => $"player:controller-limited: {Limitation}",
            PlayerRunStop.Cancelled => Limitation is null ? "player:cancelled" : $"player:cancelled: {Limitation}",
            _ => string.Create(CultureInfo.InvariantCulture, $"player:no-result after {ticksRun} ticks"),
        };
    }

    /// <summary>Additive journal header keys describing this run (the scenario's keys stay as they are).</summary>
    public IReadOnlyDictionary<string, string> JournalKeys()
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PlayerRunSchemaKey] = "1",
            ["player.run.id"] = _options.RunId.Value,
            ["player.id"] = _options.Player.ToString(),
            ["player.controller"] = _options.ControllerName,
            ["player.observation.schema"] = PlayerObservation.SchemaVersion.ToString(CultureInfo.InvariantCulture),
            ["player.visibility"] = "human view: WorldView fog gate, input targets, own HUD and messages",
            ["player.limits"] = string.Create(CultureInfo.InvariantCulture,
                $"max_ticks={_options.MaxTicks};max_advance={_options.MaxAdvanceTicks};possessed_max_advance={_options.PossessedMaxAdvanceTicks};finale_ticks={_options.FinaleTicks};" +
                $"requests_per_decision={_options.Limits.MaxRequestsPerObservation};max_actions={_options.Limits.MaxAdmittedActions}"),
            ["player.pacing"] = "headless: the simulation waits at completed ticks for each decision",
            ["player.possession.client"] = string.Create(CultureInfo.InvariantCulture,
                $"PlayerPossessionDriver: {PlayerPossessionDriver.FramesPerTurn} frames of the real first-person step per turn, one pose per turn"),
        };
    }
}
