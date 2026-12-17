// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Tools;

namespace DK2.Tools.Tests;

/// <summary>A verifier's stamp sheet and <c>kb stamp</c>, which writes it into the records (ADR-0840).</summary>
public sealed class FunctionKbStampSheetTests
{
    const string RecordPath = "docs/research/functions/0050EA70.md";
    const string Code = "src/DK2.Simulation/WorldState.cs";
    const string Day = "2026-12-17";

    static readonly string[] Sheet =
    [
        "# unit 03",
        "record: 0050EA70",
        "commit: 0123456789",
        "verdict: not-ok",
        "reach: WorldLogTests.DumpsOnTheCheat (posts the cheat command)",
        "gap: Q940 medium: the step back skips the step test 0x0048EBF0",
        "gap: @names low: the field names past +0x120 are not printed",
        "note: Arms 0x0050EA90 and 0x0050EAC4 are ours.",
        "note: The loop at 0x0050EB10 is not.",
        "",
        "row: @names **Which field names does the dump leave out?** | Those past +0x120 (`0x0050EB10`). | A dump compared line by line.",
    ];

    static string[] Record(string status)
    {
        return FunctionKbTests.Sample.Replace("\r\n", "\n").Replace("status: READ", "status: " + status)
            .Replace("implements: tools/worldlog.py", "implements: " + Code).TrimEnd('\n').Split('\n');
    }

    static StampSheet Parsed(params string[] lines)
    {
        var errors = new List<string>();
        StampSheet sheet = FunctionKb.ParseSheet("u03.sheet", lines, errors);
        Assert.Empty(errors);
        return sheet;
    }

    static string OnlyError(params string[] lines)
    {
        var errors = new List<string>();
        FunctionKb.ParseSheet("u03.sheet", lines, errors);
        return Assert.Single(errors);
    }

    [Fact]
    public void ParsesRecordsGapsAndRows()
    {
        StampSheet sheet = Parsed(Sheet);
        SheetRecord r = Assert.Single(sheet.Records);
        Assert.Equal(("0050EA70", "0123456789", Verification.NotOk, ""), (r.Address, r.Commit, r.Verdict, r.Reason));
        Assert.Equal([new SheetGap("Q940", "medium: the step back skips the step test 0x0048EBF0"), new SheetGap("@names", "low: the field names past +0x120 are not printed")], r.Gaps);
        Assert.Equal("Arms 0x0050EA90 and 0x0050EAC4 are ours. The loop at 0x0050EB10 is not.", r.Note);
        Assert.StartsWith("**Which field names", sheet.Rows["@names"]);
    }

    [Fact]
    public void RejectsWhatTheGateWouldNotTake()
    {
        Assert.Contains("only the owner", OnlyError("record: 0050EA70", "commit: 0123456789", "verdict: not-ok", "reach: none", "gap: won't build: the debug arm"));
        Assert.Contains("no 'row: @x", OnlyError("record: 0050EA70", "commit: 0123456789", "verdict: not-ok", "reach: none", "gap: @x low: text"));
        Assert.Contains("used by no gap", OnlyError("record: 0050EA70", "commit: 0123456789", "verdict: ok", "reach: a test", "", "row: @x **Q?** | known | close"));
        Assert.Contains("no 'reach:'", OnlyError("record: 0050EA70", "commit: 0123456789", "verdict: ok"));
        Assert.Contains("commit must be", OnlyError("record: 0050EA70", "commit: HEAD", "verdict: not-needed a plain accessor"));
        Assert.Contains("a block starts with", OnlyError("commit: 0123456789"));
        Assert.Contains("row must be", OnlyError("row: @x no question | known"));
        Assert.Contains("high|medium|low", OnlyError("record: 0050EA70", "commit: 0123456789", "verdict: not-ok", "reach: none", "gap: Q940 the step test"));
        Assert.Contains("ok needs a real input", OnlyError("record: 0050EA70", "commit: 0123456789", "verdict: ok", "reach: none: no stamped caller yet"));
        Assert.Contains("not a sheet line", OnlyError("record: 0050EA70", "commit: 0123456789", "verdict: not-needed a plain accessor", "status: BUILT"));
    }

