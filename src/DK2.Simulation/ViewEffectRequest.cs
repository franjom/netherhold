// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

public enum EffectVisibility : byte { Gated, Ungated }
public enum EffectHeightSpace : byte { Absolute, AboveGround }

/// <summary>What an <see cref="EffectPlacement"/> asks the view to look the point up on.</summary>
public enum EffectPlacementKind : byte { None, CreaturePoint, ObjectPoint }

/// <summary>How the view applies a found point: <see cref="FloorUnderPoint"/> keeps the point's x and y and takes the floor
/// height under it for z (<c>0x004545C0</c>); <see cref="HeadingFromPosition"/> heads the effect from the request's
/// <see cref="ViewEffectRequest.Position"/> to the point, <c>atan2(point - position) &amp; 0x7FF</c>; <see cref="RequirePoint"/> drops
/// the request when the point is not found, where without it the request keeps its own position.</summary>
[Flags]
public enum EffectPlacementFlags : byte { None = 0, FloorUnderPoint = 1, HeadingFromPosition = 2, RequirePoint = 4 }

/// <summary>A mesh point DK2 looks up once when it creates an effect and then leaves the effect at: world slot <c>+0x10C</c>
/// (<c>0x0059D380</c>) answers the point of a thing's drawn model by id, and the caller places the effect there with no tie to the
/// thing (the blood pool at <c>0x00487F9D</c>, the melee strike at <c>0x00498F08</c>, the Steel Bucket's spill at <c>0x004709A5</c>,
/// the finale's beam at <c>0x004746CC</c>). The point id 0 is expressible. The simulation names the thing, the id and the
/// <see cref="Flags"/>, the view resolves the point from what it last drew (<c>RoomConstructionParticles.Request</c>), and the
/// request's own position stands where the view cannot find it. It carries no state back: effects are presentation. All four callers
/// rest on <c>0x0059D380</c>'s open link (that their <c>[[world+4]+0x10]</c> slot <c>+0x10C</c> is the object whose draw the view reads):
/// HYPOTHESIS in KB 0059D380.</summary>
public readonly record struct EffectPlacement(EffectPlacementKind Kind, int ThingId, uint Point,
    EffectPlacementFlags Flags = EffectPlacementFlags.None)
{
    /// <summary>Point 0, the melee strike point (<c>0x00498F08</c>).</summary>
    public const uint StrikePoint = 0;
    /// <summary>Point 5000, a creature's head (<c>0x00487F97</c>).</summary>
    public const uint HeadPoint = 5000;
    /// <summary>Point 8000, the gem the Reaper holds in its pickup clips (<c>0x004746C6</c>).</summary>
    public const uint HeldGemPoint = 8000;
    /// <summary>Point 10002, on the Steel Bucket's model alone (<c>0x00470991</c>, <c>0x004F4D31</c>).</summary>
    public const uint BucketSpillPoint = 10002;

    public static EffectPlacement OnCreature(int creatureId, uint point, EffectPlacementFlags flags = EffectPlacementFlags.None)
    {
        return new EffectPlacement(EffectPlacementKind.CreaturePoint, creatureId, point, flags);
    }

    public static EffectPlacement OnObject(int objectId, uint point, EffectPlacementFlags flags = EffectPlacementFlags.None)
    {
        return new EffectPlacement(EffectPlacementKind.ObjectPoint, objectId, point, flags);
    }
}

public readonly record struct ShotId(int Value)
{
    public static ShotId None
    {
        get
        {
            return default;
        }
    }
}

public readonly record struct CreatureId(int Value)
{
    public static CreatureId None
    {
        get
        {
            return default;
        }
    }
}

/// <summary>A visual effect requested by a completed simulation change, in native position units.
/// A nonzero <paramref name="AttachedCreatureId"/> ties the effect to that creature's prior body point
/// when <paramref name="AttachPoint"/> is zero, or its mesh point otherwise (effect <c>+0x133</c>,
/// <c>+0x135</c>): the view moves the effect and
/// its elements with the point each update and lets go when the creature is gone (<c>0x00434E80</c>);
/// <see cref="Position"/> is where it starts when the view cannot find the point.
/// A shot tie follows only the emitter, leaves born elements behind, and suppresses HP decay.
/// <see cref="CarriedVelocity"/> carries launch metadata; its application belongs to generation.</summary>
public readonly record struct ViewEffectRequest(
    EffectId EffectId, PlayerId Owner, FpPosition3 Position, Dk2Angle Heading = default,
    int AttachedCreatureId = 0, uint AttachPoint = 0)
{
    public ShotId AttachedShotId { get; init; }
    public EffectVisibility Visibility { get; init; }
    public FpPosition3? SecondPoint { get; init; }
    public FpPosition3? CarriedVelocity { get; init; }
    /// <summary>Added to the effect's own velocity as it is made (effect <c>+0x08</c>), in its units: the thrown book.</summary>
    public FpPosition3? LaunchVelocity { get; init; }
    public bool RemoveWithShot { get; init; }
    public EffectHeightSpace HeightSpace { get; init; }
    public FpPosition3? GroundAnchor { get; init; }
    public CreatureId GroundCreatureId { get; init; }
    /// <summary>Presentation correlation only; does not attach or move the effect.</summary>
    public CreatureId SourceCreatureId { get; init; }
    /// <summary>A mesh point the view finds once, as the request is made, and moves the effect to; none by default. Unlike
    /// <paramref name="AttachedCreatureId"/> nothing follows the point afterwards.</summary>
    public EffectPlacement Placement { get; init; }
    /// <summary>The number a cost-number effect shows (effect <c>+0x12F</c>, written by
    /// <c>0x00441060</c>); null for every other effect. A request carrying one is shown only to its
    /// <see cref="Owner"/>'s own view (<see cref="CostNumberRules"/>).</summary>
    public int? Amount { get; init; }
    public TilePos Tile
    {
        get
        {
            return new TilePos(Position.X.Raw >> 12, Position.Y.Raw >> 12);
        }
    }

    public Fp32 Height
    {
        get
        {
            return Position.Z;
        }
    }

    public static ViewEffectRequest AtTileCentre(
        EffectId effectId, PlayerId owner, TilePos tile, Fp32 height, Dk2Angle heading = default)
    {
        return new ViewEffectRequest(effectId, owner, new FpPosition3(new Fp32(CreatureState.CentreOf(tile.X)),
            new Fp32(CreatureState.CentreOf(tile.Y)), height), heading);
    }
}
