// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

public enum HandCursorKind { Default, Point, SmallPoint, Pickup, Dig, Tag, Tagging, HoldThing, DropThing, HoldGold, DropGold, Slap, SpellPoint, SpellCast }

public readonly record struct HandCursorSprite(string FileName, Vector2 FrameSize, Vector2 Hotspot,
    int FrameCount, int FramesPerSecond);

public readonly record struct HandCursorPlacement(Vector2 Origin, Vector2 Size);

[DK2.Core.Dk2Behavior(DK2.Core.Confidence.StronglyInferred, "docs/research/hand-cursor-rendering.md")]
public static class HandCursor
{
    /// <summary>Whether the hovered tile takes the excavation cursor: tagged by the viewer, Taggable
    /// terrain (STRONGLY INFERRED: the picker <c>0x005992B0</c> sets its target bit from terrain flag
    /// <c>0x08</c>), or hidden by fog (HYPOTHESIS: the owner saw the dig cursor over "Fog of War",
    /// fog-of-war.md §9.2, and the picker gates on the explored bit <c>+9</c>&amp;<c>0x20</c> with
    /// register arguments unresolved). Fog is the explored layer, as the hover text and minimap
    /// read it. The tag command (PlayerInput, TileTagSystem) still tests the scanned layer; the
    /// native tag gate is unread, so the two are not yet reconciled.</summary>
    public static bool ShowsDig(WorldState world, GameDatabase database, TilePos tile, PlayerId viewer)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        TileState state = world.Tile(tile);
        return state.IsTaggedBy(viewer)
            || world.FogOfWarEnabled && !state.IsExploredBy(viewer)
            || database.TerrainById(state.TerrainId).IsTaggable;
    }

    public static HandCursorKind ForHover(bool tileTarget, bool excavationEligible, bool pickupEligible)
    {
        return tileTarget && excavationEligible ? HandCursorKind.Dig
            : pickupEligible ? HandCursorKind.Pickup : HandCursorKind.Point;
    }

    public static HandCursorSprite Sprite(HandCursorKind kind)
    {
        return kind switch
        {
            HandCursorKind.Point => new HandCursorSprite("Point.png", new Vector2(82, 53), new Vector2(2, 17), FrameCount: 41, FramesPerSecond: 30),
            HandCursorKind.SmallPoint => new HandCursorSprite("SmallPoint.png", new Vector2(42, 20), new Vector2(2, 2), FrameCount: 1, FramesPerSecond: 1),
            HandCursorKind.Pickup => new HandCursorSprite("Idle.png", new Vector2(83, 39), new Vector2(2, 4), FrameCount: 1, FramesPerSecond: 30),
            HandCursorKind.Dig => new HandCursorSprite("PickAxeHold.png", new Vector2(84, 86), new Vector2(4, 51), FrameCount: 1, FramesPerSecond: 1),
            HandCursorKind.Tag => new HandCursorSprite("PickAxeTag.png", new Vector2(88, 65), new Vector2(7, 30), FrameCount: 1, FramesPerSecond: 30),
            HandCursorKind.Tagging => new HandCursorSprite("PickAxeHoldTagging.png", new Vector2(88, 65), new Vector2(7, 30), FrameCount: 1, FramesPerSecond: 1),
            HandCursorKind.HoldThing => new HandCursorSprite("HoldThing.png", new Vector2(74, 70), new Vector2(8, 42), FrameCount: 1, FramesPerSecond: 15),
            HandCursorKind.DropThing => new HandCursorSprite("DropThing.png", new Vector2(88, 103), new Vector2(2, 64), FrameCount: 14, FramesPerSecond: 30),
            HandCursorKind.HoldGold => new HandCursorSprite("HoldGold.png", new Vector2(63, 43), new Vector2(-18, 7), FrameCount: 1, FramesPerSecond: 15),
            HandCursorKind.DropGold => new HandCursorSprite("DropGold.png", new Vector2(87, 95), new Vector2(5, 59), FrameCount: 16, FramesPerSecond: 30),
            HandCursorKind.Slap => new HandCursorSprite("Slap.png", new Vector2(126, 99), new Vector2(2, 64), FrameCount: 15, FramesPerSecond: 30),
            // State 12, which a keeper spell's tool (mode 8, 0x0040B7F0) requests on the middle channel:
            // its record in 0x0068F638 is state 3's, the pointing finger.
            HandCursorKind.SpellPoint => new HandCursorSprite("Idle.png", new Vector2(83, 39), new Vector2(2, 4), FrameCount: 1, FramesPerSecond: 30),
            // State 13, the cast: the click that posts a cast asks it, and its callback (0x0040E5E0) asks state 12 back
            // once its frames are done.
            HandCursorKind.SpellCast => new HandCursorSprite("SpellCast.png", new Vector2(87, 104), new Vector2(1, 65), FrameCount: 12, FramesPerSecond: 30),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    // Point.png frame 0's claw tip, the claws at rest: the opaque pixel (alpha > 0) furthest along
    // (-1, 0.25), left and slightly down, the way the claws point. Checked against the shipped sheet
    // by HandCursorArtTests when the install is present.
    private static readonly Vector2 PointRestingTip = new Vector2(6, 33);

    /// <summary>The frame pixel drawn on the pointer: the claw or finger tip where the art points
    /// with one, otherwise DK2's hotspot. A deliberate deviation (owner, 2026-10-24): DK2 puts the
    /// hotspot on the pointer, up and left of Point's claw (hand-cursor-rendering.md, "Where the
    /// hotspot lands"). Point takes frame 0's tip, the claw at rest, in every frame, so the hand stays
    /// still while the claws flex as DK2's does (owner, 2026-10-24: per-frame tips moved the hand
    /// about the pointer). The pointing fingers of SmallPoint and the pickup hand reach two pixels left of
    /// their hotspots (faint edge pixels); HoldThing's hotspot already sits on its pinch. The pick (Dig, Tag, Tagging), the slap and
    /// the drops keep the hotspot: their art swings through it, and pinning a tip would stop the
    /// swing; HoldGold has no tip.</summary>
    public static Vector2 Anchor(HandCursorKind kind, int frame)
    {
        HandCursorSprite sprite = Sprite(kind);
        if ((uint)frame >= (uint)sprite.FrameCount)
        {
            throw new ArgumentOutOfRangeException(nameof(frame));
        }

        return kind switch
        {
            HandCursorKind.Point => PointRestingTip,
            HandCursorKind.SmallPoint => new Vector2(0, 2),
            HandCursorKind.Pickup or HandCursorKind.SpellPoint => new Vector2(0, 4),
            _ => sprite.Hotspot,
        };
    }

    /// <summary>How far right of the pointer the cursor can reach over its loop, in 640×480 units:
    /// frame width minus the least anchor X. The hover tooltip sits this far plus 18 to the right,
    /// clear of the hand.</summary>
    public static float Reach(HandCursorKind kind)
    {
        HandCursorSprite sprite = Sprite(kind);
        float least = float.MaxValue;
        for (int frame = 0; frame < sprite.FrameCount; frame++)
        {
            least = Math.Min(least, Anchor(kind, frame).X);
        }

        return sprite.FrameSize.X - least;
    }

    /// <summary>Draws <paramref name="frame"/> with its <see cref="Anchor"/> on the pointer, scaled
    /// uniformly by height/480 (ART_DIRECTION §13). The world pick stays at the pointer.</summary>
    public static HandCursorPlacement Place(HandCursorKind kind, int frame, Vector2 pointerPixels, int screenHeight)
    {
        if (screenHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(screenHeight));
        }

        HandCursorSprite sprite = Sprite(kind);
        float scale = screenHeight / 480f;
        return new HandCursorPlacement(pointerPixels - Anchor(kind, frame) * scale, sprite.FrameSize * scale);
    }

    /// <summary>DK2's tool-icon offset from the hand's native hotspot, translated with the drawn
    /// hand when its click anchor changes. Uses the hand's uniform height scale.</summary>
    public static Vector2 OverlayAnchor(HandCursorKind kind, Vector2 pointerPixels, int screenHeight,
        bool overHud = false)
    {
        if (screenHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(screenHeight));
        }

        if (kind == HandCursorKind.Default)
        {
            kind = HandCursorKind.Point;
        }

        Vector2 relative = Sprite(kind).Hotspot - Anchor(kind, 0) + new Vector2(overHud ? 42 : 82, 10);
        return pointerPixels + relative * (screenHeight / 480f);
    }
}

