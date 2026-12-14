// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The finale Reaper's clips and fade in the view (campaign-win-sequence.md §3; the owner's Level 1 play, Q907):
/// each action draws the art it names, once from the state's start, and the fade reaches <see cref="CreatureView.Alpha"/>.</summary>
public class ReaperFinaleViewTests
{
    private static (GameDatabase Database, WorldState World, WorldView View, CreatureState Reaper) Level1Reaper()
    {
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level1");
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [1, 3]);
        CreatureDef horny = database.CreatureByName("Horny")!;
        CreatureState reaper = world.SpawnCreature(database, horny.CreatureId, 3, new TilePos(15, 13));
        return (database, world, new WorldView(database), reaper);
    }

    [InstallTheory]
    [InlineData(FinaleRules.AppearState, FinaleRules.ArrivalAction, FinaleRules.ArrivalArt)]
    [InlineData(FinaleRules.RoarState, FinaleRules.RoarAction, ReaperRules.RoarArt)]
    [InlineData(FinaleRules.PickUpGemState, FinaleRules.PickupAction, FinaleRules.PickupArt)]
    public void EachFinaleActionPlaysItsOwnArtOnceFromTheStatesStart(int state, int action, int art)
    {
        (GameDatabase database, WorldState world, WorldView view, CreatureState reaper) = Level1Reaper();
        reaper.Dk2StateId = state;
        reaper.ReaperActionId = (byte)action;
        reaper.StateEnteredTick = 5;
        CreatureDef horny = database.CreatureById(reaper.CreatureTypeId);

        CreatureView drawn = view.Creatures(world).Single(c => c.Id == reaper.Id);

        var expected = AssetRef.ForCreature(horny.Name, AssetKind.Animation,
            AssetCatalogue.CreaturePreviewAnimation(AnimationTimingRules.ResolveArtSlot(horny, art)));
        Assert.Equal(expected, drawn.Animation);
        Assert.Equal(expected, drawn.Mesh);
        Assert.True(drawn.PlaysAnimation);
        Assert.False(drawn.AnimationLoops);
        Assert.Equal(new GameTick(5), drawn.AnimationStartedAt);
    }

    [InstallFact]
    public void ContinuingKeepsThePickupClipRunningFromItsStartSoTheReaperFadesHoldingTheGem()
    {
        // State 242 leaves a running action 47 alone (0x00474CE5): the clip is not replayed from the departure's start.
        (GameDatabase database, WorldState world, WorldView view, CreatureState reaper) = Level1Reaper();
        CreatureDef horny = database.CreatureById(reaper.CreatureTypeId);
        reaper.Dk2StateId = ReaperRules.DepartingState;
        reaper.ReaperActionId = FinaleRules.PickupAction;
        reaper.StateEnteredTick = 900;
        reaper.ActionUntilTick = 400 + AnimationTimingRules.CountedHoldTicks(horny, FinaleRules.PickupArt, 1);

        CreatureView drawn = view.Creatures(world).Single(c => c.Id == reaper.Id);

        Assert.Equal(AssetRef.ForCreature(horny.Name, AssetKind.Animation,
            AssetCatalogue.CreaturePreviewAnimation(AnimationTimingRules.ResolveArtSlot(horny, FinaleRules.PickupArt))), drawn.Animation);
        Assert.False(drawn.AnimationLoops);
        Assert.Equal(new GameTick(400), drawn.AnimationStartedAt);
    }

    [InstallFact]
    public void TheLordOfTheLandKilledMidSwingDrawsHisCorpseWithNoSwingAndNoGemDust()
    {
        // DK2's body is a new thing drawing LOL-DiePose (0x00487C70), which has no point 10001; ours keeps the creature,
        // its swing and its +0x92 bit, so the view must drop both (Q907).
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level1");
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [1, 3]);
        var view = new WorldView(database);
        CreatureState lord = world.SpawnCreature(database, database.CreatureByName("Lord Of The Land")!.CreatureId, 1, new TilePos(15, 13));
        lord.GemCarrier = true;
        lord.SwingInProgress = true;
        lord.SwingKind = DK2.Simulation.Combat.SpellRules.MeleeSwing;
        CreatureDeathRules.BecomeCorpse(world, database, lord);
        Assert.Equal(CreatureActivity.Dead, lord.Activity);

        CreatureView drawn = view.Creatures(world).Single(c => c.Id == lord.Id);

        Assert.False(drawn.GemCarrier);
        Assert.NotEqual(view.AnimationFor(world, lord, world.CurrentTick).ToString(),
            AssetRef.ForCreature("Lord Of The Land", AssetKind.Animation, "fighting").ToString());
        Assert.False(view.PlaysMappedAnimation(world, lord, world.CurrentTick));
    }

    [InstallFact]
    public void TheFadeReachesTheViewOnlyInTheStatesThatWriteIt()
    {
        (_, WorldState world, WorldView view, CreatureState reaper) = Level1Reaper();
        reaper.ReaperAlpha = 96;

        reaper.Dk2StateId = ReaperRules.DepartingState;
        Assert.Equal(96, view.Creatures(world).Single(c => c.Id == reaper.Id).Alpha);
        reaper.Dk2StateId = FinaleRules.AppearState;
        Assert.Equal(96, view.Creatures(world).Single(c => c.Id == reaper.Id).Alpha);
        reaper.Dk2StateId = FinaleRules.PickUpGemState;
        Assert.Equal(byte.MaxValue, view.Creatures(world).Single(c => c.Id == reaper.Id).Alpha);
    }

    [InstallFact]
    public void OnlyTheReaperKeepsTheWhiteTintEveryCreatureIsBuiltWith()
    {
        // Creature_Construct paints white (0x0048797B); Creature_UpdateTimedEffects blacks it out each turn but skips IsHorny.
        (GameDatabase database, WorldState world, WorldView view, CreatureState reaper) = Level1Reaper();
        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId, 3, new TilePos(16, 13));

        Assert.True(view.Creatures(world).Single(c => c.Id == reaper.Id).WhiteTint);
        Assert.False(view.Creatures(world).Single(c => c.Id == imp.Id).WhiteTint);
        Assert.Equal(new ModelInstanceLook(System.Numerics.Vector3.One, 1f), ModelInstanceLook.Creature(byte.MaxValue, whiteTint: true));
        Assert.Equal(ModelInstanceLook.None, ModelInstanceLook.Creature(byte.MaxValue));
    }
}
