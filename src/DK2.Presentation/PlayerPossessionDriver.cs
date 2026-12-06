// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Data.Settings;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Steering;

namespace DK2.Presentation;

/// <summary>What a possession order asks of the client (schema 13).</summary>
public enum PossessionOrderKind : byte { Steer, Stop, Attack }

/// <summary>A possession action as the client driver takes it: the keys to hold or the attack to make. The adapter
/// builds it from <see cref="DK2.Simulation.Players.PlayerAction"/>; it names no command, because the commands come from
/// the first-person step (<see cref="PossessionSession"/>).</summary>
public readonly record struct PossessionOrder(PossessionOrderKind Kind, TilePos Target = default, bool Run = false,
    bool Melee = true, int Slot = 0);

/// <summary>
/// The possessing client of a controlled player, which has no frames (campaign player plan, schema 13). In DK2 the client
/// moves the possessed creature: it holds keys, turns with the mouse and posts the creature's pose once a turn
/// (<c>0x004039A0</c>). This runs the real <see cref="PossessionSession"/> over synthetic input: each turn it takes
/// <see cref="FramesPerTurn"/> frames of <see cref="TurnMilliseconds"/> / <see cref="FramesPerTurn"/>, in each of which the
/// held order becomes the keys and mouse delta a person would give (turn toward the tile, hold Forward and Run; select the
/// attack, face the target, press Fire), and the session's movement step, collision, speed and Fire do the rest. The
/// camera's 2000 ms fly into the creature holds the step, the pose and Fire as it does for a person: no order acts until
/// it lands. Remake choices: the look turns at most <see cref="MaxLookPerFrame"/> mouse units a frame, so a half turn
/// takes one turn; an order stays held until replaced, until its steer arrives, or until the possession ends.
/// Main thread only, serial with the simulation (it reads the completed world).
/// </summary>
public sealed class PlayerPossessionDriver
{
    public const int TurnMilliseconds = 1000 / SimulationTiming.TicksPerSecond;
    public const int FramesPerTurn = 8;

    /// <summary>The most mouse units one frame turns the look; one unit is two angle units (2048 to a turn).</summary>
    public const int MaxLookPerFrame = 64;

    /// <summary>Forward is held only within this yaw error of the target (a quarter of a half turn).</summary>
    private const int ForwardCone = 0x100;

    /// <summary>An attack fires once yaw and pitch are within these of the target.</summary>
    private const int YawTolerance = 24, PitchTolerance = 24;

    /// <summary>An attack that cannot line up (a frozen creature) is dropped after two turns of frames.</summary>
    private const int AttackFrameBudget = 2 * FramesPerTurn;

    private readonly GameDatabase _database;
    private readonly PlayerId _player;
    private readonly PossessionSession _session;
    private readonly GameSettings _settings = new GameSettings();
    private readonly List<PlayerCommand> _commands = [];
    private readonly List<SoundRequest> _sounds = [];
    private readonly Func<KeyScanCode, bool> _held;
    private readonly int _forwardScan, _runScan, _meleeScan;
    private readonly int[] _spellScans = new int[3];
    private long _clock;
    private int _enteredId;
    private TilePos? _steer;
    private bool _run;
    private PossessionOrder? _attack;
    private int _attackFrames;
    private bool _forward, _running;
    private int _selectScan;
    private bool _selectHeldLast;