/// <summary>The cursor's transient states, with the two sounds their callbacks request: HAND <c>0xEC</c>
/// when the tag state is entered (<c>0x0040E300</c>) and HAND <c>0xC5</c> once the slap reaches frame 3, at
/// most once until it completes (<c>0x0040E520</c>, latch <c>0x006CE95C</c>). Both are positional at the
/// pointer's world position (interface <c>+0x1078/+0x107C</c>, the pick's clamped hit) at height 2.
/// The state's nonpositional <c>0xEC</c> in a terrain category has no samples in any shipped category.</summary>
[DK2.Core.Dk2Behavior(DK2.Core.Confidence.StronglyInferred, "docs/research/sound-effects.md#6-the-hand-and-its-cursor")]
public sealed class HandCursorFeedback
{
    private const int SlapSoundFrame = 3;
    private static readonly SoundCategory HandCategory = new SoundCategory("hand");
    private HandCursorKind _transient;
    private long _startedAt;
    private bool _slapSounded;
    private int _requests;

    public SoundRequests Sounds { get; } = new SoundRequests();

    /// <summary>Clears the transient and the slap latch. Deviation: DK2 clears the latch only on a swing's
    /// completion (<c>0x0040E5A1</c>); this also runs on focus loss and disable.</summary>
    public void Reset() { _transient = HandCursorKind.Default; _slapSounded = false; }

