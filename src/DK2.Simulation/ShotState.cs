// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation;

/// <summary>A shot in flight — DK2's shot thing (docs/research/shots.md §1), made by a creature's
/// spell cast (combat-spells.md §7) or by another shot it chained from. Positions are 1/4096
/// tile; the velocity is position units a tick, so the definition's <c>Speed</c> is the distance
/// covered each tick. Collision and flight stay planar; the height a creature's cast gives a shot
/// is read only by the possessed picks (ADR-0728), and observation-only view origins
/// approximate height separately (Q398, ADR-0595).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/shots.md")]
public sealed partial class ShotState
{
    /// <summary>Shared native thing tag, separate from the managed ID.</summary>
    public NativeThingTag NativeTag;

    public int Id;
    public byte ShotTypeId;
    public byte OwnerPlayerId;
    /// <summary>The position; a property so that every write keeps <see cref="TileLink"/> current. Each
    /// axis write relinks on its own, so a diagonal crossing takes two link orders (<see cref="WorldState.Relink(CreatureState)"/>).</summary>
    public int PosX
    {
        get
        {
            return _posX;
        }

        set
        {
            if (_posX == value)
            {
                return;
            }

            _posX = value;
            LinkWorld?.Relink(this);
        }
    }

    public int PosY
    {
        get
        {
            return _posY;
        }

        set
        {
            if (_posY == value)
            {
                return;
            }

            _posY = value;
            LinkWorld?.Relink(this);
        }
    }

    private int _posX, _posY;

    /// <summary>The world whose tile chain holds this shot, set while it is in that world's list.</summary>
    internal WorldState? LinkWorld;

    /// <summary>The mixed-class tile chain link (<see cref="ThingTileLink"/>): DK2 constructs a shot on
    /// layer 0 (<c>0x004AACF3</c>), so a possessed melee pick can meet it.</summary>
    public ThingTileLink TileLink { get; internal set; } = ThingTileLink.None;

    public int VelX;
    public int VelY;

    /// <summary>The shot's heading (DK2's thing <c>+0xF4</c>): the bearing to its aim at the launch, or
    /// the constructor's when nothing launches it. A hit reads it (<c>0x004AC05B</c>).</summary>
    public ushort Heading;

    /// <summary>Height relative to the ordinary floor (DK2's thing <c>+0x22</c> less 4096) and the launch's
    /// vertical velocity in sixteenths of a position unit a tick (<c>0x004AB8A0</c>). Possessed picks and
    /// live-creature overlap read the height; Q398 tracks the other collision-height gaps.</summary>
    public int PosZ;
    public int VelZ;

    // Observation metadata only: native view handles and their pose are not simulation inputs.
    // Like those handles, these values are excluded from the hash and snapshot.
    private Dk2Angle? _viewHeading;
    public Dk2Angle ViewHeading
    {
        get
        {
            return _viewHeading ?? new Dk2Angle((ushort)Steering.Bearing.Of(
            VelX != 0 || VelY != 0 ? VelX : TargetX - PosX,
            VelX != 0 || VelY != 0 ? VelY : TargetY - PosY));
        }

        internal set
        {
            _viewHeading = value;
        }
    }
    // Save files omit view metadata: restore uses the ordinary floor and a derived bearing.
    public Fp32 ViewHeight { get; internal set; } = new Fp32(Fp32.One);
    public FpPosition3? PreviousViewPosition { get; internal set; }
    internal bool HasLaunchHeading;
    public FpPosition3 ViewPosition
    {
        get
        {
            return new FpPosition3(new Fp32(PosX), new Fp32(PosY), ViewHeight);
        }
    }

    /// <summary>The definition's <c>Health</c>: a lifetime in ticks when its flags count it down, a
    /// number of hits otherwise (shots.md §4).</summary>
    public int Health;
    public int Age;

    /// <summary>The two data words the caster's spell wrote over the definition's defaults —
    /// contact damage and an area radius in tiles for the shipped creature shots.</summary>
    public int Data1;
    public int Data2;

    public int CasterId;
    public Combat.FightTargetKind TargetKind;
    public int TargetId;
    public byte TargetPlayerId;
    public int TargetTileIndex = -1;

    /// <summary>The aim, in position units — the target's centre with the caster's lead; a shot
    /// chained from this one is placed here.</summary>
    public int TargetX;
    public int TargetY;

    /// <summary>DK2's <c>+0x14D</c>: the next collision check hits <see cref="TargetId"/> if its tag is
    /// live, whatever the overlap, and clears this word (shots.md §4a). Set by a keeper's cast at a
    /// thing (<c>0x004BBF90</c>) and by the instant handler.</summary>
    public bool ForcedCollision;
    /// <summary>DK2's <c>+0x151</c>: a possessed free-aim cast, inherited by chained shots.
    /// Enables the Training Target overlap effect in <c>0x004ABD60</c>.</summary>
    public bool CastByPossessed;

    /// <summary>DK2's <c>+0x165</c>: a possessed free-aim shot launched in SniperMode, whose contact
    /// damage is doubled (<c>0x004AC420</c>).</summary>
    public bool Sniper;

    /// <summary>DK2's <c>+0x155</c> and <c>+0x159</c>: how far the shot may be from where it was launched, on the ground,
    /// before its next update spends it (<c>0x004AB2C3</c>); 0 is no limit. Only a free-aim cast sets them
    /// (<c>0x004987F8</c>-<c>0x00498822</c>), and a chained shot does not inherit them.</summary>
    public int Range;
    public int RangeOriginX;
    public int RangeOriginY;

    public void HashInto(ref Hash64 hash)
    {
        hash.Add(NativeTag.Value);
        hash.Add(Id);
        hash.Add(ShotTypeId);
        hash.Add(OwnerPlayerId);
        hash.Add(PosX);
        hash.Add(PosY);
        TileLink.HashInto(ref hash);
        hash.Add(VelX);
        hash.Add(VelY);
        hash.Add(Heading);
        hash.Add(PosZ);
        hash.Add(VelZ);
        hash.Add(Health);
        hash.Add(Age);
        hash.Add(Data1);
        hash.Add(Data2);
        hash.Add(CasterId);
        hash.Add((byte)TargetKind);
        hash.Add(TargetId);
        hash.Add(TargetPlayerId);
        hash.Add(TargetTileIndex);
        hash.Add(TargetX);
        hash.Add(TargetY);
        hash.Add(ForcedCollision);
        hash.Add(CastByPossessed);
        hash.Add(Sniper);
        hash.Add(Range);
        hash.Add(RangeOriginX);
        hash.Add(RangeOriginY);
    }
}
