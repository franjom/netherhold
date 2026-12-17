// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Globalization;
using System.Text.RegularExpressions;

namespace DK2.Tools;

/// <summary>One <c>gap:</c> line of a stamp: work tracked by an open-question row, or a part declared not to be built.</summary>
public sealed record VerificationGap(string Question, string Text)
{
    /// <summary>A gap with no question is a declared deviation ("won't build: reason").</summary>
    public bool WontBuild
    {
        get
        {
            return Question.Length == 0;
        }
    }
}

/// <summary>A record's <c>verified:</c> stamp (ADR-0833): the day of the deep check, the commit whose code was
/// checked, the verdict, the reason a check was not needed, and the gaps it found.</summary>
public sealed record Verification(string Date, string Commit, string Verdict, string Reason, IReadOnlyList<VerificationGap> Gaps)
{
    public const string Ok = "ok", NotOk = "not-ok", NotNeeded = "not-needed";

    /// <summary>The stamp as one string, for the header comparison that asks for a History line.</summary>
    public string Key
    {
        get
        {
            return string.Join("|", Date, Commit, Verdict, Reason, string.Join("|", Gaps.Select(g => g.Question + " " + g.Text)));
        }
    }
}

/// <summary>Where a stamp stands against the tree: fresh, or stale because the commit is unknown here or a
/// file on the record's <c>implements:</c> lines differs from it.</summary>
public sealed record StampState(FunctionRecord Record, bool CommitKnown, IReadOnlyList<string> ChangedSince)
{
    public bool Stale
    {
        get
        {
            return !CommitKnown || ChangedSince.Count > 0;
        }
    }

    public string Why
    {
        get
        {
            return CommitKnown
                ? $"changed since or absent from {Record.Verified!.Commit}: {string.Join(", ", ChangedSince)}"
                : $"{Record.Verified!.Commit} names no one commit of this clone";
        }
    }
}

/// <summary>The counts <c>kb check</c>, <c>kb verified</c> and <c>status</c> print. The first four count every
/// stamped record, a READ one included, a stale stamp as stale whatever its verdict; unverified counts the BUILT
/// and PARTIAL records with no stamp, of <c>Mirrored</c> such records.</summary>
public sealed record VerifiedCounts(int Ok, int NotOk, int NotNeeded, int Stale, int Unverified, int Mirrored)
{
    public override string ToString()
    {
        return $"verified ok {Ok}, not-ok {NotOk}, not-needed {NotNeeded}, stale {Stale}, unverified {Unverified} of {Mirrored} BUILT and PARTIAL";
    }
}