    /// <summary>Requests <paramref name="kind"/> as <c>0x0040ABC0</c> does. <paramref name="pointer"/> is
    /// where the hand points, for the tag sound that entering its state requests. The host calls it for a
    /// tag only on a primary press with a Hand-tool drag; DK2's tag and untag also run from tool modes ours
    /// has no way to reach.</summary>
    public void Play(HandCursorKind kind, long milliseconds, FpPosition2? pointer = null)
    {
        // The slap callback adopts a request only past frame 3 and never reads which state is asked for
        // (0x0040E5AF), so a Tag request is dropped too. The drops go through the base channel, whose
        // callback has no such guard, and keep replacing the slap here (ours has one transient).
        if (kind is HandCursorKind.Slap or HandCursorKind.Tag && _transient == HandCursorKind.Slap
            && FrameOf(milliseconds) <= SlapSoundFrame)
        {
            return;
        }

        // The accepted-drop event confirming a drop the click already animated does not restart it.
        if (kind == HandCursorKind.DropThing && _transient == HandCursorKind.DropThing && _clickDrops > 0
            && milliseconds - _clickDropAt < ClickDropConfirmMilliseconds)
        {
            _clickDrops--;
            return;
        }

        Start(kind, milliseconds, pointer);
    }

    private void Start(HandCursorKind kind, long milliseconds, FpPosition2? pointer)
    {

        _transient = kind;
        _startedAt = milliseconds;
        _requests++;
        if (kind == HandCursorKind.Tag && pointer is FpPosition2 at)
        {
            Sounds.Add(HandSound(0xEC, at));
        }
    }

    /// <summary>How long a click's drop animation waits for the simulation's accepted-drop event before a later one
    /// starts it afresh.</summary>
    private const long ClickDropConfirmMilliseconds = 1000;

    private long _clickDropAt;
    private int _clickDrops;

    /// <summary>A creature drop the input gate passed (<c>0x0040D8F0</c>): DK2 requests DropThing as it submits the
    /// drop (<c>0x0040DAB0</c> from the click arm of <c>0x00408EE0</c>), not when the drop executes, so the hand opens on
    /// the click rather than up to a turn later (hand-cursor-rendering.md, "Refused drop feedback"; the owner's recording
    /// of DK2, Q907).</summary>
    public void PlayDropOnClick(long milliseconds)
    {
        // Every click starts the drop over (0x0040E3CD), one made before the last was confirmed too.
        _clickDrops = milliseconds - _clickDropAt < ClickDropConfirmMilliseconds ? _clickDrops + 1 : 1;
        _clickDropAt = milliseconds;
        Start(HandCursorKind.DropThing, milliseconds, null);
    }

    /// <summary>The per-frame step of the cursor channel (<c>0x0040AAE0</c>): the slap's sound at frame 3,
    /// and its completion, which clears the latch.</summary>
    public void Advance(long milliseconds, FpPosition2? pointer = null)
    {
        if (_transient != HandCursorKind.Slap)
        {
            return;
        }

        long frame = FrameOf(milliseconds);
        if (!_slapSounded && frame >= SlapSoundFrame && pointer is FpPosition2 at)
        {
            Sounds.Add(HandSound(0xC5, at));
            _slapSounded = true;
        }
        if (frame >= HandCursor.Sprite(HandCursorKind.Slap).FrameCount) { _slapSounded = false; _transient = HandCursorKind.Default; }
    }

    /// <summary>Numbers the accepted requests of a state that <see cref="Play"/> starts, 0 for any other: a second one while the
    /// first still plays sets the clock and the frame back (<c>0x0040E5BA</c>-<c>0x0040E5C7</c>, <c>0x0040E3CD</c>-<c>0x0040E3DA</c>).</summary>
    public int ClipOf(HandCursorKind shown)
    {
        return shown != HandCursorKind.Default && shown == _transient ? _requests : 0;
    }

