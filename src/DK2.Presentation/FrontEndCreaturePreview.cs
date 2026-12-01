// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Assets;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Steering;

namespace DK2.Presentation;

public enum FrontEndPreviewSegment : byte { Start, Main, End }

public readonly struct FrontEndPreviewPose
{
    public FrontEndPreviewPose(FrontEndPreviewSegment segment, float phase)
    {
        Segment = segment;
        Phase = phase;
    }

    public FrontEndPreviewSegment Segment { get; }
    public float Phase { get; }
}

public sealed class FrontEndCreaturePreview
{
    /// <summary>The preview's view id: negative so it never meets a live creature's, keyed on its state.</summary>
    public const int ViewId = -FrontEndPreviewRules.PreviewState;

    /// <summary>The adapter's mesh yaw for <see cref="FrontEndPreviewRules.Facing"/> (DK2 angle 0x200, a quarter turn):
    /// the mesh convention measures the other way, so a quarter turn reads as three quarters.</summary>
    private const int MeshYaw = 3 * Bearing.Turn / 4;

    /// <summary>The height the view stands the preview at: the table's top, one unit above the floor.</summary>
    private static readonly int TableTopHeight = Fp32.One;
    private readonly CreatureDef _definition;
    private readonly PlayerId _owner;
    private readonly AssetRef _mesh;
    private readonly AssetRef _alternate;
    private readonly Dictionary<int, AssetRef> _animations = new Dictionary<int, AssetRef>();
    private long? _lastTick;

    /// <summary>A preview that starts at <paramref name="createdAt"/>, or with none at the first tick it is given, so a
    /// creature made mid-session never replays the ticks before it existed.</summary>
    public FrontEndCreaturePreview(CreatureDef definition, PlayerId owner, SimRandom random, GameTick? createdAt = null)
    {
        _definition = definition ?? throw new ArgumentNullException(nameof(definition));
        _owner = owner;
        _lastTick = createdAt?.Value - 1;
        _mesh = AssetRef.ForCreature(definition.Name, AssetKind.Mesh);
        _alternate = AssetRef.ForCreature(definition.Name, AssetKind.Animation, "preview_alternate");
        foreach (int slot in AssetCatalogue.CreaturePreviewSlots)
        {
            _animations.Add(slot, AssetRef.ForCreature(definition.Name, AssetKind.Animation,
                AssetCatalogue.CreaturePreviewAnimation(slot)));
        }
        Clock = new FrontEndPreviewClock(definition, random);
        View = MakeView();
    }

    public CreatureTypeId CreatureTypeId { get { return _definition.CreatureId; } }
    public CreatureView View { get; private set; }
    public Fp32 Scale { get { return new Fp32(FrontEndPreviewRules.DisplayScalar); } }
    public FrontEndPreviewClock Clock { get; }

    public bool Update(GameTick tick)
    {
        long last = _lastTick ?? tick.Value - 1;
        if (tick.Value <= last)
        {
            return false;
        }

        while (last < tick.Value)
        {
            last++;
            Clock.Advance();
        }
        _lastTick = last;

        View = MakeView();
        return true;
    }

    public FrontEndPreviewPose Sample(float fraction)
    {
        if (!float.IsFinite(fraction))
        {
            throw new ArgumentOutOfRangeException(nameof(fraction));
        }

        FrontEndPreviewSegment segment = SegmentOf(Clock.PreviousFlags);
        FrontEndPreviewSegment currentSegment = SegmentOf(Clock.Flags);
        int previous = Clock.PreviousPhase;
        int phase = Clock.Phase;
        if (segment == currentSegment && phase < previous)
        {
            phase += Fp32.One;
        }

        float sample = previous + ((currentSegment - segment) * Fp32.One + phase - previous) * Math.Clamp(fraction, 0, 1);
        if (sample > 2 * Fp32.One) { sample -= 2 * Fp32.One; segment += 2; }
        else if (sample > Fp32.One) { sample -= Fp32.One; segment++; }
        if (segment > currentSegment)
        {
            segment = currentSegment;
        }

        return new FrontEndPreviewPose(segment, Math.Clamp(sample / Fp32.One, 0, 1));
    }

    private static FrontEndPreviewSegment SegmentOf(ActionAnimationFlags flags)
    {
        return (flags & ActionAnimationFlags.InStart) != 0 ? FrontEndPreviewSegment.Start
            : (flags & ActionAnimationFlags.InEnd) != 0 ? FrontEndPreviewSegment.End : FrontEndPreviewSegment.Main;
    }

    private CreatureView MakeView()
    {
        int slot = AnimationTimingRules.ResolveArtSlot(_definition, Clock.RequestedSlot);
        AssetRef animation = (Clock.Flags & ActionAnimationFlags.Alternate) != 0 ? _alternate : _animations[slot];
        return new CreatureView(ViewId, _owner, FrontEndPreviewRules.TableX, FrontEndPreviewRules.TableY,
            _mesh, animation,
            0, height: TableTopHeight, meshYaw: MeshYaw, playsAnimation: true, animationLoops: false);
    }
}