    [Fact]
    public void WritesTheStampTheStatusTheNoteAndAHistoryLine()
    {
        StampSheet sheet = Parsed(Sheet);
        var errors = new List<string>();
        string[] text = FunctionKb.ApplyStamp(Record("BUILT"), sheet.Records[0], new Dictionary<string, string> { ["@names"] = "Q998" }, Day, "codex", errors);
        Assert.Empty(errors);

        FunctionRecord r = FunctionKb.Parse(RecordPath, text, errors);
        Assert.Empty(errors);
        Assert.Equal("PARTIAL", r.Status);                                           // a record with an open gap is not BUILT
        Assert.Equal((Day, "0123456789", Verification.NotOk), (r.Verified!.Date, r.Verified.Commit, r.Verified.Verdict));
        Assert.Equal(["Q940", "Q998"], r.Verified.Gaps.Select(g => g.Question));
        Assert.Equal("implements: " + Code, text[Array.IndexOf(text, $"verified: {Day} 0123456789 not-ok") - 1]);
        Assert.Contains($"Deep check {Day} at 0123456789, read once: Arms 0x0050EA90", r.Body);
        Assert.Equal(("codex", $"deep check at 0123456789 (ADR-0833): not-ok, gaps Q940, Q998. Reached by WorldLogTests.DumpsOnTheCheat (posts the cheat command)."),
            (r.History[^1].Agent, r.History[^1].Text));

        // Stamped again after the gaps were built: the old stamp goes, and the record is BUILT.
        var ok = new SheetRecord("0050EA70", "abcdef0123", Verification.Ok, "", "the same test", [], [], "");
        FunctionRecord again = FunctionKb.Parse(RecordPath, FunctionKb.ApplyStamp(text, ok, new Dictionary<string, string>(), Day, "claude", errors), errors);
        Assert.Empty(errors);
        Assert.Equal(("BUILT", "abcdef0123", 0), (again.Status, again.Verified!.Commit, again.Verified.Gaps.Count));
        Assert.Equal(3, again.History.Count);
    }

    [Fact]
    public void ARecheckKeepsTheOwnersWontBuild()
    {
        var errors = new List<string>();
        string[] lines = [.. Record("PARTIAL").SelectMany(l => l == "implements: " + Code
            ? new[] { l, "verified: 2026-12-16 0123456789 not-ok", "gap: Q940 low: old", "gap: won't build: the debug arm writes MESSAGE.LOG" } : [l])];
        var ok = new SheetRecord("0050EA70", "abcdef0123", Verification.Ok, "", "a test", [], [], "");
        FunctionRecord r = FunctionKb.Parse(RecordPath, FunctionKb.ApplyStamp(lines, ok, new Dictionary<string, string>(), Day, "codex", errors), errors);
        Assert.Empty(errors);
        Assert.Equal(("BUILT", "abcdef0123"), (r.Status, r.Verified!.Commit));
        Assert.True(Assert.Single(r.Verified.Gaps).WontBuild);
    }

    [Fact]
    public void ARewrittenFileKeepsItsLineEndingsAndByteOrderMark()
    {
        string path = Path.Combine(Path.GetTempPath(), "dk2-kb-stamp-" + Guid.NewGuid().ToString("N") + ".md");
        try
        {
            File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("address: 0x0050EA70\r\nname: A\r\n")]);
            FunctionKbCommand.WriteKeepingNewlines(path, ["address: 0x0050EA70", "name: B"]);
            Assert.Equal([0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes("address: 0x0050EA70\r\nname: B\r\n")], File.ReadAllBytes(path));

