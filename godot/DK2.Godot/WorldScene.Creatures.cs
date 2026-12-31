// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Assets;
using DK2.Core;
using DK2.Presentation;
using DK2.Simulation;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace DK2.GodotAdapter;

/// <summary>Draws creatures using the install meshes, positions and animation requests supplied by the scene frame.</summary>
public partial class WorldScene : ISceneFrameHost
{
    private readonly SceneFrame _frame;
    private readonly Dictionary<int, CreatureSlot> _creatures = new Dictionary<int, CreatureSlot>();
    // The creature the frame's steps are drawing (PlaceCreature to the next).
    private CreatureSlot? _drawn;
    // What creating and updating creatures allocated, for the exit report: the pushes that made a node, those that started
    // a clip (the first DrawWarmUp of them build the clip sets and mesh copies), and those that only moved or turned one.
    private long _createPushBytes, _clipPushWarmUpBytes, _clipPushBytes, _plainPushBytes;
    private int _createPushes, _clipPushes, _plainPushes, _creatureClipStarts, _countedClipStarts;

    public WorldScene()
    {
        _frame = new SceneFrame(this);
    }

    /// <summary>The last drawn position of a creature in rendering coordinates. Returns false for a creature that was not drawn.</summary>
    public bool TryGetCreaturePosition(CreatureQueryTarget target, out NVector3 position)
    {
        position = default;
        if (!_creatures.TryGetValue(target.Value, out CreatureSlot? creature))
        {
            return false;
        }

        position = creature.Slot.RenderPosition;
        return true;
    }

    /// <summary>A creature's tracked mesh point (KMF point 5000, the head, or 8000, the held gem) as last drawn, in
    /// rendering coordinates; false when its clip has none. It follows the body where a clip moves it away from the
    /// creature's own point (the Reaper's pickup).</summary>
    public bool TryGetCreaturePoint(int creatureId, uint point, out NVector3 drawn)
    {
        drawn = default;
        if (_frame.Heads.Attachment(new CreatureId(creatureId), point).Point is not FpPosition3 at)
        {
            return false;
        }

        drawn = new NVector3(at.X.Raw / (float)Fp32.One, at.Z.Raw / (float)Fp32.One, -at.Y.Raw / (float)Fp32.One);
        return true;
    }