    /// <summary>The state drawn in the ordinary Hand mode. <c>0x0040ACD0</c> draws the contextual channel before the base one
    /// (<c>0x0040ADA1</c>-<c>0x0040ADCF</c>): the slap and the tag, then what the hover asks (the pickaxe, the pickup hand, the
    /// GUI's small finger) stand before the drop and the carrying hand. Over the GUI DK2's small finger ends a tag at once and a
    /// slap past frame 3; ours plays them out (Q2291).</summary>
    public HandCursorKind Resolve(HandCursorKind hover, bool holding, bool gold, bool primaryHeld, long milliseconds,
        FpPosition2? pointer = null)
    {
        Advance(milliseconds, pointer);
        bool contextual = hover is HandCursorKind.Pickup or HandCursorKind.Dig or HandCursorKind.SmallPoint;
        if (_transient != HandCursorKind.Default)
        {
            HandCursorSprite sprite = HandCursor.Sprite(_transient);
            if (Math.Max(0, milliseconds - _startedAt) * sprite.FramesPerSecond < sprite.FrameCount * 1000L)
            {
                return contextual && _transient is not (HandCursorKind.Slap or HandCursorKind.Tag) ? hover : _transient;
            }

            if (_transient == HandCursorKind.Tag && primaryHeld)
            {
                return HandCursorKind.Tagging;
            }

            _transient = HandCursorKind.Default;
        }
        return holding && !contextual ? gold ? HandCursorKind.HoldGold : HandCursorKind.HoldThing : hover;
    }

    private long FrameOf(long milliseconds)
    {
        return Math.Max(0, milliseconds - _startedAt) * HandCursor.Sprite(HandCursorKind.Slap).FramesPerSecond / 1000;
    }

    private static SoundRequest HandSound(uint id, FpPosition2 at)
    {
        return new SoundRequest(HandCategory, new SoundId(id), new Vector3(at.X.Raw / 4096f, 2f, -at.Y.Raw / 4096f));
    }
}

/// <summary>Cursor state 13 after a cast click: <c>Hand_Click</c> (<c>0x004075E0</c>, mode 8) asks it once it has
/// posted a cast (actions 0x36 to 0x38), except for Possession (spell 2); its callback (<c>0x0040E5E0</c>) asks the
/// finger, state 12, back when the 12 frames are done. It asks no sound.</summary>
[DK2.Core.Dk2Behavior(DK2.Core.Confidence.StronglyInferred, "docs/research/hand-cursor-rendering.md")]
public sealed class SpellCastCursor
{
    /// <summary>Possession, whose cast asks no cast hand.</summary>
    public const byte PossessionSpellId = 2;
    private long _startedAt = -1;

    /// <summary>Numbers the casts: each starts the hand over (<c>0x0040E64D</c>-<c>0x0040E65A</c>).</summary>
    public int Clip { get; private set; }

    public void Play(byte spellId, long milliseconds)
    {
        if (spellId != PossessionSpellId)
        {
            Clip++;
            _startedAt = milliseconds;
        }
    }

    public void Cancel()
    {
        _startedAt = -1;
    }

    /// <summary>Whether the cast hand is still playing at <paramref name="milliseconds"/>; once it is done it clears.</summary>
    public bool Showing(long milliseconds)
    {
        if (_startedAt < 0)
        {
            return false;
        }

        HandCursorSprite sprite = HandCursor.Sprite(HandCursorKind.SpellCast);
        if (Math.Max(0, milliseconds - _startedAt) * sprite.FramesPerSecond < sprite.FrameCount * 1000L)
        {
            return true;
        }

        _startedAt = -1;
        return false;
    }
}

public sealed class HandCursorAnimation
{
    private HandCursorKind _kind;
    private int _clip;
    private long _startedAt;
    public void Reset()
    {
        _kind = HandCursorKind.Default;
    }

    /// <param name="clip">The request the state plays (<see cref="HandCursorFeedback.ClipOf"/>): a new one starts it over.</param>
    public int Advance(HandCursorKind kind, long milliseconds, int clip = 0)
    {
        if (_kind != kind || _clip != clip) { _kind = kind; _clip = clip; _startedAt = milliseconds; }
        HandCursorSprite sprite = HandCursor.Sprite(kind);
        long frame = Math.Max(0, milliseconds - _startedAt) * sprite.FramesPerSecond / 1000;
        if (frame >= sprite.FrameCount) { _startedAt = milliseconds; return 0; }
        return (int)frame;
    }
}