            File.WriteAllText(path, "a\nb\n");
            FunctionKbCommand.WriteKeepingNewlines(path, ["a", "c"]);
            Assert.Equal("a\nc\n"u8.ToArray(), File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AReadRecordGainsItsFilesAndAPlainAccessorKeepsItsStatus()
    {
        var errors = new List<string>();
        var found = new SheetRecord("0050EA70", "0123456789", Verification.NotOk, "", "none", [new SheetGap("Q940", "low: half built")], ["src/DK2.Simulation/Other.cs", Code], "");
        string[] text = FunctionKb.ApplyStamp(Record("READ"), found, new Dictionary<string, string>(), Day, "codex", errors);
        FunctionRecord r = FunctionKb.Parse(RecordPath, text, errors);
        Assert.Empty(errors);
        Assert.Equal("PARTIAL", r.Status);
        Assert.Equal([Code, "src/DK2.Simulation/Other.cs"], r.Implements);

        var accessor = new SheetRecord("0050EA70", "0123456789", Verification.NotNeeded, "a plain accessor", "", [], [], "");
        FunctionRecord kept = FunctionKb.Parse(RecordPath, FunctionKb.ApplyStamp(Record("BUILT"), accessor, new Dictionary<string, string>(), Day, "codex", errors), errors);
        Assert.Empty(errors);
        Assert.Equal(("BUILT", "a plain accessor"), (kept.Status, kept.Verified!.Reason));
    }

    [Fact]
    public void OpensRowsAfterTheLastRowAndHoldsThemToTheLimit()
    {
        string[] questions = ["| ID | Question | Current knowledge | How to close |", "|---|---|---|---|", "| Q939 | **A?** | OPEN: yes. | a test |", "| Q940a | **B?** | OPEN: no. | a test |", "", "## Numbering", "text"];
        Assert.Equal(940, FunctionKb.HighestQuestion(questions));

        var errors = new List<string>();
        string[] added = FunctionKb.AppendRows(questions, [("Q941", "**Which names?** | Those past +0x120. | A dump compared.")], Day, errors);
        Assert.Empty(errors);
        Assert.Equal($"| Q941 | **Which names?** | OPEN (deep check, {Day}; one read): Those past +0x120. | A dump compared. |", added[4]);
        Assert.Equal(["", "## Numbering", "text"], added[5..]);
        Assert.True(FunctionKb.QuestionStates(added).ContainsKey("Q941"));

        FunctionKb.AppendRows(questions, [("Q942", "**Bar?** | a|b | close")], Day, errors);
        Assert.Contains("must be written", Assert.Single(errors));
        errors.Clear();
        Assert.Empty(errors);
        FunctionKb.AppendRows(questions, [("Q942", "**Bar?** | a\\|b | close")], Day, errors);
        Assert.Empty(errors);
        FunctionKb.AppendRows(questions, [("Q942", "**Long?** | " + new string('x', FunctionKb.QuestionRowLimit) + " | close")], Day, errors);
        Assert.Contains("over the limit", Assert.Single(errors));
    }

    /// <summary><c>kb stamp</c> on a repository made for the test: it numbers the new row after the highest
    /// one, writes the record so that <c>kb check</c> passes, and writes nothing when a sheet is refused.</summary>
    [Fact]
    public void KbStampWritesWhatKbCheckAccepts()
    {
        string root = FunctionKbVerifiedTests.NewRepository();
        try
        {
            FunctionKbVerifiedTests.Write(root, Code, "// one\n");
            FunctionKbVerifiedTests.Write(root, "docs/research/debug-dumpers.md", "# Debug dumpers\n\n## World log\ntext\n");
            FunctionKbVerifiedTests.Write(root, FunctionKb.QuestionsFile, "| ID | Question | Current knowledge | How to close |\n|---|---|---|---|\n| Q940 | **Open?** | OPEN: yes. | nothing |\n");
            FunctionKbVerifiedTests.Write(root, RecordPath, string.Join("\n", Record("BUILT")) + "\n");
            string commit = FunctionKbVerifiedTests.Commit(root, "one");
            string today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            string sheet = Path.Combine(root, "u03.sheet");
            string before = File.ReadAllText(Path.Combine(root, RecordPath));

            File.WriteAllLines(sheet, Sheet.Select(l => l.Replace("0123456789", "0123456789abcdef")));      // a commit the clone lacks
            Assert.Equal(1, FunctionKbCommand.Stamp(root, ["stamp", sheet, "--agent", "codex"]));
            Assert.Equal(before, File.ReadAllText(Path.Combine(root, RecordPath)));

            File.WriteAllLines(sheet, Sheet.Select(l => l.Replace("0123456789", commit)));
            Assert.Equal(0, FunctionKbCommand.Stamp(root, ["stamp", sheet, "--agent", "codex", "--dry-run"]));
            Assert.Equal(before, File.ReadAllText(Path.Combine(root, RecordPath)));
            Assert.Equal(0, FunctionKbCommand.Stamp(root, ["stamp", sheet, "--agent", "codex"]));

            Assert.Contains($"| Q941 | **Which field names does the dump leave out?** | OPEN (deep check, {today}; one read): Those past", File.ReadAllText(Path.Combine(root, FunctionKb.QuestionsFile)));
            string after = File.ReadAllText(Path.Combine(root, RecordPath));
            Assert.Contains($"status: PARTIAL\n", after);
            Assert.Contains($"verified: {today} {commit} not-ok\ngap: Q940 medium:", after);
            Assert.Contains("gap: Q941 low: the field names", after);
            Assert.Equal(0, FunctionKbCommand.Check(root, ["check"]));
        }
        finally
        {
            FunctionKbVerifiedTests.Remove(root);
        }
    }
}
