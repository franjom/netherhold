// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Assets;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public class FrontEndCreaturePreviewTests
{
    [InstallFact]
    public void OnlyAnActualMpdResultsReturnCreatesTheIsolatedPreview()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, GameSessionRequest.FrontEnd().LevelName);
        var profile = new CampaignProfile { PetDungeonLevelsCompleted = new uint[] { 1, 0, 7, 0, 0, 0, 0 } };
        var station = FrontEndStation.Open(level, profile, false, PlayerIds.FirstKeeper, 1);
        ulong hash = station.Simulation.StateHash();
        Assert.Null(station.Preview);
        Assert.False(station.ApplyReturn(new FrontEndReturnContext(GameSessionMode.Campaign,
            FrontEndPage.PetDungeonResults, FrontEndReturnEvent.FinishedLevel), profile));
        Assert.False(station.ApplyReturn(new FrontEndReturnContext(GameSessionMode.MyPetDungeon,
            FrontEndPage.PetDungeon, FrontEndReturnEvent.ReturnToMenu), profile));
        Assert.True(station.ApplyReturn(new FrontEndReturnContext(GameSessionMode.MyPetDungeon,
            FrontEndPage.PetDungeonResults, FrontEndReturnEvent.FinishedLevel), profile));
        FrontEndCreaturePreview preview = Assert.IsType<FrontEndCreaturePreview>(station.Preview);
        Assert.Equal(new CreatureTypeId(14), preview.CreatureTypeId);
        Assert.Equal(3 * Fp32.One / 4, preview.Scale.Raw);
        Assert.Equal((0x2400, 0x9800, Fp32.One), (preview.View.PosX, preview.View.PosY, preview.View.Height));
        station.UpdatePreview(new GameTick(8));
        Assert.Empty(station.Simulation.World.Creatures);
        Assert.Equal(GameTick.Zero, station.Simulation.World.CurrentTick);
        Assert.Same(preview, station.Preview);
        Assert.Equal(hash, station.Simulation.StateHash());
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(1, 0)] [InlineData(2, 14)] [InlineData(3, 30)]
    [InlineData(4, 13)] [InlineData(5, 29)] [InlineData(6, 31)] [InlineData(7, 21)]
    public void CompletionCountSelectsNativeKind(int count, byte expected)
    {
        Assert.Equal(new CreatureTypeId(expected), FrontEndPreviewRules.CreatureKindForCompletedCount(count));
    }

    [Theory]
    [InlineData(false, 0, 71)] [InlineData(false, 19, 71)] [InlineData(false, 20, 72)]
    [InlineData(false, 39, 72)] [InlineData(false, 40, 73)] [InlineData(false, 54, 73)]
    [InlineData(false, 55, 74)] [InlineData(false, 64, 74)] [InlineData(false, 65, 75)]
    [InlineData(false, 74, 75)] [InlineData(false, 75, 77)] [InlineData(false, 84, 77)]
    [InlineData(false, 85, 78)] [InlineData(false, 94, 78)] [InlineData(false, 95, 76)]
    [InlineData(false, 99, 76)] [InlineData(true, 0, 71)] [InlineData(true, 29, 71)]
    [InlineData(true, 30, 72)] [InlineData(true, 59, 72)] [InlineData(true, 60, 73)]
    [InlineData(true, 89, 73)] [InlineData(true, 90, 76)] [InlineData(true, 99, 76)]
    public void WeightedTableKeepsInclusiveBoundaries(bool flag, int draw, byte action)
    {
        Assert.Equal((FrontEndPreviewActionId)action, FrontEndPreviewRules.SelectAction(flag, draw));
    }

    [Fact]
    public void ClockWaitsWithoutRngAndPollsBeforeStartingItsNextCountedAction()
    {
        var random = new CountingRandom(0);
        var clock = new FrontEndPreviewClock(Definition(), new SimRandom(random));
        clock.Advance();
        Assert.Equal(FrontEndPreviewActionId.First, clock.Action);
        Assert.Equal(2, clock.Count);
        Assert.Equal(1024, clock.Phase);
        for (int i = 0; i < 4; i++)
        {
            clock.Advance();
        }

        Assert.Equal(1, random.Calls);
        Assert.Equal(1, clock.Count);
        Assert.Equal(0, clock.Rate);
        clock.Advance();
        Assert.Equal(2, random.Calls);
        Assert.Equal(2, clock.Count);
        Assert.Equal(1024, clock.Phase);
    }

    [Theory]
    [InlineData((CreatureFlags)0, FrontEndPreviewActionId.Second)]
    [InlineData(CreatureFlags.IsMale, FrontEndPreviewActionId.Second)]
    [InlineData(CreatureFlags.IsWorker, FrontEndPreviewActionId.First)]
    public void DefinitionBitZeroChoosesTheTable(CreatureFlags flags, FrontEndPreviewActionId action)
    {
        var clock = new FrontEndPreviewClock(Definition() with { Flags = flags }, new SimRandom(new CountingRandom(25)));
        clock.Advance();
        Assert.Equal(action, clock.Action);
    }

    [Fact]
    public void MissingArtStillBeginsAndTheNextPollEndsItWithoutAReroll()
    {
        var random = new CountingRandom(0);
        var clock = new FrontEndPreviewClock(Definition() with { ArtSlots = [] }, new SimRandom(random));
        clock.Advance();
        Assert.Equal(FrontEndPreviewActionId.First, clock.Action);
        Assert.Equal(2, clock.Count);
        Assert.Equal(0, clock.Rate);
        Assert.Equal(1, random.Calls);
        clock.Advance();
        Assert.Equal(2, random.Calls);
    }

    [Fact]
    public void BatchedTicksAndFrameByFrameUpdatesHaveTheSameArtAndRng()
    {
        var firstRandom = new CountingRandom(0);
        var secondRandom = new CountingRandom(0);
        var batched = new FrontEndCreaturePreview(Definition(), PlayerIds.FirstKeeper, new SimRandom(firstRandom), GameTick.Zero);
        var stepped = new FrontEndCreaturePreview(Definition(), PlayerIds.FirstKeeper, new SimRandom(secondRandom), GameTick.Zero);
        batched.Update(new GameTick(35));
        for (int tick = 0; tick <= 35; tick++)
        {
            stepped.Update(new GameTick(tick));
        }

        Assert.Equal(stepped.Clock.Phase, batched.Clock.Phase);
        Assert.Equal(stepped.Clock.Count, batched.Clock.Count);
        Assert.Equal(secondRandom.Calls, firstRandom.Calls);
        Assert.Equal(stepped.Sample(0.5f), batched.Sample(0.5f));
        Assert.False(batched.Update(new GameTick(35)));
    }

    [Fact]
    public void FallbackAndAlternateArtUseTheSameInstallerAndAdditionalRandomDraws()
    {
        CreatureDef definition = Definition();
        CreatureAnimationTiming[] fallbackSlots = [.. definition.ArtSlots];
        fallbackSlots[20] = default;
        var fallback = new FrontEndCreaturePreview(definition with { ArtSlots = fallbackSlots }, PlayerIds.FirstKeeper,
            new SimRandom(new CountingRandom(0)));
        fallback.Update(GameTick.Zero);
        Assert.Equal(AssetRef.ForCreature(definition.Name, AssetKind.Animation, "preview_slot_1"), fallback.View.Animation);
        Assert.Equal(1024, fallback.Clock.Phase);

        CreatureAnimationTiming[] alternateSlots = [.. definition.ArtSlots];
        alternateSlots[20] = alternateSlots[20] with { Flags = (CreatureAnimationFlags)0x400 };
        var random = new CountingRandom(1);
        var alternate = new FrontEndCreaturePreview(definition with { ArtSlots = alternateSlots,
            AlternateArt = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 40, FramesPerSecond = 20 } },
            PlayerIds.FirstKeeper, new SimRandom(random));
        alternate.Update(GameTick.Zero);
        Assert.Equal(AssetRef.ForCreature(definition.Name, AssetKind.Animation, "preview_alternate"), alternate.View.Animation);
        Assert.Equal(512, alternate.Clock.Phase);
        Assert.Equal(2, random.Calls);
    }

    [Fact]
    public void ANewPreviewStartsAtCreationInsteadOfReplayingTheStationsPastTicks()
    {
        var random = new CountingRandom(0);
        var preview = new FrontEndCreaturePreview(Definition(), PlayerIds.FirstKeeper, new SimRandom(random), new GameTick(400));
        preview.Update(new GameTick(400));
        Assert.Equal(1, random.Calls);
        Assert.Equal(1024, preview.Clock.Phase);
        Assert.Equal(0.125f, preview.Sample(0.5f).Phase);
    }

    [InstallFact]
    public void AnInvalidTableLeavesTheExistingPreviewAlone()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, GameSessionRequest.FrontEnd().LevelName);
        var profile = new CampaignProfile { PetDungeonLevelsCompleted = new uint[] { 1, 1, 0, 0, 0, 0, 0 } };
        var station = FrontEndStation.Open(level, profile, false, PlayerIds.FirstKeeper, 1);
        var context = new FrontEndReturnContext(GameSessionMode.MyPetDungeon, FrontEndPage.PetDungeonResults,
            FrontEndReturnEvent.FinishedLevel);
        station.ApplyReturn(context, profile);
        FrontEndCreaturePreview? original = station.Preview;
        station.Simulation.World.Tile(new TilePos(2, 9)).TerrainId = 0;
        Assert.False(station.ApplyReturn(context, new CampaignProfile()));
        Assert.Same(original, station.Preview);
    }

    [InstallFact]
    public void ASecondRealReturnReplacesOrRemovesThePreviewButNavigationDoesNot()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, GameSessionRequest.FrontEnd().LevelName);
        var profile = new CampaignProfile { PetDungeonLevelsCompleted = new uint[] { 1, 1, 1, 0, 0, 0, 0 } };
        var station = FrontEndStation.Open(level, profile, false, PlayerIds.FirstKeeper, 1);
        var context = new FrontEndReturnContext(GameSessionMode.MyPetDungeon, FrontEndPage.PetDungeonResults,
            FrontEndReturnEvent.ReturnToMenu);
        station.ApplyReturn(context, profile);
        FrontEndCreaturePreview original = Assert.IsType<FrontEndCreaturePreview>(station.Preview);
        Assert.Equal(new CreatureTypeId(30), original.CreatureTypeId);
        station.ApplyReturn(new FrontEndReturnContext(GameSessionMode.MyPetDungeon, FrontEndPage.PetDungeon,
            FrontEndReturnEvent.None), new CampaignProfile());
        Assert.Same(original, station.Preview);
        station.ApplyReturn(context, profile with { PetDungeonLevelsCompleted = new uint[] { 1, 1, 0, 0, 0, 0, 0 } });
        Assert.Equal(new CreatureTypeId(14), Assert.IsType<FrontEndCreaturePreview>(station.Preview).CreatureTypeId);
        station.ApplyReturn(context, new CampaignProfile());
        Assert.Null(station.Preview);
    }

    [Fact]
    public void MpdRequestsKeepTheirModeAcrossRestartsAndReturnToSelectionWhenAbandoned()
    {
        var request = GameSessionRequest.PetDungeon(new PetDungeonLevelId(3));
        Assert.Equal((GameSessionMode.MyPetDungeon, "mpd3", FrontEndPage.PetDungeonResults),
            (request.Mode, request.LevelName, request.ReturnPage));
        var context = SessionContext.Starting(null, request, null, false);
        Assert.True(context.LaunchedFromFrontEnd);
        Assert.Equal(GameSessionMode.MyPetDungeon, GameSessionRequest.ForSessionAction(ClassicSessionAction.Restart, context)!.Mode);
        Assert.Equal(FrontEndPage.PetDungeon, GameSessionRequest.ForSessionAction(ClassicSessionAction.ReturnToMenu, context)!.ReturnPage);
    }

    /// <summary>Between two ticks the pose runs along Start, Main and End as one track: fraction 0 is the previous pose,
    /// fraction 1 the current one, and equal fractions cover equal distances, across a segment boundary too.</summary>
    [Fact]
    public void SamplesInterpolateAlongTheSegmentTrackAcrossBoundaries()
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        Array.Fill(slots, new CreatureAnimationTiming
        {
            ResourceType = 6, FrameCount = 30, FramesPerSecond = 20,
            Flags = CreatureAnimationFlags.StartSegment | CreatureAnimationFlags.EndSegment,
            StartSegmentFrames = 7, EndSegmentFrames = 9,
        });
        CreatureDef definition = PressFixture.Database().CreatureById(1) with { ArtSlots = slots, Flags = 0 };
        var preview = new FrontEndCreaturePreview(definition, PlayerIds.FirstKeeper, new SimRandom(new CountingRandom(0)), GameTick.Zero);
        static float Track(FrontEndPreviewPose pose)
        {
            return (int)pose.Segment + pose.Phase;
        }

        int startToMain = 0, mainToEnd = 0;
        for (int tick = 0; tick < 200; tick++)
        {
            preview.Update(new GameTick(tick));
            FrontEndPreviewSegment from = Segment(preview.Clock.PreviousFlags);
            FrontEndPreviewSegment to = Segment(preview.Clock.Flags);
            if (to < from || (to == from && preview.Clock.Phase < preview.Clock.PreviousPhase))
            {
                continue; // a new action began: its start is not on the previous clip's track
            }

            startToMain += from == FrontEndPreviewSegment.Start && to == FrontEndPreviewSegment.Main ? 1 : 0;
            mainToEnd += from == FrontEndPreviewSegment.Main && to == FrontEndPreviewSegment.End ? 1 : 0;
            FrontEndPreviewPose first = preview.Sample(0), last = preview.Sample(1);
            Assert.Equal(from, first.Segment);
            Assert.Equal(preview.Clock.PreviousPhase / (float)Fp32.One, first.Phase, 4);
            Assert.Equal(to, last.Segment);
            Assert.Equal(preview.Clock.Phase / (float)Fp32.One, last.Phase, 4);
            foreach (float fraction in new[] { 0.25f, 0.5f, 0.75f })
            {
                Assert.Equal(Track(first) + ((Track(last) - Track(first)) * fraction), Track(preview.Sample(fraction)), 3);
            }
        }

        Assert.True(startToMain > 0 && mainToEnd > 0, $"crossings: start->main {startToMain}, main->end {mainToEnd}");
    }

    private static FrontEndPreviewSegment Segment(ActionAnimationFlags flags)
    {
        return (flags & ActionAnimationFlags.InStart) != 0 ? FrontEndPreviewSegment.Start
            : (flags & ActionAnimationFlags.InEnd) != 0 ? FrontEndPreviewSegment.End : FrontEndPreviewSegment.Main;
    }

    private static CreatureDef Definition()
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        Array.Fill(slots, new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 });
        return PressFixture.Database().CreatureById(1) with { ArtSlots = slots, Flags = 0 };
    }

    private sealed class CountingRandom : IRandomAlgorithm
    {
        private readonly int _draw;

        public CountingRandom(int draw)
        {
            _draw = draw;
        }

        public int Calls { get; private set; }

        public int NextInt(int exclusiveMax)
        {
            Calls++;
            return _draw % exclusiveMax;
        }

        public void HashInto(ref Hash64 hash)
        {
            hash.Add(Calls);
        }
    }
}
