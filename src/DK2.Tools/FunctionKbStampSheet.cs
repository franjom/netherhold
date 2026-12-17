// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text.RegularExpressions;

namespace DK2.Tools;

/// <summary>One gap of a stamp sheet. <paramref name="Target"/> is an existing question (<c>Q947</c>) or a
/// label (<c>@bars</c>) for a row the same sheet opens.</summary>
public sealed record SheetGap(string Target, string Text);

/// <summary>What a verifier found for one record, in the form <c>kb stamp</c> writes into it.</summary>
public sealed record SheetRecord(string Address, string Commit, string Verdict, string Reason, string Reach,
    IReadOnlyList<SheetGap> Gaps, IReadOnlyList<string> Implements, string Note);

/// <summary>A verifier's sheet: its records, and the question rows it opens, by label.</summary>
public sealed record StampSheet(IReadOnlyList<SheetRecord> Records, IReadOnlyDictionary<string, string> Rows);

public static partial class FunctionKb
{
    /// <summary>The docs gate's limit for one row of the questions file.</summary>
    public const int QuestionRowLimit = 800;

    static readonly string[] SheetKeys = ["record", "commit", "verdict", "reach", "gap", "implements", "note"];

    [GeneratedRegex(@"^(Q\d+[a-z]?|@[a-z0-9-]+) ((?:high|medium|low): \S.*)$")] private static partial Regex SheetGapRx();
    /// <summary>A bare bar inside a cell would open a new table column; a sheet writes it as <c>\|</c>.</summary>
    [GeneratedRegex(@"(?<!\\)\|")] private static partial Regex BareBarRx();
    [GeneratedRegex(@"^(@[a-z0-9-]+) (\*\*\S.*\*\* \| \S.* \| \S.*)$")] private static partial Regex SheetRowRx();
    [GeneratedRegex(@"^(ok|not-ok|not-needed)(?: (.+))?$")] private static partial Regex SheetVerdictRx();
    [GeneratedRegex(@"^[0-9A-F]{8}$")] private static partial Regex SheetAddressRx();
    [GeneratedRegex(@"^[0-9a-f]{9,40}$")] private static partial Regex SheetCommitRx();

