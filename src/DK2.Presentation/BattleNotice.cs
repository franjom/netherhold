// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art.Kmf;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>One of the two silent notices that fly to the Battle tab beside <see cref="BattleFlyIn"/>, at scale 0.15
/// shrinking to nothing: the Trap Alarm Rings (interface <c>+0x4DF5</c>, start <c>0x0042BFE0</c>), which stand at
/// (2400, 240) of 2560 × 1920 for 2 s and glide to the alarm button, and the Call to Arms tablet (<c>+0x4D7D</c>, start
/// <c>0x0042C1E0</c>), which leaves the new flag's place on the screen at once for the call's button.</summary>
/// <remarks>While one runs its next start is refused. Draw and step wait as the fly-in's do (the tail of
/// <c>0x0042C390</c>). Not mirrored, as there (ADR-0774): the detail gate and the camera-mode skip.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/battle-tab.md#5-the-fly-in-notice--strongly-inferred")]
public sealed class BattleNotice
{
    /// <summary>The reward item whose icon the call's tablet shows: 551 = (7 &lt;&lt; 12) / 52, Call to Arms.</summary>
    public const byte CallToArmsItem = 7;
    /// <summary><c>+0x20</c> at the rings' start: three quarters of a turn about axis 0, which stands the trap up.</summary>
    public const int RingsTilt = 0x600;

    private readonly RewardTablet _tablet = new RewardTablet(endScale: 0, holdMilliseconds: 0);

    /// <param name="pointCount">The mesh's control points, used to size the reusable sparkle buffer; the rings have none.</param>
    public BattleNotice(int pointCount)
    {
        _tablet.ReserveSparkles(pointCount);
    }

    public bool Running { get; private set; }
    public RewardTablet Tablet
    {
        get
        {
            return _tablet;
        }
    }

    /// <summary><c>0x0042BFE0</c>, with the alarm button's centre in screen pixels.</summary>
    public bool StartRings(double now, HudScreen screen, Vector2 targetPixels)
    {
        return Start(FromReference(2400, 240, screen), targetPixels, screen, now + BattleFlyIn.WaitMilliseconds, RingsTilt);
    }

    /// <summary><c>0x0042C1E0</c>: from <paramref name="flagPixels"/>, or from (2120, 240) when the flag is not on the
    /// screen. DK2 takes the point's pixels as 640 × 480 ones (× 4 at <c>0x0042C2B7</c>), so on a larger screen its tablet
    /// starts too far right and down; ours starts at the flag, as DK2 does at 640 × 480.</summary>
    public bool StartCallToArms(double now, HudScreen screen, Vector2? flagPixels, Vector2 targetPixels)
    {
        return Start(flagPixels ?? FromReference(2120, 240, screen), targetPixels, screen, now, 0);
    }

    private static Vector2 FromReference(float x, float y, HudScreen screen)
    {
        return new Vector2(x / HudScreen.ReferenceWidth * screen.Width, y * screen.Scale);
    }

    private bool Start(Vector2 from, Vector2 to, HudScreen screen, double startsAt, int tilt)
    {
        if (Running || screen.Width <= 0 || screen.Height <= 0)
        {
            return false;
        }

        float unit = screen.Height / TabletDrawList.ReferenceHeight;
        Running = true;
        _tablet.Start(from.X / unit, from.Y / unit, BattleFlyIn.StartScale, to.X / unit, to.Y / unit, startsAt, tilt);
        return true;
    }

    /// <summary>The start of a drawn frame; returns whether to draw now and call <see cref="EndFrame"/> after.</summary>
    public bool BeginFrame(double now, bool guiShown, bool letterboxed, bool paused, ReadOnlySpan<Vector3> points, Random random)
    {
        if (!Running || !guiShown || letterboxed || paused)
        {
            return false;
        }

        _tablet.Spawn(now, points, random);
        return true;
    }