    public PlayerPossessionDriver(GameDatabase database, PlayerId player)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _player = player;
        _session = new PossessionSession(database, null);
        _held = IsHeld;
        _forwardScan = DefaultKeyBindings.Get(GameAction.ScrollUp).ScanCode;
        _runScan = DefaultKeyBindings.Get(GameAction.Run).ScanCode;
        _meleeScan = DefaultKeyBindings.Get(GameAction.Melee).ScanCode;
        _spellScans[0] = DefaultKeyBindings.Get(GameAction.Spell1).ScanCode;
        _spellScans[1] = DefaultKeyBindings.Get(GameAction.Spell2).ScanCode;
        _spellScans[2] = DefaultKeyBindings.Get(GameAction.Spell3).ScanCode;
    }

    public PlayerId Player
    {
        get
        {
            return _player;
        }
    }

    /// <summary>The possession session the frames run through (its view is the creature's eye).</summary>
    public PossessionSession Session
    {
        get
        {
            return _session;
        }
    }

    /// <summary>The client is possessing and its camera has landed: the keys, the pose and Fire act.</summary>
    public bool Settled
    {
        get
        {
            return _session.Possessing && !_session.Flight.Active;
        }
    }

    /// <summary>Melee is the selected attack (a possession starts on it).</summary>
    public bool MeleeSelected
    {
        get
        {
            return _session.Controls.Melee;
        }
    }

    /// <summary>The selected spell slot, meaningful when <see cref="MeleeSelected"/> is false.</summary>
    public int SelectedSlot
    {
        get
        {
            return _session.Controls.Slot;
        }
    }

    /// <summary>The tile a held steer heads for, or null.</summary>
    public TilePos? Steering
    {
        get
        {
            return _steer;
        }
    }

    /// <summary>Takes an order: a steer or a stop replaces the held keys, an attack replaces a pending attack.
    /// The adapter only builds orders the observation offered.</summary>
    public void Accept(in PossessionOrder order)
    {
        switch (order.Kind)
        {
            // Each order replaces what was held, as the doc of the actions says: a strike is made standing still, so the
            // pose that follows it keeps the creature's heading on the target (InReach tests the creature's heading).
            case PossessionOrderKind.Steer:
                _steer = order.Target;
                _run = order.Run;
                _attack = null;
                break;
            case PossessionOrderKind.Stop:
                _steer = null;
                _run = false;
                _attack = null;
                break;
            case PossessionOrderKind.Attack:
                _attack = order;
                _attackFrames = 0;
                _steer = null;
                _run = false;
                break;
        }
    }

    /// <summary>One turn's frames against the completed <paramref name="world"/>. Appends to
    /// <paramref name="into"/> what the client sends the turn: the once-a-turn pose first (none while the camera flies in
    /// or when not possessing), then the commands the frames made (Fire).</summary>
    public void Tick(WorldState world, ICollection<PlayerCommand> into)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (into is null)
        {
            throw new ArgumentNullException(nameof(into));
        }

        _clock += TurnMilliseconds;
        int id = world.Player(_player).PossessedCreatureId;
        CreatureState? creature = id != 0 ? world.CreatureById(id) : null;
        if (creature is null || creature.OwnerPlayerId != _player)
        {
            if (_session.Possessing || _enteredId != 0)
            {
                End(world);
            }

            return;
        }

        _commands.Clear();
        _sounds.Clear();
        if (!_session.Possessing || _enteredId != id)
        {
            // Entering: the camera flies in, and the step, the pose and Fire wait for it (possession-client.md section 6).
            _session.Update(world, _player, Frame(allowed: false, _clock, default, false), null, default, _commands, _sounds);
            _session.Flight.Start(default, default, _clock);
            _enteredId = id;
            _steer = null;
            _attack = null;
            _run = false;
        }

        for (int frame = 0; frame < FramesPerTurn; frame++)
        {
            long clock = _clock + frame * TurnMilliseconds / FramesPerTurn;
            Vector2 pointer = default;
            bool primary = false;
            _forward = _running = false;
            _selectScan = 0;
            if (!_session.Flight.Active && _session.Possessing)
            {
                Decide(world, ref pointer, ref primary);
            }

            _session.Update(world, _player,
                Frame(allowed: true, clock, pointer, primary), null, default, _commands, _sounds);
            if (!_session.Possessing)
            {
                break;
            }
        }

        // The pose goes first among the commands handed to a turn (FrameDriver.TakeTicks).
        if (_session.TurnPose(_player) is PlayerCommand pose)
        {
            into.Add(pose);
        }

        foreach (PlayerCommand command in _commands)
        {
            into.Add(command);
        }

        _commands.Clear();
        _sounds.Clear();
    }

    private void End(WorldState world)
    {
        _session.Update(world, _player, Frame(allowed: false, _clock, default, false), null, default, _commands, _sounds);
        _commands.Clear();
        _sounds.Clear();
        _enteredId = 0;
        _steer = null;
        _attack = null;
        _run = false;
    }

    private PossessionInput Frame(bool allowed, long clock, Vector2 pointer, bool primary)
    {
        return new PossessionInput(allowed, clock, allowed ? (double)TurnMilliseconds / FramesPerTurn : 0, pointer, primary, false,
            new GameBindingInput(_settings, KeyModifiers.None, _held, _ => false), 10, false);
    }

    private bool IsHeld(KeyScanCode code)
    {
        return code.Value != 0 && ((_forward && code.Value == _forwardScan) || (_running && code.Value == _runScan)
            || (_selectScan != 0 && code.Value == _selectScan));
    }

    /// <summary>One frame's keys and mouse from the held order, read off the view as a person reads the screen.</summary>
    private void Decide(WorldState world, ref Vector2 pointer, ref bool primary)
    {
        PossessionView view = _session.View;
        if (_attack is PossessionOrder attack)
        {
            if (++_attackFrames > AttackFrameBudget)
            {
                _attack = null;
                return;
            }
            PossessionControls controls = _session.Controls;
            bool selected = attack.Melee ? controls.Melee : !controls.Melee && controls.Slot == attack.Slot;
            if (!selected)
            {
                // A key press is an edge: hold it a frame, release it the next, and look again.
                int scan = attack.Melee ? _meleeScan : _spellScans[Math.Clamp(attack.Slot, 0, 2)];
                _selectScan = _selectHeldLast ? 0 : scan;
            }
            _selectHeldLast = _selectScan != 0;

            int cx = CreatureState.CentreOf(attack.Target.X), cy = CreatureState.CentreOf(attack.Target.Y);
            int yawError = YawError(view, cx, cy);
            int pitchError = PitchWanted(world, view, cx, cy) - view.Pitch;
            if (selected && Math.Abs(yawError) <= YawTolerance && Math.Abs(pitchError) <= PitchTolerance)
            {
                primary = true;
                _attack = null;
                return;
            }
            pointer = new Vector2(Math.Clamp(yawError / 2, -MaxLookPerFrame, MaxLookPerFrame),
                -Math.Clamp(pitchError / 2, -MaxLookPerFrame, MaxLookPerFrame));
            return;
        }

        if (_steer is not TilePos steer)
        {
            return;
        }

        if (view.X >> 12 == steer.X && view.Y >> 12 == steer.Y)
        {
            _steer = null;
            _run = false;
            return;
        }
        int error = YawError(view, CreatureState.CentreOf(steer.X), CreatureState.CentreOf(steer.Y));
        int turn = Math.Clamp(error / 2, -MaxLookPerFrame, MaxLookPerFrame);
        pointer = new Vector2(turn, 0);
        _forward = Math.Abs(error - turn * 2) <= ForwardCone;
        _running = _forward && _run;
    }

    /// <summary>The yaw change (-1024..1024) that faces the point from the view, the way <c>Bearing</c> reads a
    /// heading; zero on the point itself.</summary>
    private static int YawError(PossessionView view, int x, int y)
    {
        int want = Bearing.Of(x - view.X, y - view.Y) & Bearing.Mask;
        int error = (want - view.Yaw) & Bearing.Mask;
        return error > Bearing.HalfTurn ? error - Bearing.Turn : error;
    }

    /// <summary>The pitch that aims at the target tile's floor from the view's own floor: the horizon on level ground,
    /// raised or lowered for a step up or down, inside the view's limits.</summary>
    private int PitchWanted(WorldState world, PossessionView view, int x, int y)
    {
        int rise = FloorHeightRules.At(world, _database, x, y) - FloorHeightRules.At(world, _database, view.X, view.Y);
        long dx = x - view.X, dy = y - view.Y;
        int run = (int)Math.Min(int.MaxValue, (long)Math.Sqrt(dx * dx + dy * dy));
        int pitch = run == 0 ? PossessionView.Horizon : Bearing.Of(run, rise);
        return Math.Clamp(pitch, PossessionView.MinPitch, PossessionView.MaxPitch);
    }
}