    /// <summary>Reads a sheet: blocks of <c>key: value</c> lines parted by blank lines, each block one record
    /// and starting with <c>record:</c>; <c>row: @label **Question?** | what is known | how to close</c> lines
    /// anywhere; <c>#</c> comments.</summary>
    public static StampSheet ParseSheet(string name, IEnumerable<string> lines, List<string> errors)
    {
        var records = new List<SheetRecord>();
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, List<string>>? block = null;
        int number = 0, start = 0;
        void Close()
        {
            if (block is not null)
            {
                SheetRecord? record = SheetBlock($"{name}:{start}", block, errors);
                if (record is not null)
                {
                    records.Add(record);
                }
            }

            block = null;
        }

        foreach (string raw in lines)
        {
            number++;
            string line = raw.TrimEnd();
            if (line.Length == 0)
            {
                Close();
                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            int colon = line.IndexOf(": ", StringComparison.Ordinal);
            string key = colon < 0 ? "" : line[..colon], value = colon < 0 ? "" : line[(colon + 2)..].Trim();
            if (key == "row")
            {
                Match row = SheetRowRx().Match(value);
                if (!row.Success)
                {
                    errors.Add($"{name}:{number}: row must be '@label **Question?** | what is known | how to close'");
                }
                else if (!rows.TryAdd(row.Groups[1].Value, row.Groups[2].Value))
                {
                    errors.Add($"{name}:{number}: row {row.Groups[1].Value} is given twice");
                }

                continue;
            }

            if (Array.IndexOf(SheetKeys, key) < 0 || value.Length == 0)
            {
                errors.Add($"{name}:{number}: not a sheet line (keys: {string.Join(", ", SheetKeys)}, row)");
                continue;
            }

            if (block is null)
            {
                if (key != "record")
                {
                    errors.Add($"{name}:{number}: a block starts with 'record: <ADDRESS>'");
                    continue;
                }

                block = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                start = number;
            }

            if (!block.TryGetValue(key, out List<string>? values))
            {
                block[key] = values = [];
            }

            values.Add(value);
        }

        Close();
        foreach (string label in records.SelectMany(r => r.Gaps).Select(g => g.Target).Where(t => t[0] == '@').Distinct(StringComparer.Ordinal))
        {
            if (!rows.ContainsKey(label))
            {
                errors.Add($"{name}: gap label {label} has no 'row: {label} ...' line");
            }
        }

        foreach (string label in rows.Keys.Where(l => !records.Any(r => r.Gaps.Any(g => g.Target == l))))
        {
            errors.Add($"{name}: row {label} is used by no gap");
        }

        return new StampSheet(records, rows);
    }

    static SheetRecord? SheetBlock(string where, Dictionary<string, List<string>> block, List<string> errors)
    {
        int before = errors.Count;
        string One(string key, bool required)
        {
            if (!block.TryGetValue(key, out List<string>? values))
            {
                if (required)
                {
                    errors.Add($"{where}: no '{key}:' line");
                }

                return "";
            }

            if (values.Count > 1)
            {
                errors.Add($"{where}: more than one '{key}:' line");
            }

            return values[0];
        }

        string address = One("record", required: true).Replace("0x", "", StringComparison.Ordinal).ToUpperInvariant();
        if (!SheetAddressRx().IsMatch(address))
        {
            errors.Add($"{where}: record must be eight hex digits");
        }

        string commit = One("commit", required: true);
        if (commit.Length > 0 && !SheetCommitRx().IsMatch(commit))
        {
            errors.Add($"{where}: commit must be 9 to 40 lower-case hex digits");
        }

        Match verdict = SheetVerdictRx().Match(One("verdict", required: true));
        if (!verdict.Success && block.ContainsKey("verdict"))
        {
            errors.Add($"{where}: verdict must be ok, not-ok or 'not-needed <reason>'");
        }

        string reach = One("reach", required: verdict.Success && verdict.Groups[1].Value != Verification.NotNeeded);
        if (verdict.Success && verdict.Groups[1].Value == Verification.Ok && reach.StartsWith("none", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"{where}: ok needs a real input that reaches it; with none, the missing route is a gap");
        }
        var gaps = new List<SheetGap>();
        foreach (string gap in block.GetValueOrDefault("gap") ?? [])
        {
            Match m = SheetGapRx().Match(gap);
            if (gap.StartsWith(WontBuildPrefix, StringComparison.Ordinal))
            {
                errors.Add($"{where}: only the owner decides a \"won't build\"; write the gap against a row and say why it is proposed");
            }
            else if (!m.Success)
            {
                errors.Add($"{where}: gap must be 'Q<number> <high|medium|low>: <text>' or '@label <high|medium|low>: <text>'");
            }
            else
            {
                gaps.Add(new SheetGap(m.Groups[1].Value, m.Groups[2].Value));
            }
        }

        return errors.Count > before ? null
            : new SheetRecord(address, commit, verdict.Groups[1].Value, verdict.Groups[2].Value, reach, gaps,
                block.GetValueOrDefault("implements") ?? [], string.Join(" ", block.GetValueOrDefault("note") ?? []));
    }

    /// <summary>The status a stamped record holds: a record with an open gap is not BUILT, and one with none is.</summary>
    public static string StampedStatus(string status, string verdict)
    {
        return verdict == Verification.NotOk && status is "BUILT" or "READ" ? "PARTIAL"
            : verdict == Verification.Ok && status is "PARTIAL" or "READ" ? "BUILT"
            : status;
    }

    /// <summary>Writes one sheet record into its record's text: the status its verdict gives, the stamp and gap
    /// lines after the <c>implements:</c> lines (an old stamp replaced), the note as a body paragraph and a
    /// History line. <paramref name="questions"/> maps the sheet's labels to the numbers their rows got.</summary>
    public static string[] ApplyStamp(string[] lines, SheetRecord sheet, IReadOnlyDictionary<string, string> questions,
        string date, string agent, List<string> errors)
    {
        int headerEnd = Array.FindIndex(lines, l => l.Trim().Length == 0);
        int history = Array.FindIndex(lines, l => l.Trim() == HistoryHeading);
        if (headerEnd < 0 || history < headerEnd)
        {
            errors.Add($"{sheet.Address}: the record has no header or no {HistoryHeading}");
            return lines;
        }

        string Question(SheetGap gap)
        {
            return gap.Target[0] == '@' ? questions[gap.Target] : gap.Target;
        }

        // An owner's "won't build" outlives a re-check: only the owner takes it back.
        List<string> declared = [.. lines[..headerEnd].Where(l => l.StartsWith("gap: " + WontBuildPrefix, StringComparison.Ordinal))];
        var header = lines[..headerEnd].Where(l => !l.StartsWith("verified:", StringComparison.Ordinal) && !l.StartsWith("gap:", StringComparison.Ordinal)).ToList();
        int status = header.FindIndex(l => l.StartsWith("status: ", StringComparison.Ordinal));
        if (status >= 0)
        {
            header[status] = "status: " + StampedStatus(header[status]["status: ".Length..].Trim(), sheet.Verdict);
        }

        int at = header.FindLastIndex(l => l.StartsWith("implements:", StringComparison.Ordinal)) + 1;
        if (at == 0)
        {
            at = header.Count;
        }

        var stamp = sheet.Implements.Where(i => !header.Contains("implements: " + i)).Select(i => "implements: " + i).ToList();
        stamp.Add($"verified: {date} {sheet.Commit} {sheet.Verdict}{(sheet.Reason.Length > 0 ? " " + sheet.Reason : "")}");
        stamp.AddRange(sheet.Gaps.Select(g => $"gap: {Question(g)} {g.Text}"));
        stamp.AddRange(declared);
        header.InsertRange(at, stamp);

        int historyEnd = Array.FindIndex(lines, history + 1, l => l.StartsWith("## ", StringComparison.Ordinal));
        historyEnd = historyEnd < 0 ? lines.Length : historyEnd;
        int last = Array.FindLastIndex(lines, historyEnd - 1, historyEnd - history, l => l.Trim().Length > 0);
        string gaps = sheet.Gaps.Count == 0 ? "no gap" : "gaps " + string.Join(", ", sheet.Gaps.Select(Question).Distinct(StringComparer.Ordinal));
        string entry = $"- {date} {agent}: deep check at {sheet.Commit} (ADR-0833): {sheet.Verdict}{(sheet.Reason.Length > 0 ? " " + sheet.Reason : "")}, {gaps}"
            + (sheet.Reach.Length > 0 ? $". Reached by {sheet.Reach.TrimEnd('.')}." : ".");

        var text = new List<string>(header);
        text.AddRange(lines[headerEnd..history]);
        if (sheet.Note.Length > 0)
        {
            if (text[^1].Trim().Length > 0)
            {
                text.Add("");
            }

            text.Add($"Deep check {date} at {sheet.Commit}, read once: {sheet.Note}");
            text.Add("");
        }

        text.AddRange(lines[history..(last + 1)]);
        text.Add(entry);
        text.AddRange(lines[(last + 1)..]);
        return [.. text];
    }

    /// <summary>The highest question number among the rows of the given copies of the questions file.</summary>
    public static int HighestQuestion(IEnumerable<string> questionLines)
    {
        int highest = 0;
        foreach (string line in questionLines)
        {
            Match row = QuestionRowRx().Match(line);
            if (row.Success)
            {
                highest = Math.Max(highest, int.Parse(row.Groups[1].Value.AsSpan(1).TrimEnd("abcdefghijklmnopqrstuvwxyz"), System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return highest;
    }

    /// <summary>The questions file with one row added per pair, after its last row. A sheet's row is
    /// <c>**Question?** | what is known | how to close</c>; the status the row opens with says where it came from.</summary>
    public static string[] AppendRows(string[] questionLines, IReadOnlyList<(string Question, string Row)> rows, string date, List<string> errors)
    {
        int last = Array.FindLastIndex(questionLines, l => QuestionRowRx().IsMatch(l));
        if (last < 0)
        {
            errors.Add($"{QuestionsFile}: no question row to add after");
            return questionLines;
        }

        var added = new List<string>();
        foreach ((string question, string row) in rows)
        {
            int bar = row.IndexOf(" | ", StringComparison.Ordinal), close = row.LastIndexOf(" | ", StringComparison.Ordinal);
            string line = $"| {question} | {row[..bar]} | OPEN (deep check, {date}; one read): {row[(bar + 3)..close]} | {row[(close + 3)..]} |";
            if (BareBarRx().Matches(line).Count != 5)
            {
                errors.Add($"{question}: a bar inside a cell must be written \\|: {row[..Math.Min(60, row.Length)]}...");
            }

            if (line.Length > QuestionRowLimit)
            {
                errors.Add($"{question}: the row is {line.Length} characters, over the limit of {QuestionRowLimit}: {row[..Math.Min(60, row.Length)]}...");
            }

            added.Add(line);
        }

        return [.. questionLines[..(last + 1)], .. added, .. questionLines[(last + 1)..]];
    }
}