    /// <summary>The step after the draw; a tablet that is done frees the latch (<c>0x0042C6B2</c>, <c>0x0042C6EA</c>).</summary>
    public void EndFrame(double now)
    {
        _tablet.Step(now);
        Running = !_tablet.Done;
    }
}

/// <summary>The rings' mesh, <c>Trap_Alarm(Rings)</c>: an animated screen mesh where the tablet stands, at an eighth of
/// the tablet's size, 16 frames' time at 60 a second to the loop (<c>0x0042BB92</c>-<c>0x0042BBD9</c>,
/// <c>0x0042F1D9</c>-<c>0x0042F287</c>).</summary>
public sealed class AlarmRings
{
    public const string MeshName = "Trap_Alarm(Rings)";
    private const float SizeFactor = 0.125f;
    private const float LoopMilliseconds = 16 * 1000f / 60f;

    private readonly ScreenClip _clip;
    private double? _firstDraw;

    public AlarmRings(KmfModel model)
    {
        _clip = new ScreenClip(model);
    }

    public void Draw(RewardTablet tablet, double now, int screenHeight, HudFrame frame)
    {
        if (tablet is null)
        {
            throw new ArgumentNullException(nameof(tablet));
        }

        _firstDraw ??= now;
        _clip.Sample((float)((now - _firstDraw.Value) % LoopMilliseconds) / LoopMilliseconds, loop: true);
        float unit = screenHeight / TabletDrawList.ReferenceHeight;
        Matrix4x4 turn = tablet.Turn();
        Vector3[] points = _clip.Positions;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 at = tablet.Project(ScreenClip.ToDk2(points[i]), turn) * SizeFactor;
            points[i] = new Vector3((tablet.X + at.X) * unit, (tablet.Y + at.Y) * unit, at.Z);
        }

        _clip.Draw(frame);
    }
}

/// <summary>What starts the two notices, watched in the world: the viewer's own Alarm trap fires (its shot's process
/// calls the interface, <c>0x004AE15C</c>-<c>0x004AE16E</c>), and the viewer's Call to Arms gets a flag while none stands
/// (<c>0x004ADEB7</c>-<c>0x004ADF0A</c>; a flag that replaces a standing one starts nothing). What a level or a save
/// opens with starts nothing.</summary>
public sealed class BattleNoticeTriggers
{
    private readonly PlayerId _viewer;
    private readonly Dictionary<int, long> _recharges = new Dictionary<int, long>();
    private bool _captured;
    private int _flag;
    private bool _stood;

    public BattleNoticeTriggers(PlayerId viewer)
    {
        _viewer = viewer;
    }

    /// <summary>An Alarm trap fired since the last capture.</summary>
    public bool AlarmFired { get; private set; }
    /// <summary>The flag of a call raised since the last capture, or 0.</summary>
    public int RaisedFlag { get; private set; }

    public void Capture(WorldState world, GameDatabase database)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        AlarmFired = false;
        RaisedFlag = 0;
        if (!world.HasPlayer(_viewer))
        {
            return;
        }

        bool first = !_captured;
        _captured = true;
        IReadOnlyList<TrapState> traps = world.Traps;
        for (int i = 0; i < traps.Count; i++)
        {
            TrapState trap = traps[i];
            if (trap.PlayerId != _viewer.Value || !BattleTabView.IsAlarm(database, trap))
            {
                continue;
            }

            // Only a shot sets the recharge deadline (TrapRules).
            AlarmFired |= _recharges.TryGetValue(trap.Id, out long before) && trap.RechargeAt > before;
            _recharges[trap.Id] = trap.RechargeAt;
        }

        ref readonly PlayerState player = ref world.Player(_viewer);
        int flag = player.CallToArms.On ? player.CallToArms.ObjectId : 0;
        if (!first && flag != 0 && flag != _flag && !_stood)
        {
            RaisedFlag = flag;
        }

        _flag = flag;
        _stood = CallToArmsRules.IsLive(world, player)
            && !player.Hand.Contains(new HandItem(HandItemKind.Object, player.CallToArms.ObjectId));
    }
}
