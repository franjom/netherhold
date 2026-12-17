// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Tools;

namespace DK2.Tools.Tests;

/// <summary>The next deep-check slice and its verifier units (<c>kb slice</c>, ADR-0840).</summary>
public sealed class FunctionKbSliceTests
{
    static FunctionRecord Record(string address, string status, string file, bool stamped = false)
    {
        var record = new FunctionRecord($"docs/research/functions/{address}.md", address, "Name_" + address, "role", "STRONGLY INFERRED", status, [], [file], "", []);
        return stamped ? record with { Verified = new Verification("2026-12-17", "0123456789", Verification.Ok, "", []) } : record;
    }

    const string Sim = "src/DK2.Simulation/TrapRules.cs", SimSmall = "src/DK2.Simulation/DoorRules.cs", View = "src/DK2.Presentation/WorldView.cs";

    [Fact]
    public void TakesUnstampedMirroredRecordsFileByFileRulesBeforeTheView()
    {
        FunctionRecord[] records =
        [
            Record("00400001", "BUILT", View), Record("00400002", "BUILT", View), Record("00400003", "BUILT", View),
            Record("00400013", "PARTIAL", Sim), Record("00400011", "BUILT", Sim),
            Record("00400021", "BUILT", SimSmall),
            Record("00400031", "READ", Sim), Record("00400032", "BUILT", Sim, stamped: true),
        ];

        List<SliceEntry> slice = FunctionKb.Slice(records, 10, null);
        // The simulation files first, the one with more open records ahead; inside a file by address.
        Assert.Equal(["00400011", "00400013", "00400021", "00400001", "00400002", "00400003"], slice.Select(e => e.Record.Address));
        Assert.All(slice, e => Assert.Equal("?", e.Tier));
    }

    [Fact]
    public void AFileIsNotSplitUnlessItOpensTheSlice()
    {
        FunctionRecord[] records =
        [
            Record("00400011", "BUILT", Sim), Record("00400012", "BUILT", Sim), Record("00400013", "BUILT", Sim),
            Record("00400021", "BUILT", SimSmall), Record("00400022", "BUILT", SimSmall),
            Record("00400001", "BUILT", View),
        ];

        // Three of one file, then room for one: the file of two is passed over for the file of one.
        Assert.Equal(["00400011", "00400012", "00400013", "00400001"], FunctionKb.Slice(records, 4, null).Select(e => e.Record.Address));
        Assert.Equal(["00400011", "00400012"], FunctionKb.Slice(records, 2, null).Select(e => e.Record.Address));
    }

    [Fact]
    public void UnitsFollowTheInstructionBudgetAndALargeFunctionStandsAlone()
    {
        var sizes = new Dictionary<string, int> { ["00400011"] = 30, ["00400012"] = 700, ["00400013"] = 200, ["00400014"] = 251, ["00400015"] = 10 };
        FunctionRecord[] records = [.. sizes.Keys.Select(a => Record(a, "BUILT", Sim))];

        List<SliceEntry> slice = FunctionKb.Slice(records, 50, sizes);
        Assert.Equal(["S", "L", "M", "L", "S"], slice.Select(e => e.Tier));
        List<List<SliceEntry>> units = FunctionKb.Units(slice);
        Assert.Equal(["00400011", "00400012", "00400013", "00400014", "00400015"], units.Select(u => string.Join("+", u.Select(e => e.Record.Address))));

        var small = new Dictionary<string, int>();
        for (int i = 0; i < 30; i++)
        {
            small[$"004001{i:00}"] = i < 14 ? 20 : 300 - 100;
        }

        List<List<SliceEntry>> packed = FunctionKb.Units(FunctionKb.Slice([.. small.Keys.Select(a => Record(a, "BUILT", Sim))], 50, small));
        Assert.Equal(FunctionKb.UnitRecords, packed[0].Count);                       // the record limit
        Assert.All(packed, u => Assert.True(u.Sum(e => e.Instructions) <= FunctionKb.UnitInstructions));
        Assert.Equal(30, packed.Sum(u => u.Count));

        // Not sized: units by count.
        Assert.Equal([6, 6, 6, 6, 6], FunctionKb.Units(FunctionKb.Slice([.. small.Keys.Select(a => Record(a, "BUILT", Sim))], 50, null)).Select(u => u.Count));
    }
}
