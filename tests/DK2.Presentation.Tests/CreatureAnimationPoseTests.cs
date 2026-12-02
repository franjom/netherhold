// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Assets;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public class CreatureAnimationPoseTests
{
    [Theory]
    [InlineData(IdleActionId.GetUp, ActionAnimationFlags.None, "getting_up")]
    [InlineData(IdleActionId.GetUp, ActionAnimationFlags.Alternate, "preview_alternate")]
    [InlineData(IdleActionId.Whip, ActionAnimationFlags.None, "whipping")]
    public void WorldViewProjectsTheCurrentActionClockEvenAtZeroRate(IdleActionId action, ActionAnimationFlags flags, string role)
    {
        GameDatabase database = PressFixture.Database();
        WorldState world = PressFixture.World(database);
        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("fixture")!.CreatureId,
            PlayerIds.FirstKeeper, new TilePos(3, 3));
        creature.IdleAction = action;
        creature.ActionArtSlot = action == IdleActionId.Whip ? (byte)32 : (byte)27;
        creature.ActionAnimationPreviousPhase = Fp32.One / 4;
        creature.ActionAnimationPhase = Fp32.One / 2;
        creature.ActionAnimationFlags = flags;
        creature.ActionAnimationRate = 0;
        var view = new WorldView(database);
        CreatureView projected = Assert.Single(view.Creatures(world));
        Assert.Equal(AssetRef.ForCreature("fixture", AssetKind.Animation, role), projected.Animation);
        CreatureAnimationPose pose = Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
        Assert.Equal(0.375f, pose.Sample(0.5f).Phase);
        Assert.Equal(pose, Assert.Single(view.Creatures(world)).AnimationPose);
        creature.IdleAction = IdleActionId.Stun;
        Assert.Null(Assert.Single(view.Creatures(world)).AnimationPose);
        creature.IdleAction = IdleActionId.None;
        Assert.Null(Assert.Single(view.Creatures(world)).AnimationPose);
        Assert.Equal(Fp32.One / 2, creature.ActionAnimationPhase);
    }

    [Theory]
    [InlineData(ActionAnimationFlags.None, FrontEndPreviewSegment.Main)]
    [InlineData(ActionAnimationFlags.InStart, FrontEndPreviewSegment.Start)]
    [InlineData(ActionAnimationFlags.InEnd, FrontEndPreviewSegment.End)]
    public void SamplesTheAuthoritativeSegmentWithoutAdvancingIt(ActionAnimationFlags flags, FrontEndPreviewSegment segment)
    {
        var pose = new CreatureAnimationPose(Fp32.One / 4, Fp32.One / 2, flags, flags);
        Assert.Equal(segment, pose.Sample(0.5f).Segment);
        Assert.Equal(0.375f, pose.Sample(0.5f).Phase);
        Assert.Equal(0.375f, pose.Sample(0.5f).Phase);
        Assert.Equal(0.25f, pose.Sample(-1).Phase);
        Assert.Equal(0.5f, pose.Sample(2).Phase);
    }

    [Fact]
    public void InterpolatesAWrapAndPinsTheCompletedEndpoint()
    {
        var wrapped = new CreatureAnimationPose(3 * Fp32.One / 4, Fp32.One / 4,
            ActionAnimationFlags.None, ActionAnimationFlags.Wrapped);
        Assert.Equal(0.875f, wrapped.Sample(0.25f).Phase);
        Assert.Equal(0.125f, wrapped.Sample(0.75f).Phase);
        var completed = new CreatureAnimationPose(Fp32.One, Fp32.One,
            ActionAnimationFlags.Complete, ActionAnimationFlags.Complete);
        Assert.Equal(1, completed.Sample(0.5f).Phase);
        Assert.Throws<ArgumentOutOfRangeException>(() => wrapped.Sample(float.NaN));
    }
}
