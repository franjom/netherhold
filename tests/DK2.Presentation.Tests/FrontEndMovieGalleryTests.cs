// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art.Textures;
using DK2.Data.Model;
using DK2.Data.Wad;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class FrontEndMovieGalleryTests
{
    [InstallFact]
    public void EveryLockedAndUnlockedThumbnailResolvesInTheShippedArchive()
    {
        using var archive = WadArchive.Open(Path.Combine(Dk2InstallGate.Path, "Data", "FrontEnd.WAD"));
        var index = new WadDirectoryIndex(archive.Entries);
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        foreach (CampaignProfile? profile in new[] { new CampaignProfile(), new CampaignProfile { PlayerLevelStatus = won } })
        {
            var gallery = new FrontEndMovieGallery(profile, _ => true);
            foreach (MovieGalleryEntry row in gallery.Entries)
            {
                Assert.InRange(index.Find(row.Thumbnail + ".png"), 0, archive.Entries.Count - 1);
            }
        }
        Assert.InRange(index.Find("Mov_Shots/M-Hilight.png"), 0, archive.Entries.Count - 1);
    }

    [Fact]
    public void ResetCampaignRefreshRemovesPreviouslyUnlockedMovies()
    {
        var status = new CampaignLevelStatus[40]; status[0] = CampaignLevelStatus.Won;
        var gallery = new FrontEndMovieGallery(new CampaignProfile { PlayerLevelStatus = status }, _ => true);
        Assert.True(gallery.Entries[1].Available);
        gallery.Refresh(new CampaignProfile());
        Assert.False(gallery.Entries[1].Available);
        Assert.True(gallery.Entries[0].Available);
    }

    [Fact]
    public void IntroIsAvailableAndUnwonMoviesUseTheUnavailableThumbnail()
    {
        var gallery = new FrontEndMovieGallery(new CampaignProfile(), _ => true);
        Assert.True(gallery.Entries[0].Available);
        Assert.Equal("Data/Movies/Intro.tgq", gallery.Entries[0].Path);
        Assert.False(gallery.Entries[1].Available);
        Assert.Equal("Mov_Shots/M-Unavailable-0", gallery.Entries[1].Thumbnail);
    }
    [Fact]
    public void AnyWonBranchUnlocksItsMovieButAMissingFileStaysDisabled()
    {
        var status = new CampaignLevelStatus[40]; status[6] = CampaignLevelStatus.Won;
        var profile = new CampaignProfile { PlayerLevelStatus = status };
        var gallery = new FrontEndMovieGallery(profile, _ => true);
        Assert.True(gallery.Entries[6].Available);
        Assert.Equal("Mov_Shots/M-005-0", gallery.Entries[6].Thumbnail);
        Assert.False(new FrontEndMovieGallery(profile, _ => false).Entries[6].Available);
        gallery.ScrollTo(99);
        Assert.Equal(16, gallery.FirstRow);
        Assert.Equal(5, gallery.Visible.Count);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(16, 16)]
    [InlineData(17, 16)]
    [InlineData(99, 16)]
    public void MovieScrollPositionIsClampedToTheNativeRange(int requested, int expected)
    {
        var gallery = new FrontEndMovieGallery(new CampaignProfile(), _ => true);
        gallery.ScrollTo(requested);
        Assert.Equal(expected, gallery.FirstRow);
        Assert.Equal(5, gallery.Visible.Count);
    }

    [Fact]
    public void TheLastVisibleMoviePageEndsWithTheOutro()
    {
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        var profile = new CampaignProfile { PlayerLevelStatus = won };
        var gallery = new FrontEndMovieGallery(profile, _ => true, speech: id => "S" + id, text: id => "X" + id);
        gallery.ScrollTo(99);
        Assert.Equal(16, gallery.FirstRow);
        Assert.Equal(22, gallery.Entries.Count);
        Assert.Equal(5, gallery.Visible.Count);
        Assert.Equal("Data/Movies/Outro.tgq", gallery.Visible[4].Path);
        Assert.Equal("X2843", gallery.Visible[4].Title);
    }

    [Theory]
    [InlineData(0, "Text:77")]
    [InlineData(1, "Speech:1417")]
    [InlineData(20, "Text:2843")]
    [InlineData(21, "")]
    public void IntroAndOutroTitlesComeFromTheTextTableAndTheOthersFromSpeech(int movie, string expectedTitle)
    {
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        var profile = new CampaignProfile { PlayerLevelStatus = won };
        var gallery = new FrontEndMovieGallery(profile, _ => true,
            speech: id => "Speech:" + id, text: id => "Text:" + id);
        Assert.Equal(expectedTitle, gallery.Entries[movie].Title);
        gallery.Refresh(profile);
        Assert.Equal(expectedTitle, gallery.Entries[movie].Title);
    }

    [Fact]
    public void OutroTitleIsEmptyWhenTheGeneralTextProviderIsAbsent()
    {
        CampaignLevelStatus[] won = [.. Enumerable.Repeat(CampaignLevelStatus.Won, 40)];
        var profile = new CampaignProfile { PlayerLevelStatus = won };
        var gallery = new FrontEndMovieGallery(profile, _ => true, speech: id => "Speech:" + id, text: null);
        Assert.Equal("", gallery.Entries[20].Title);
    }
}
