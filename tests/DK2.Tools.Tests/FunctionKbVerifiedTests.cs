// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Diagnostics;
using DK2.Tools;

namespace DK2.Tools.Tests;

/// <summary>The <c>verified:</c> stamp of a function record and its gate (ADR-0833).</summary>
public sealed class FunctionKbVerifiedTests
{
    const string RecordPath = "docs/research/functions/0050EA70.md";
    const string Code = "src/DK2.Simulation/WorldState.cs";

    /// <summary>The shared sample as a record of the given status, with header lines added after its last one.</summary>
    static FunctionRecord Parse(string status, List<string> errors, params string[] headerLines)
    {
        string text = FunctionKbTests.Sample.Replace("\r\n", "\n")
            .Replace("status: READ", "status: " + status)
            .Replace("implements: tools/worldlog.py", string.Join("\n", ["implements: " + Code, .. headerLines]));
        return FunctionKb.Parse(RecordPath, text.Split('\n'), errors);
    }

    static FunctionRecord Stamped(string status, params string[] headerLines)
    {
        var errors = new List<string>();
        FunctionRecord record = Parse(status, errors, headerLines);
        Assert.Empty(errors);
        return record;
    }

    static string OnlyError(string status, params string[] headerLines)
    {
        var errors = new List<string>();
        Parse(status, errors, headerLines);
        return Assert.Single(errors);
    }

    [Fact]
    public void ARecordWithoutAStampIsUnverified()
    {
        Assert.Null(Stamped("BUILT").Verified);
    }

    [Fact]
    public void ParsesTheStampAndItsGaps()
    {
        FunctionRecord r = Stamped("PARTIAL",
            "verified: 2026-12-16 43d796f47 not-ok",
            "gap: Q940 the step back skips the step test 0x0048EBF0",
            "gap: won't build: the debug arm writes MESSAGE.LOG");
        Assert.NotNull(r.Verified);
        Assert.Equal("2026-12-16", r.Verified.Date);
        Assert.Equal("43d796f47", r.Verified.Commit);
        Assert.Equal(Verification.NotOk, r.Verified.Verdict);
        Assert.Equal(2, r.Verified.Gaps.Count);
        Assert.Equal("Q940", r.Verified.Gaps[0].Question);
        Assert.False(r.Verified.Gaps[0].WontBuild);
        Assert.True(r.Verified.Gaps[1].WontBuild);
        Assert.Equal("the debug arm writes MESSAGE.LOG", r.Verified.Gaps[1].Text);
    }

    [Theory]
    [InlineData("verified: 2026-12-16 43d796f47 fine")]            // not a verdict
    [InlineData("verified: 16.12.2026 43d796f47 ok")]              // not an ISO date
    [InlineData("verified: 2026-13-40 43d796f47 ok")]              // not a day
    [InlineData("verified: 2026-12-16 HEAD ok")]                   // a ref moves; a stamp names a commit
    [InlineData("verified: 2026-12-16 ok")]                        // no commit
    [InlineData("verified: 2026-12-16 43d796f ok")]                // seven digits grow ambiguous
    public void RejectsAMalformedStamp(string line)
    {
        Assert.Contains("is not 'YYYY-MM-DD <commit> ok|not-ok|not-needed", OnlyError("BUILT", line), StringComparison.Ordinal);
    }

    [Fact]
    public void AGapIsTrackedOrDeclaredNotBuilt()
    {
        string error = OnlyError("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q940 the step test", "gap: the step back is not modelled");
        Assert.Contains("neither 'Q<number> text' nor", error, StringComparison.Ordinal);
    }

    [Fact]
    public void AGapWithoutAStampIsAnError()
    {
        Assert.Contains("'gap' without a 'verified' line", OnlyError("PARTIAL", "gap: Q940 the step test"), StringComparison.Ordinal);
    }