public static partial class FunctionKb
{
    public const string QuestionsFile = "docs/research/open-questions.md";
    const string WontBuildPrefix = "won't build:";
    /// <summary>A Status cell's opening that says the question no longer tracks open work. ANSWERED alone does
    /// not: a row can know DK2's answer and still name a live divergence. "ANSWERED ... and BUILT" does.</summary>
    [GeneratedRegex(@"(?<!PARTLY |NOT |HALF )\b(BUILT|CLOSED|WITHDRAWN|SUPERSEDED|CUT)\b")] private static partial Regex ClosedRx();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2}) ([0-9a-f]{9,40}) (ok|not-ok|not-needed)(?: (.+))?$")] private static partial Regex StampRx();
    [GeneratedRegex(@"^(Q\d+[a-z]?) (\S.*)$")] private static partial Regex TrackedGapRx();
    [GeneratedRegex(@"^\| (Q\d+[a-z]?) \|")] private static partial Regex QuestionRowRx();
    [GeneratedRegex(@"(?<!\\)\|")] private static partial Regex CellRx();

    /// <summary>Parses the <c>verified:</c> and <c>gap:</c> header lines and holds the stamp to the record's status.
    /// Every problem is appended to <paramref name="errors"/>; null when the record has no stamp.</summary>
    static Verification? ParseVerified(string path, IReadOnlyList<string> stamps, IReadOnlyList<string> gapLines,
        string status, List<string> errors)
    {
        if (stamps.Count == 0)
        {
            if (gapLines.Count > 0)
            {
                errors.Add($"{path}: 'gap' without a 'verified' line: a gap belongs to the check that found it");
            }

            return null;
        }

        if (stamps.Count > 1)
        {
            errors.Add($"{path}: 'verified' given {stamps.Count} times");
        }

        Match m = StampRx().Match(stamps[0]);
        if (!m.Success || !DateOnly.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            errors.Add($"{path}: verified '{stamps[0]}' is not 'YYYY-MM-DD <commit> ok|not-ok|not-needed [reason]' (commit: 9 to 40 lower-case hex digits)");
            return null;
        }

        var gaps = new List<VerificationGap>();
        foreach (string line in gapLines)
        {
            Match tracked = TrackedGapRx().Match(line);
            if (tracked.Success)
            {
                gaps.Add(new VerificationGap(tracked.Groups[1].Value, tracked.Groups[2].Value));
            }
            else if (line.StartsWith(WontBuildPrefix, StringComparison.Ordinal) && line.Length > WontBuildPrefix.Length + 1)
            {
                gaps.Add(new VerificationGap("", line[WontBuildPrefix.Length..].Trim()));
            }
            else
            {
                errors.Add($"{path}: gap '{line}' is neither 'Q<number> text' nor \"{WontBuildPrefix} reason\"");
            }
        }

        var stamp = new Verification(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, gaps);
        errors.AddRange(StampProblems(stamp, status).Select(p => $"{path}: {p}"));
        return stamp;
    }

    /// <summary>What a stamp may not say, given the verdict and the record's status.</summary>
    static IEnumerable<string> StampProblems(Verification stamp, string status)
    {
        bool tracked = stamp.Gaps.Any(g => !g.WontBuild);
        switch (stamp.Verdict)
        {
            case Verification.NotNeeded:
                if (stamp.Reason.Length == 0)
                {
                    yield return "verified not-needed gives no reason after the verdict";
                }

                if (stamp.Gaps.Count > 0)
                {
                    yield return "verified not-needed lists gaps; a check that found gaps is not-ok";
                }

                // Otherwise a partly mirrored function could shed its gap list by calling the check unnecessary.
                if (status == "PARTIAL")
                {
                    yield return "status PARTIAL but verified not-needed: a partly mirrored function has gaps to list";
                }

                yield break;
            case Verification.NotOk when stamp.Gaps.Count == 0:
                yield return "verified not-ok lists no gap: line";
                break;
            case Verification.Ok when tracked:
                yield return "verified ok but a gap: names an open question; open work is not-ok";
                break;
            default:
                break;
        }

        if (stamp.Reason.Length > 0)
        {
            yield return $"verified {stamp.Verdict} carries text after the verdict; only not-needed takes a reason";
        }

        if (status == "BUILT" && stamp.Verdict == Verification.NotOk)
        {
            yield return "status BUILT but verified not-ok: build the gaps, or set PARTIAL";
        }

        if (status == "PARTIAL" && stamp.Gaps.Count == 0)
        {
            yield return "status PARTIAL and verified, but no gap: line says what is not mirrored";
        }

        if (status is "READ" or "SUPERSEDED" && stamp.Verdict == Verification.Ok)
        {
            yield return $"status {status} but verified ok: no code of ours mirrors it";
        }
    }

    /// <summary>The ids of the open-question rows, each with the opening of its Status cell: its text up to the
    /// first full stop or colon, emphasis marks dropped.</summary>
    public static Dictionary<string, string> QuestionStates(IEnumerable<string> questionLines)
    {
        var states = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in questionLines)
        {
            Match m = QuestionRowRx().Match(line);
            if (!m.Success)
            {
                continue;
            }

            string[] cells = CellRx().Split(line);
            string cell = cells.Length > 3 ? cells[3].Replace("*", "").Trim() : "";
            int end = cell.IndexOfAny(['.', ':']);
            string state = end < 0 ? cell : cell[..end];
            states.TryAdd(m.Groups[1].Value, state);
        }

        return states;
    }

    /// <summary>A gap must name a row of open-questions.md: a written-down gap that is not tracked as work
    /// is how a known hole stayed open (record 004B2030, 2026-12-16).</summary>
    public static IEnumerable<string> UntrackedGaps(IEnumerable<FunctionRecord> records, IReadOnlyDictionary<string, string> questions)
    {
        foreach (FunctionRecord r in records)
        {
            foreach (VerificationGap gap in r.Verified?.Gaps ?? [])
            {
                if (!gap.WontBuild && !questions.ContainsKey(gap.Question))
                {
                    yield return $"{r.RelativePath}: gap names {gap.Question}, which is not a row of {QuestionsFile}";
                }
            }
        }
    }

    /// <summary>Gaps whose question row has since been answered, built or withdrawn: the record is due a new check.</summary>
    public static IEnumerable<string> ClosedGaps(IEnumerable<FunctionRecord> records, IReadOnlyDictionary<string, string> questions)
    {
        foreach (FunctionRecord r in records)
        {
            foreach (VerificationGap gap in r.Verified?.Gaps ?? [])
            {
                if (!gap.WontBuild && questions.TryGetValue(gap.Question, out string? state) && ClosedRx().Match(state) is { Success: true } closed)
                {
                    yield return $"0x{r.Address}: gap {gap.Question} is {closed.Value}; check the record again and drop the gap";
                }
            }
        }
    }

    /// <summary>The files a stamp covers: the record's <c>implements:</c> lines, a comma list split.</summary>
    public static IEnumerable<string> StampedFiles(FunctionRecord record)
    {
        return record.Implements.SelectMany(i => i.Split(',')).Select(p => p.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.Ordinal);
    }

    /// <summary>The state of every stamped record. <paramref name="commit"/> answers, for a stamp's commit, the
    /// files that commit holds and the files that differ from it now, or null when the clone lacks the commit.</summary>
    public static List<StampState> StampStates(IEnumerable<FunctionRecord> records,
        Func<string, (IReadOnlySet<string> Held, IReadOnlySet<string> Changed)?> commit)
    {
        var states = new List<StampState>();
        foreach (FunctionRecord r in records)
        {
            if (r.Verified is null)
            {
                continue;
            }

            (IReadOnlySet<string> Held, IReadOnlySet<string> Changed)? at = commit(r.Verified.Commit);
            // A file the stamped commit does not hold was added after it, or is not a file path at all.
            List<string> changed = at is null ? [] : [.. StampedFiles(r).Where(f => at.Value.Changed.Contains(f) || !at.Value.Held.Contains(f))];
            states.Add(new StampState(r, at is not null, changed));
        }

        return states;
    }

    public static VerifiedCounts Count(IReadOnlyCollection<FunctionRecord> records, IReadOnlyCollection<StampState> states)
    {
        int Fresh(string verdict)
        {
            return states.Count(s => !s.Stale && s.Record.Verified!.Verdict == verdict);
        }

        int mirrored = records.Count(r => r.Status is "BUILT" or "PARTIAL");
        int unverified = records.Count(r => r.Status is "BUILT" or "PARTIAL" && r.Verified is null);
        return new VerifiedCounts(Fresh(Verification.Ok), Fresh(Verification.NotOk), Fresh(Verification.NotNeeded),
            states.Count(s => s.Stale), unverified, mirrored);
    }

    /// <summary>A stale stamp fails only on a record the change touches: the rest are reported, so one edit to a
    /// shared file does not block every commit until its records are checked again.</summary>
    public static IEnumerable<string> StaleTouched(IEnumerable<StampState> states, ISet<string> changedFiles)
    {
        foreach (StampState s in states)
        {
            if (s.Stale && changedFiles.Contains(s.Record.RelativePath))
            {
                yield return $"{s.Record.RelativePath}: verified stamp is stale ({s.Why}); check the function again and restamp, or remove the verified: and gap: lines";
            }
        }
    }
}
