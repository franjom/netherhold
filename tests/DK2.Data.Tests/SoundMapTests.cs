// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Media;
using DK2.TestSupport;

namespace DK2.Data.Tests;

public class SoundMapTests
{
    [InstallFact]
    public void FrontEndNamesTheGuiAndFrontEndArchives()
    {
        Assert.Equal(new[] { @"Global\Gui", @"Global\FrontEnd" },
            BankMap.Read(File.ReadAllBytes(Map("front_endBANK.map"))).Archives.Select(a => a.Name));
    }

    [InstallTheory]
    [InlineData("front_end", 4)]
    [InlineData("options", 18)]
    [InlineData("object_fe_parchment", 13)]
    public void ShippedGroupCountsMatchTheByteSurvey(string bank, int count)
    {
        Assert.Equal(count, SfxMap.Read(File.ReadAllBytes(Map(bank + "SFX.map"))).Groups.Count);
    }

    /// <summary>The event record's mask byte (record <c>+8</c>, <c>0x00608C20</c>): every shipped map carries 0x09, 0x05,
    /// 0x03 or 0x00, and the four 0x00 banks and two test-sound banks are these (OpenKeeper #1490, #1491).</summary>
    [InstallTheory]
    [InlineData("creature_maiden", 0x00)]
    [InlineData("creature_jackinbox", 0x00)]
    [InlineData("trap_jackinbox", 0x00)]
    [InlineData("object_bed", 0x00)]
    [InlineData("options_speech", 0x05)]
    [InlineData("options_music", 0x03)]
    [InlineData("options", 0x09)]
    public void TheEventMaskIsTheShippedVolumeClass(string bank, int mask)
    {
        var map = SfxMap.Read(File.ReadAllBytes(Map(bank + "SFX.map")));
        Assert.All(map.Events, e => Assert.Equal(mask, e.Mask));
        string root = Path.Combine(Dk2InstallGate.Path, "Data", "Sound", "SFX");
        HashSet<byte> seen = [.. Directory.EnumerateFiles(root, "*SFX.map", SearchOption.AllDirectories)
            .SelectMany(f => SfxMap.Read(File.ReadAllBytes(f)).Events).Select(e => e.Mask)];
        Assert.Subset(new HashSet<byte> { 0x00, 0x03, 0x05, 0x09 }, seen);
    }

    [Fact]
    public void TruncatedAndWrongSignatureMapsAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => BankMap.Read(new byte[28]));
        Assert.Throws<InvalidDataException>(() => SfxMap.Read(new byte[28]));
    }

    private static string Map(string name)
    {
        return Path.Combine(Dk2InstallGate.Path, "Data", "Sound", "SFX", "Global", name);
    }
}