    /// <summary>The owner's rule: a record cannot say BUILT while its own check says something is missing.</summary>
    [Fact]
    public void BuiltWithANotOkVerdictIsAFinding()
    {
        string error = OnlyError("BUILT", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q940 the bar is not hoverable");
        Assert.Contains("status BUILT but verified not-ok", error, StringComparison.Ordinal);
        Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q940 the bar is not hoverable");
    }

    [Fact]
    public void AVerifiedPartialRecordListsItsGaps()
    {
        Assert.Contains("status PARTIAL and verified, but no gap:", OnlyError("PARTIAL", "verified: 2026-12-16 43d796f47 ok"), StringComparison.Ordinal);
        Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 ok", "gap: won't build: the network arm");
    }

    [Fact]
    public void NotOkNeedsAGapAndOkTakesNoOpenOne()
    {
        Assert.Contains("verified not-ok lists no gap:", OnlyError("READ", "verified: 2026-12-16 43d796f47 not-ok"), StringComparison.Ordinal);
        Assert.Contains("verified ok but a gap: names an open question",
            OnlyError("PARTIAL", "verified: 2026-12-16 43d796f47 ok", "gap: Q940 the step test"), StringComparison.Ordinal);
        Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok");
        Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok", "gap: won't build: the debug arm");
    }

    [Fact]
    public void NotNeededGivesItsReasonAndOnlyItDoes()
    {
        Assert.Equal("getter of one field", Stamped("BUILT", "verified: 2026-12-16 43d796f47 not-needed getter of one field").Verified!.Reason);
        Assert.Contains("gives no reason", OnlyError("BUILT", "verified: 2026-12-16 43d796f47 not-needed"), StringComparison.Ordinal);
        Assert.Contains("only not-needed takes a reason", OnlyError("BUILT", "verified: 2026-12-16 43d796f47 ok reached by a test"), StringComparison.Ordinal);
        Assert.Contains("a check that found gaps is not-ok",
            OnlyError("BUILT", "verified: 2026-12-16 43d796f47 not-needed thin wrapper", "gap: Q940 the step test"), StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordWithNoCodeOfOursCannotBeOk()
    {
        Assert.Contains("status READ but verified ok", OnlyError("READ", "verified: 2026-12-16 43d796f47 ok"), StringComparison.Ordinal);
        Assert.Contains("status SUPERSEDED but verified ok", OnlyError("SUPERSEDED", "verified: 2026-12-16 43d796f47 ok"), StringComparison.Ordinal);
    }

    /// <summary>The way round the gap list that a review found: calling the check unnecessary.</summary>
    [Fact]
    public void APartialRecordCannotBeNotNeeded()
    {
        Assert.Contains("status PARTIAL but verified not-needed", OnlyError("PARTIAL", "verified: 2026-12-16 43d796f47 not-needed trivial"), StringComparison.Ordinal);
        Stamped("READ", "verified: 2026-12-16 43d796f47 not-needed nothing of ours depends on it");
    }

    [Fact]
    public void TwoStampsAreAnError()
    {
        Assert.Contains("'verified' given 2 times", OnlyError("BUILT", "verified: 2026-12-16 43d796f47 ok", "verified: 2026-12-17 43d796f47 ok"), StringComparison.Ordinal);
    }

    [Fact]
    public void StampingARecordNeedsAHistoryLineThatDay()
    {
        FunctionRecord before = Stamped("BUILT");
        FunctionRecord now = Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok");
        var today = new DateOnly(2026, 12, 16);
        Assert.Single(FunctionKb.HistoryRequired(now, before, today));
        FunctionRecord dated = now with { History = [.. now.History, new HistoryEntry("2026-12-16", "claude", "verified ok at 43d796f47")] };
        Assert.Empty(FunctionKb.HistoryRequired(dated, before, today));
        // A gap added to an existing stamp is a changed verdict too.
        FunctionRecord regapped = Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok", "gap: won't build: the debug arm");
        Assert.Single(FunctionKb.HistoryRequired(regapped, now, new DateOnly(2026, 12, 17)));
    }

    static readonly string[] Questions =
    [
        "| # | Question | Status | Blocking |",
        "|---|---|---|---|",
        "| Q940 | **Does the step back test the step?** | OPEN: read, not built. | the Prison bars |",
        @"| Q941 | **Is the bar hoverable \| clickable?** | BUILT (ADR-0834): the picker keeps the bar. | nothing |",
        "| Q37a | **A suffixed row** | **ANSWERED** (binary, 2026-10-01). | nothing |",
        "| Q942 | **Is the limit scaled?** | ANSWERED (binary, 2026-12-16) and BUILT (hash 629): yes. | nothing |",
        "| Q943 | **How often does it roll?** | **ANSWERED (binary, 2026-09-07): once per insertion.** Live divergence: ours rolls each second. Not BUILT. | the Prison |",
        "| Q944 | **Is the gather built?** | PARTLY BUILT (ADR-0487), the far seams are not. | mining |",
    ];

    [Fact]
    public void QuestionRowsGiveTheirIdAndState()
    {
        Dictionary<string, string> states = FunctionKb.QuestionStates(Questions);
        Assert.Equal(6, states.Count);
        Assert.Equal("OPEN", states["Q940"]);
        Assert.Equal("BUILT (ADR-0834)", states["Q941"]);        // the escaped pipe does not split the cell
        Assert.Equal("ANSWERED (binary, 2026-10-01)", states["Q37a"]);
    }

    /// <summary>The 004B2030 failure: a gap written into a record and tracked nowhere.</summary>
    [Fact]
    public void AGapMustNameARowOfTheOpenQuestions()
    {
        Dictionary<string, string> states = FunctionKb.QuestionStates(Questions);
        FunctionRecord tracked = Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q940 the step test", "gap: won't build: the debug arm");
        FunctionRecord untracked = Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q999 the step test");
        Assert.Empty(FunctionKb.UntrackedGaps([tracked], states));
        Assert.Contains("gap names Q999, which is not a row", Assert.Single(FunctionKb.UntrackedGaps([tracked, untracked], states)), StringComparison.Ordinal);
    }

    [Fact]
    public void AGapWhoseQuestionClosedIsNoted()
    {
        Dictionary<string, string> states = FunctionKb.QuestionStates(Questions);
        FunctionRecord open = Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q940 the step test");
        FunctionRecord closed = Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q941 the bar is not hoverable");
        Assert.Contains("gap Q941 is BUILT", Assert.Single(FunctionKb.ClosedGaps([open, closed], states)), StringComparison.Ordinal);
    }

    /// <summary>A row that knows DK2's answer still tracks the work until it says built.</summary>
    [Fact]
    public void AnAnsweredQuestionIsStillOpenWorkUntilItIsBuilt()
    {
        Dictionary<string, string> states = FunctionKb.QuestionStates(Questions);
        FunctionRecord answered = Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q37a the answer is known", "gap: Q943 rolls each second",
            "gap: Q944 the far seams");
        FunctionRecord built = Stamped("PARTIAL", "verified: 2026-12-16 43d796f47 not-ok", "gap: Q942 the limit is not scaled");
        Assert.Empty(FunctionKb.ClosedGaps([answered], states));
        Assert.Contains("gap Q942 is BUILT", Assert.Single(FunctionKb.ClosedGaps([built], states)), StringComparison.Ordinal);
    }

    static readonly IReadOnlySet<string> Held = new HashSet<string>(StringComparer.Ordinal) { Code, "src/DK2.Simulation/Other.cs" };
    static readonly IReadOnlySet<string> Nothing = new HashSet<string>(StringComparer.Ordinal);

    static StampState State(FunctionRecord record, IReadOnlySet<string>? held, IReadOnlySet<string> changed)
    {
        return Assert.Single(FunctionKb.StampStates([record], _ => held is null ? null : (held, changed)));
    }

    [Fact]
    public void AStampIsStaleOnceAnImplementsFileChangesAfterItsCommit()
    {
        FunctionRecord r = Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok");
        Assert.False(State(r, Held, Nothing).Stale);
        Assert.False(State(r, Held, new HashSet<string> { "src/DK2.Simulation/Other.cs" }).Stale);   // not on its implements: lines
        StampState stale = State(r, Held, new HashSet<string> { Code });
        Assert.True(stale.Stale);
        Assert.Equal([Code], stale.ChangedSince);
        Assert.Contains("changed since or absent from 43d796f47: " + Code, stale.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileTheStampedCommitLacksAndAnUnknownCommitAreStale()
    {
        FunctionRecord r = Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok");
        Assert.True(State(r, Nothing, Nothing).Stale);                       // the file came after the stamped commit
        StampState unknown = State(r, null, Nothing);
        Assert.True(unknown.Stale);
        Assert.Contains("names no one commit of this clone", unknown.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void ACommaListOfImplementsFilesIsSplit()
    {
        FunctionRecord r = Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok") with { Implements = [Code + ", src/DK2.Simulation/Other.cs"] };
        Assert.Equal([Code, "src/DK2.Simulation/Other.cs"], FunctionKb.StampedFiles(r));
        Assert.Equal(["src/DK2.Simulation/Other.cs"], State(r, Held, new HashSet<string> { "src/DK2.Simulation/Other.cs" }).ChangedSince);
    }

    /// <summary>A stale stamp blocks only the change that touches its record; every other one is reported.</summary>
    [Fact]
    public void AStaleStampFailsOnlyOnARecordTheChangeTouches()
    {
        FunctionRecord r = Stamped("BUILT", "verified: 2026-12-16 43d796f47 ok");
        StampState stale = State(r, Held, new HashSet<string> { Code });
        Assert.Empty(FunctionKb.StaleTouched([stale], new HashSet<string> { Code }));
        string finding = Assert.Single(FunctionKb.StaleTouched([stale], new HashSet<string> { RecordPath }));
        Assert.Contains("verified stamp is stale", finding, StringComparison.Ordinal);
        Assert.Empty(FunctionKb.StaleTouched([State(r, Held, Nothing)], new HashSet<string> { RecordPath }));
    }

    [Fact]
    public void CountsSortStampsByVerdictAndStaleOnesApart()
    {
        FunctionRecord At(string address, string status, params string[] lines)
        {
            return Stamped(status, lines) with { Address = address, RelativePath = $"docs/research/functions/{address}.md" };
        }

        FunctionRecord ok = At("00401000", "BUILT", "verified: 2026-12-16 aaaaaaaaa ok");
        FunctionRecord notOk = At("00401010", "PARTIAL", "verified: 2026-12-16 aaaaaaaaa not-ok", "gap: Q940 the step test");
        FunctionRecord skipped = At("00401020", "BUILT", "verified: 2026-12-16 aaaaaaaaa not-needed getter of one field");
        FunctionRecord stale = At("00401030", "BUILT", "verified: 2026-12-01 bbbbbbbbb ok");
        FunctionRecord unverified = At("00401040", "PARTIAL");
        FunctionRecord read = At("00401050", "READ") with { Implements = [] };
        FunctionRecord[] records = [ok, notOk, skipped, stale, unverified, read];
        List<StampState> states = FunctionKb.StampStates(records, c => c == "aaaaaaaaa" ? (Held, Nothing) : (Held, new HashSet<string> { Code }));

        VerifiedCounts counts = FunctionKb.Count(records, states);

        Assert.Equal(new VerifiedCounts(Ok: 1, NotOk: 1, NotNeeded: 1, Stale: 1, Unverified: 1, Mirrored: 5), counts);
        Assert.Equal("verified ok 1, not-ok 1, not-needed 1, stale 1, unverified 1 of 5 BUILT and PARTIAL", counts.ToString());
    }

    /// <summary>The git half, on a repository made for the test: a stamp holds until the file it covers is edited,
    /// in the tree or in the index, and a commit the clone lacks is stale.</summary>
    [Fact]
    public void StampsAreReadAgainstTheRealRepository()
    {
        string root = NewRepository();
        Directory.CreateDirectory(Path.Combine(root, "src", "DK2.Simulation"));
        try
        {
            File.WriteAllText(Path.Combine(root, Code), "// one\n");
            Git(root, "add", "-A");
            Git(root, "commit", "-q", "--no-verify", "-m", "one");
            string commit = Git(root, "rev-parse", "--short=9", "HEAD").Trim();
            FunctionRecord r = Stamped("BUILT", $"verified: 2026-12-16 {commit} ok");
            FunctionRecord lost = Stamped("BUILT", "verified: 2026-12-16 0123456789abcdef0123456789abcdef01234567 ok");

            Assert.False(Assert.Single(FunctionKbCommand.Stamps(root, [r], staged: false)).Stale);
            Assert.True(Assert.Single(FunctionKbCommand.Stamps(root, [lost], staged: false)).Stale);

            File.WriteAllText(Path.Combine(root, Code), "// two\n");
            Assert.True(Assert.Single(FunctionKbCommand.Stamps(root, [r], staged: false)).Stale);
            Assert.False(Assert.Single(FunctionKbCommand.Stamps(root, [r], staged: true)).Stale);    // not staged yet
            Git(root, "add", "-A");
            Assert.True(Assert.Single(FunctionKbCommand.Stamps(root, [r], staged: true)).Stale);

            Git(root, "commit", "-q", "--no-verify", "-m", "two");
            Assert.True(Assert.Single(FunctionKbCommand.Stamps(root, [r], staged: false)).Stale);   // committed after the stamp

            // A range check judges the stamp as of the commit that last touched the record: stamped in "record",
            // the code edited afterwards in "three", so the range's own change to the record was not stale.
            string two = Git(root, "rev-parse", "--short=9", "HEAD").Trim();
            FunctionRecord ranged = Stamped("BUILT", $"verified: 2026-12-17 {two} ok");
            Directory.CreateDirectory(Path.Combine(root, "docs", "research", "functions"));
            File.WriteAllText(Path.Combine(root, RecordPath), "stamped\n");
            Git(root, "add", "-A");
            Git(root, "commit", "-q", "--no-verify", "-m", "record");
            File.WriteAllText(Path.Combine(root, Code), "// three\n");
            Git(root, "add", "-A");
            Git(root, "commit", "-q", "--no-verify", "-m", "three");
            StampState later = Assert.Single(FunctionKbCommand.Stamps(root, [ranged], staged: false));
            Assert.True(later.Stale);
            Assert.False(FunctionKbCommand.StaleAsLastCommitted(root, two, later));
            File.WriteAllText(Path.Combine(root, RecordPath), "touched again\n");
            Git(root, "add", "-A");
            Git(root, "commit", "-q", "--no-verify", "-m", "record again");
            Assert.True(FunctionKbCommand.StaleAsLastCommitted(root, two, later));

            // A file moved without an edit is still gone from the path the record names.
            string second = Git(root, "rev-parse", "--short=9", "HEAD").Trim();
            FunctionRecord restamped = Stamped("BUILT", $"verified: 2026-12-17 {second} ok");
            Assert.False(Assert.Single(FunctionKbCommand.Stamps(root, [restamped], staged: false)).Stale);
            Git(root, "mv", Code, "src/DK2.Simulation/Moved.cs");
            Assert.True(Assert.Single(FunctionKbCommand.Stamps(root, [restamped], staged: true)).Stale);
            Assert.True(Assert.Single(FunctionKbCommand.Stamps(root, [restamped], staged: false)).Stale);
        }
        finally
        {
            Remove(root);
        }
    }

    internal static void Write(string root, string relative, string text)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.Replace("\r\n", "\n"));
    }

    internal static string NewRepository()
    {
        string root = Path.Combine(Path.GetTempPath(), "dk2-kb-verified-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Git(root, "init", "-q");
        Git(root, "config", "user.email", "test@example.invalid");
        Git(root, "config", "user.name", "test");
        Git(root, "config", "commit.gpgsign", "false");
        Git(root, "config", "core.autocrlf", "false");
        return root;
    }

    internal static void Remove(string root)
    {
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);   // git marks its objects read-only
        }

        Directory.Delete(root, recursive: true);
    }

    internal static string Commit(string root, string message)
    {
        Git(root, "add", "-A");
        Git(root, "commit", "-q", "--no-verify", "-m", message);
        return Git(root, "rev-parse", "--short=9", "HEAD").Trim();
    }

    /// <summary>The record <c>kb check</c> reads in the repository test: BUILT, mirrored by <see cref="Code"/>.</summary>
    static string RecordText(string commit, string gap = "", string extraBody = "")
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string[] stamp = gap.Length > 0 ? [$"verified: {today} {commit} not-ok", "gap: " + gap] : [$"verified: {today} {commit} ok"];
        return FunctionKbTests.Sample.Replace("\r\n", "\n")
            .Replace("status: READ", gap.Length > 0 ? "status: PARTIAL" : "status: BUILT")
            .Replace("implements: tools/worldlog.py", string.Join("\n", ["implements: " + Code, .. stamp]))
            .Replace("which is how the offsets were pinned.", "which is how the offsets were pinned." + extraBody)
            + $"\n- {today} claude: deep check at {commit}.\n";
    }

    /// <summary><c>kb check</c> itself, on a repository made for the test: a stale stamp is reported until the
    /// change touches its record, in the tree, in the index and over a pushed range; a gap needs its question row.</summary>
    [Fact]
    public void KbCheckFailsAStaleStampOnlyWhenTheChangeTouchesItsRecord()
    {
        string root = NewRepository();
        try
        {
            Write(root, Code, "// one\n");
            Write(root, "docs/research/debug-dumpers.md", "# Debug dumpers\n\n## World log\ntext\n");
            Write(root, FunctionKb.QuestionsFile, "| # | Question | Status | Blocking |\n|---|---|---|---|\n| Q940 | **Open?** | OPEN: yes. | nothing |\n");
            string one = Commit(root, "one");

            Write(root, RecordPath, RecordText(one));
            Assert.Equal(0, FunctionKbCommand.Check(root, ["check"]));                 // a fresh stamp on a new record
            Commit(root, "stamp");

            Write(root, Code, "// two\n");
            Assert.Equal(0, FunctionKbCommand.Check(root, ["check"]));                 // stale, but the record is not in the change
            Write(root, RecordPath, RecordText(one, extraBody: " Re-read."));
            Assert.Equal(1, FunctionKbCommand.Check(root, ["check"]));                 // stale and touched
            Git(root, "add", "-A");
            Assert.Equal(1, FunctionKbCommand.Check(root, ["check", "--staged"]));     // the commit hook's view
            Git(root, "reset", "-q");
            Git(root, "checkout", "--", RecordPath);

            string two = Commit(root, "two");
            Assert.Equal(0, FunctionKbCommand.Check(root, ["check", "--since", one])); // the range stamped it while fresh
            Write(root, RecordPath, RecordText(two));
            Assert.Equal(0, FunctionKbCommand.Check(root, ["check"]));                 // checked again and restamped
            Commit(root, "restamp");
            Assert.Equal(0, FunctionKbCommand.Check(root, ["check", "--since", one]));

            Write(root, RecordPath, RecordText(two, gap: "Q999 the step test"));
            Assert.Equal(1, FunctionKbCommand.Check(root, ["check"]));                 // a gap no question row tracks
            Write(root, RecordPath, RecordText(two, gap: "Q940 the step test"));
            Assert.Equal(0, FunctionKbCommand.Check(root, ["check"]));

            Git(root, "rm", "-q", Code);
            Assert.True(Assert.Single(FunctionKbCommand.Stamps(root, [Stamped("BUILT", $"verified: 2026-12-17 {two} ok")], staged: true)).Stale);   // a deleted file
        }
        finally
        {
            Remove(root);
        }
    }

    internal static string Git(string root, params string[] arguments)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in arguments)
        {
            psi.ArgumentList.Add(a);
        }

        using Process process = Process.Start(psi) ?? throw new InvalidOperationException("git did not start");
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        errors.Wait();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {errors.Result}");
        return output;
    }
}