    public void CreateCreature(int creatureId, in CreatureView creature, in ResolvedAsset mesh, in ResolvedAsset animation)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        AddCreature(creatureId, creature, mesh, animation);
        CountPush(before, created: true);
    }

    public void UpdateCreature(int creatureId, in CreatureView creature, in ResolvedAsset mesh, in ResolvedAsset animation)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        bool created = !_creatures.TryGetValue(creatureId, out CreatureSlot? slot);
        if (created)
        {
            AddCreature(creatureId, creature, mesh, animation);
        }
        else if (slot!.Art != mesh.Reference)
        {
            ChangeLook(creatureId, slot, creature, mesh, animation);
        }
        else
        {
            PlaceCreature(slot.Slot, creature);
            _frame.Set(new CreatureId(creatureId), creature);
            ConfigureCreatureClip(slot, creature, mesh, animation);
            if (slot.Slot.CreatureAlpha != creature.Alpha || slot.Slot.CreatureWhite != creature.WhiteTint
                || slot.Slot.CreatureUnique != creature.UniqueSkin)
            {
                slot.Slot.CreatureAlpha = creature.Alpha;
                slot.Slot.CreatureWhite = creature.WhiteTint;
                slot.Slot.CreatureUnique = creature.UniqueSkin;
                slot.Slot.ApplyLooks();
            }
        }
        CountPush(before, created);
    }

    /// <summary>A new mesh for the same creature. Keep its node and clip copies, but reset the frame entry,
    /// clip and player clock so a deferred clip starts as it does on a newly drawn model.</summary>
    private void ChangeLook(int creatureId, CreatureSlot slot, in CreatureView creature, in ResolvedAsset mesh,
        in ResolvedAsset animation)
    {
        _frame.Remove(new CreatureId(creatureId), keepHead: true);
        _trails.Forget(new CreatureId(creatureId));
        if (Model(mesh, lastFrame: false) is not ModelMesh model)
        {
            RemoveCreature(creatureId, keepHead: true);
            return;
        }
        slot.Restart(mesh.Reference);
        slot.Slot.ShowStatic(model);
        _frame.Add(new CreatureId(creatureId), creature);
        ConfigureCreatureClip(slot, creature, mesh, animation);
        PlaceCreature(slot.Slot, creature);
        slot.Slot.CreatureAlpha = creature.Alpha;
        slot.Slot.CreatureWhite = creature.WhiteTint;
        slot.Slot.CreatureUnique = creature.UniqueSkin;
        slot.Slot.ApplyLooks();
    }

    public void RemoveCreature(int creatureId)
    {
        RemoveCreature(creatureId, keepHead: false);
    }

    private void RemoveCreature(int creatureId, bool keepHead)
    {
        if (_creatures.Remove(creatureId, out CreatureSlot? slot))
        {
            slot.Slot.Free();
        }

        _frame.Remove(new CreatureId(creatureId), keepHead);
        _trails.Forget(new CreatureId(creatureId));
    }

    /// <summary>With the install, a creature it has no model for draws nothing, as an object
    /// does (Godot has no placeholder boxes, audit open point 6).</summary>
    private void AddCreature(int creatureId, in CreatureView creature, in ResolvedAsset mesh, in ResolvedAsset animation)
    {
        if (Model(mesh, lastFrame: false) is not ModelMesh model)
        {
            return;
        }

        var slot = new CreatureSlot(new ModelSlot(this, model, "Creature" + creatureId, SlotKind.Creature), mesh.Reference);
        _creatures[creatureId] = slot;
        _frame.Add(new CreatureId(creatureId), creature);
        ConfigureCreatureClip(slot, creature, mesh, animation);
        PlaceCreature(slot.Slot, creature);
        slot.Slot.CreatureAlpha = creature.Alpha;
        slot.Slot.CreatureWhite = creature.WhiteTint;
        slot.Slot.CreatureUnique = creature.UniqueSkin;
        slot.Slot.ApplyLooks();
    }

    /// <summary>A model stands at the creature's point and height, modelled in tiles about
    /// its feet, turned by <see cref="MeshOrientation.Mesh"/>; each frame then moves it between turns, interpolating the retained hand-fall turns.</summary>
    private static void PlaceCreature(ModelSlot slot, in CreatureView creature)
    {
        slot.Place(new NVector3(creature.PosX / (float)Fp32.One, creature.Height / (float)Fp32.One, -creature.PosY / (float)Fp32.One),
            MeshOrientation.Mesh(creature.MeshYaw, creature.Pitch, creature.Roll), Vector3.One);
    }

    /// <summary>A clip starts once per <see cref="AnimationClipRequest.Identity(in
    /// CreatureView, AssetRef)"/>; a creature playing none, or whose clip the install lacks, shows its model.</summary>
    private void ConfigureCreatureClip(CreatureSlot creatureSlot, in CreatureView creature, in ResolvedAsset mesh,
        in ResolvedAsset animation)
    {
        CreatureClipIdentity identity = AnimationClipRequest.Identity(creature, animation.Reference);
        if (creatureSlot.HasClip && creatureSlot.Clip == identity)
        {
            return;
        }

        creatureSlot.HasClip = true;
        creatureSlot.Clip = identity;
        ModelSlot slot = creatureSlot.Slot;
        double start = AnimationClipRequest.StartSeconds(creature.AnimationStartedAt, _frame.DrawSeconds);
        if (creature.PlaysAnimation && ClipSetFor(animation) is ClipSet set)
        {
            _creatureClipStarts++;
            slot.Animation ??= new AnimatedModel(slot);
            slot.Animation.Player.Configure(set.Clips, set.Templates, set.Timing, creature.AnimationLoops, start,
                CreatureAnimationArt.AuthoredMovementScale(set.Resource, creature.AnimationMovementSpeed),
                creature.AnimationMovementSpeed, AnimationClipRequest.Replacement(creature), creature.AnimationPaused,
                creature.AnimationInitialMovementSpeed, footstepMarks: creature.FootstepMarks);
            return;
        }
        slot.StopAnimation();
        if (Model(mesh, lastFrame: false) is ModelMesh model)
        {
            slot.ShowStatic(model);
        }
    }

    private void CountPush(long before, bool created = false)
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        if (created)
        {
            _countedClipStarts = _creatureClipStarts;
            _createPushBytes += bytes;
            _createPushes++;
            return;
        }
        if (_creatureClipStarts == _countedClipStarts)
        {
            _plainPushBytes += bytes;
            _plainPushes++;
            return;
        }
        _countedClipStarts = _creatureClipStarts;
        if (_clipPushes++ < DrawWarmUp)
        {
            _clipPushWarmUpBytes += bytes;
        }
        else
        {
            _clipPushBytes += bytes;
        }
    }


    bool ISceneFrameHost.PlaceCreature(CreatureId creature, in CreatureView pose, DrawPoint drawn, RenderEuler turn)
    {
        if (!_creatures.TryGetValue(creature.Value, out _drawn))
        {
            return false;
        }

        var position = new NVector3(drawn.X, drawn.Height, -drawn.Y);
        if (pose.PreviousHeading.HasValue)
        {
            _drawn.Slot.Place(position, turn, Vector3.One);
        }
        else
        {
            _drawn.Slot.MoveTo(position);
        }
        return true;
    }

    void ISceneFrameHost.DrawCreatureClip(CreatureId creature, in CreatureView pose, double seconds)
    {
        if (DrawFrontEndPreview(creature))
        {
            return;
        }
        if (pose.AnimationPose is { } authoritative)
        {
            DrawCreaturePose(authoritative.Sample(_lightFraction));
            return;
        }
        _drawn!.Slot.Animation?.Player.Draw(seconds, pose.AnimationMovementSpeed, pose.AnimationPaused);
    }

    private void DrawCreaturePose(FrontEndPreviewPose pose)
    {
        AnimationSegment segment = pose.Segment switch
        {
            FrontEndPreviewSegment.Start => AnimationSegment.Start,
            FrontEndPreviewSegment.End => AnimationSegment.End,
            _ => AnimationSegment.Main,
        };
        _drawn!.Slot.Animation?.Player.DrawPose(new AnimationPose(segment, pose.Phase));
    }

    // Every drawn frame, as a new look shows its node again (ModelSlot.ApplyLooks); WorldScene.Possession.cs shows it again.
    void ISceneFrameHost.HideCreatureModel(CreatureId creature)
    {
        if (_drawn!.Slot.Node.Visible)
        {
            _drawn.Slot.Node.Visible = false;
        }
    }

    int ISceneFrameHost.FootstepCrossing(CreatureId creature)
    {
        return _drawn!.Slot.Animation?.Player.FootstepCrossing ?? 0;
    }

    // Use the drawn point to play a step only when the camera sees the creature, as
    // DK2's pass draws only those (CreatureFootsteps).
    void ISceneFrameHost.RequestFootstep(CreatureId creature, in CreatureView pose, int crossing)
    {
        if (_sound == null)
        {
            return;
        }

        NVector3 at = _drawn!.Slot.RenderPosition;
        if (PointInPlacedCamera(at))
        {
            _sound.Footstep(creature.Value, pose.SoundCategory, pose.Wading, crossing, at);
        }
    }

    void ISceneFrameHost.DrawCrackle(CreatureId creature, in CreatureView pose, GameTick tick)
    {
        DrawCreatureLightning(creature, tick, pose.ChairCrackle);
    }

    bool ISceneFrameHost.TryGetControlPoint(CreatureId creature, uint point, out NVector3 render)
    {
        render = default;
        ModelSlot slot = _drawn!.Slot;
        if (slot.Animation?.Player is not { } player || !player.TryGetControlPoint(point, out NVector3 local))
        {
            return false;
        }

        render = slot.ToRender(local);
        return true;
    }

    void ISceneFrameHost.CollectControlPoints(CreatureId creature, uint first, uint last, List<NVector3> render)
    {
        render.Clear();
        ModelSlot slot = _drawn!.Slot;
        if (slot.Animation?.Player is not { } player)
        {
            return;
        }

        player.CollectControlPoints(first, last, render);
        for (int i = 0; i < render.Count; i++)
        {
            render[i] = slot.ToRender(render[i]);
        }
    }

    EffectTime ISceneFrameHost.EffectClock()
    {
        return new EffectTime(_frameMilliseconds);
    }

    private void FreeCreatures()
    {
        int playing = 0;
        foreach (CreatureSlot slot in _creatures.Values)
        {
            if (slot.Slot.Animation?.Player.Clock != null)
            {
                playing++;
            }
        }

        GD.Print("DK2.Godot creatures: ", _creatures.Count, " drawn (", playing, " playing a clip); ", _createPushes,
            " pushes that made one allocated ", _createPushBytes, " B, those that started a clip ", _clipPushWarmUpBytes, " B in the first ", Math.Min(_clipPushes, DrawWarmUp), " and ", _clipPushBytes,
            " B in ", Math.Max(0, _clipPushes - DrawWarmUp), " after; ", _plainPushes, " that moved or turned one allocated ",
            _plainPushBytes, " B");
        foreach (CreatureSlot slot in _creatures.Values)
        {
            slot.Slot.Free();
        }

        _creatures.Clear();
        _frame.Clear();
    }

    /// <summary>A drawn creature: its model, the art it was made from and the clip it last started.</summary>
    private sealed class CreatureSlot
    {
        public CreatureSlot(ModelSlot slot, AssetRef art)
        {
            Slot = slot;
            Art = art;
        }

        public ModelSlot Slot { get; }
        public AssetRef Art { get; private set; }
        public bool HasClip { get; set; }
        public CreatureClipIdentity Clip { get; set; }

        /// <summary>Made from <paramref name="art"/> again: no clip started and the player stopped.</summary>
        public void Restart(AssetRef art)
        {
            Art = art;
            HasClip = false;
            Slot.Animation?.Player.Stop();
        }
    }
}
