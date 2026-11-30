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
    public const int ViewId = -272;
    private readonly CreatureDef _definition;
    private readonly PlayerId _owner;
    private readonly AssetRef _mesh;
    private readonly AssetRef _alternate;
    private readonly Dictionary<int, AssetRef> _animations = new Dictionary<int, AssetRef>();
    private long _lastTick;

    public FrontEndCreaturePreview(CreatureDef definition, PlayerId owner, SimRandom random, GameTick createdAt = default)
    {
        _definition = definition ?? throw new ArgumentNullException(nameof(definition));
        _owner = owner;
        _lastTick = createdAt.Value - 1;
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
    public Fp32 Scale { get { return new Fp32(3 * Fp32.One / 4); } }
    public FrontEndPreviewClock Clock { get; }

    public bool Update(GameTick tick)
    {
        if (tick.Value <= _lastTick)
        {
            return false;
        }

        while (_lastTick < tick.Value)
        {
            _lastTick++;
            Clock.Advance();
        }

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
        return new CreatureView(ViewId, _owner, 2 * Fp32.One + Fp32.One / 4, 9 * Fp32.One + Fp32.One / 2,
            _mesh, animation,
            0, height: Fp32.One, meshYaw: 3 * Bearing.Turn / 4, playsAnimation: true, animationLoops: false);
    }
}
