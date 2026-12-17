// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Diagnostics;

namespace DK2.Tools;

/// <summary>dk2tools kb check|index|verified|apply-names. The gate half of AGENTS.md's knowledge-base rule.</summary>
static class FunctionKbCommand
{
    const string Pointer = "See AGENTS.md, the function knowledge base rule: a function named in a change has a record; a changed verdict has a dated History line.";

    public static int Run(string[] args)
    {
        string? root = Repo.FindRepoRoot();
        if (root is null) { Console.Error.WriteLine("not inside the repository."); return 2; }
        return args[0] switch
        {
            "check" => Check(root, args),
            "index" => Index(root),
            "verified" => Verified(root),
            "slice" => Slice(root, args),
            "stamp" => Stamp(root, args),
            "apply-names" => ApplyNames(root, args.Contains("--dry-run")),
            _ => Usage(),
        };
    }

    static int Usage()
    {
        Console.Error.WriteLine("usage: dk2tools kb check [--all|--staged|--since REF] | kb index | kb verified | kb apply-names [--dry-run]");
        Console.Error.WriteLine("       dk2tools kb slice [--count N] [--facts JSON] [--addresses OUT] | kb stamp SHEET... --agent NAME [--date DAY] [--first-question N] [--dry-run]");
        return 2;
    }

    const string NamesTsv = "reverse-engineering/.cache/kb-names.tsv";
    const string NamesOut = "reverse-engineering/.cache/kb-apply-names.txt";

    /// <summary>
    /// Writes the records' names into the canonical Ghidra project (ghidra.py --write, one writer at a time),
    /// so every later clone, headless run and MCP session sees them. --dry-run writes the table and prints
    /// the command without running it.
    /// </summary>
    static int ApplyNames(string root, bool dryRun)
    {
        try { return ApplyNamesCore(root, dryRun); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"kb apply-names: {e.Message}");
            return 2;
        }
    }

    static int ApplyNamesCore(string root, bool dryRun)
    {
        var errors = new List<string>();
        List<FunctionRecord> records = Load(new Source(root, staged: false), errors);
        if (errors.Count > 0) { foreach (string e in errors) { Console.Error.WriteLine(e); } return 1; }
        string tsv = Path.Combine(root, NamesTsv.Replace('/', Path.DirectorySeparatorChar));
        string output = Path.Combine(root, NamesOut.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(tsv)!);
        string table = FunctionKbNames.Table(records);
        File.WriteAllText(tsv, table, new System.Text.UTF8Encoding(false));
        Console.WriteLine($"kb apply-names: {table.Count(c => c == '\n')} named of {records.Count} records -> {NamesTsv}");

        var psi = new System.Diagnostics.ProcessStartInfo("python") { WorkingDirectory = root, UseShellExecute = false };
        foreach (string a in (string[])["tools/ghidra/ghidra.py", "--write", "ApplyNames.py", output, tsv])
        {
            psi.ArgumentList.Add(a);
        }

        if (dryRun)
        {
            Console.WriteLine("would run: python " + string.Join(" ", psi.ArgumentList.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)));
            return 0;
        }
        if (File.Exists(output))
        {
            File.Delete(output);
        }

        using Process process = System.Diagnostics.Process.Start(psi) ?? throw new IOException("could not start python");
        process.WaitForExit();
        string last = File.Exists(output) ? File.ReadLines(output).LastOrDefault() ?? "" : "";
        Console.WriteLine(last);
        if (process.ExitCode != 0)
        {
            return process.ExitCode;
        }

        if (last.Length == 0) { Console.Error.WriteLine($"kb apply-names: {NamesOut} was not written"); return 1; }
        // A row Ghidra refused (duplicate or invalid name, bad address) is a failure even though the run succeeded.
        return System.Text.RegularExpressions.Regex.IsMatch(last, @"\bfailed=[1-9]") ? 1 : 0;
    }

    static int Index(string root)
    {
        try { return IndexCore(root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"kb index: {e.Message}");
            return 2;
        }
    }

    static int IndexCore(string root)
    {
        var errors = new List<string>();
        List<FunctionRecord> records = Load(new Source(root, staged: false), errors);
        if (errors.Count > 0) { foreach (string e in errors) { Console.Error.WriteLine(e); } return 1; }
        string path = Path.Combine(root, FunctionKb.Folder.Replace('/', Path.DirectorySeparatorChar), "INDEX.md");
        File.WriteAllText(path, FunctionKb.Index(records), new System.Text.UTF8Encoding(false));
        Console.WriteLine($"kb index: {records.Count} records -> {FunctionKb.Folder}/INDEX.md");
        return 0;
    }

    /// <summary>
    /// Where the check reads from: the working tree, or the commit. In staged mode a path exists when the
    /// index holds it, and its lines come from disk unless the tree differs from the index, when they come
    /// from the index blob. Three git calls in all, however many records there are; reads are memoised.
    /// </summary>
    internal sealed class Source
    {
        readonly string _root;
        readonly HashSet<string>? _tracked;   // null in tree mode
        readonly HashSet<string>? _dirty;
        readonly Dictionary<string, string[]> _cache = new Dictionary<string, string[]>(StringComparer.Ordinal);

        public Source(string root, bool staged)
        {
            _root = root;
            if (!staged)
            {
                return;
            }

            _tracked = Paths(Repo.RunGit(root, "ls-files", "--cached"));
            _dirty = Paths(Repo.RunGit(root, "diff", "--name-only"));
        }

        /// <summary>Paths git listed for the index; 0 in staged mode means git answered nothing.</summary>
        public int TrackedCount
        {
            get
            {
                return _tracked?.Count ?? 0;
            }
        }

        public string Full(string relative)
        {
            return Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        }

        public bool Exists(string relative)
        {
            return _tracked is null ? File.Exists(Full(relative)) : _tracked.Contains(relative);
        }

        public string[] Lines(string relative)
        {
            if (_cache.TryGetValue(relative, out string[]? lines))
            {
                return lines;
            }

            return _cache[relative] = _dirty is not null && _dirty.Contains(relative) ? Repo.GitLines(_root, $":{relative}")
                : File.Exists(Full(relative)) ? File.ReadAllLines(Full(relative))
                : [];
        }

        /// <summary>Record paths at the top level of the folder, INDEX.md excluded; the index's view in staged mode.</summary>
        public IEnumerable<string> RecordPaths()
        {
            string dir = Full(FunctionKb.Folder);
            IEnumerable<string> paths = _tracked is null
                ? Directory.Exists(dir) ? Directory.GetFiles(dir, "*.md").Select(f => FunctionKb.Folder + "/" + Path.GetFileName(f)) : []
                : _tracked.Where(p => p.StartsWith(FunctionKb.Folder + "/", StringComparison.Ordinal)
                    && !p[(FunctionKb.Folder.Length + 1)..].Contains('/'));
            return paths.Where(p => p.EndsWith(".md", StringComparison.Ordinal) && !IsIndex(p)).Order(StringComparer.Ordinal);
        }

        public static bool IsIndex(string relative)
        {
            return relative.EndsWith("/INDEX.md", StringComparison.Ordinal);
        }

        internal static HashSet<string> Paths(string text)
        {
            return text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToHashSet(StringComparer.Ordinal);
        }
    }

    internal static List<FunctionRecord> Load(Source source, List<string> errors)
    {
        return [.. source.RecordPaths().Select(p => FunctionKb.Parse(p, source.Lines(p), errors))];
    }

    internal static int Check(string root, string[] args)
    {
        try { return CheckCore(root, args); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"kb check: {e.Message}");
            return 2;
        }
    }

    static int CheckCore(string root, string[] args)
    {
        bool all = args.Contains("--all");
        bool staged = args.Contains("--staged");
        string baseRef = Repo.OptionValue(args, "--since") ?? "HEAD";
        var findings = new List<string>();
        var source = new Source(root, staged);

        List<FunctionRecord> records = Load(source, findings);
        if (staged && source.TrackedCount == 0)
        {
            string dir = source.Full(FunctionKb.Folder);
            if (Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.md").Any())
            {
                Console.Error.WriteLine("kb check: git returned no index; refusing to pass silently");
                return 2;
            }
        }
        findings.AddRange(FunctionKb.CheckSet(records, source.Exists, source.Lines));
        var notes = new List<string>();
        Dictionary<string, string> questions = FunctionKb.QuestionStates(source.Lines(FunctionKb.QuestionsFile));
        findings.AddRange(FunctionKb.UntrackedGaps(records, questions));
        List<StampState> stamps = Stamps(root, records, staged);
        var staleFailed = new HashSet<string>(StringComparer.Ordinal);

        if (!all)
        {
            var recorded = records.Select(r => r.Address).ToHashSet(StringComparer.Ordinal);
            IEnumerable<string> files = staged ? Repo.StagedFiles(root) : Repo.ChangedFiles(root, baseRef);
            var changes = new List<(string, string[])>();
            var changedFiles = new HashSet<string>(StringComparer.Ordinal);
            var reread = new List<string>();
            var today = DateOnly.FromDateTime(DateTime.Now);
            bool merging = Repo.RunGit(root, "rev-parse", "-q", "--verify", "MERGE_HEAD").Trim().Length > 0;
            foreach (string relative in files)
            {
                changedFiles.Add(relative);
                if (!(relative.StartsWith("docs/", StringComparison.Ordinal) || relative.StartsWith("src/", StringComparison.Ordinal)))
                {
                    continue;
                }

                string[] lines = source.Lines(relative);
                HashSet<int> added = Repo.AddedLineNumbers(root, baseRef, relative, staged);
                changes.Add((relative, added.Where(n => n >= 1 && n <= lines.Length).Select(n => lines[n - 1]).ToArray()));

                FunctionRecord? now = records.FirstOrDefault(r => r.RelativePath == relative);
                if (now is null)
                {
                    continue;
                }
                // A record new in this change has no base blob; RunGit swallows git's error and GitLines yields [].
                string[] baseLines = Repo.GitLines(root, $"{baseRef}:{relative}");
                FunctionRecord? before = baseLines.Length == 0 ? null : FunctionKb.Parse(relative, baseLines, []);
                string[] mergedLines = merging ? Repo.GitLines(root, $"MERGE_HEAD:{relative}") : [];
                FunctionRecord? merged = mergedLines.Length == 0 ? null : FunctionKb.Parse(relative, mergedLines, []);
                IReadOnlyCollection<DateOnly> days = staged ? [today] : [today, .. Repo.CommitDays(root, baseRef, relative)];
                findings.AddRange(FunctionKb.HistoryRequired(now, before, days, merged));
                // A stamp that came in by merge as the other side wrote it was judged there, like its header.
                if (merged is null || merged.HeaderKey != now.HeaderKey)
                {
                    staleFailed.Add(relative);
                }
                if (FunctionKb.StatusMismatch(now, before, merged) is { } mismatch)
                {
                    findings.Add(mismatch);
                }

                if (FunctionKb.GainedReading(now, before))
                {
                    reread.Add(now.Address);
                }
            }
            findings.AddRange(FunctionKb.MissingRecords(changes, recorded));
            if (!staged && baseRef != "HEAD")
            {
                staleFailed.ExceptWith(stamps
                    .Where(s => s.Stale && staleFailed.Contains(s.Record.RelativePath) && !StaleAsLastCommitted(root, baseRef, s))
                    .Select(s => s.Record.RelativePath).ToList());
            }

            findings.AddRange(FunctionKb.StaleTouched(stamps, staleFailed));
            notes.AddRange(CitersNote(root, source, reread, changedFiles));
        }
        notes.AddRange(StampNotes(records, stamps, questions, all));

        if (findings.Count == 0)
        {
            Console.WriteLine($"kb check: {records.Count} records, no findings.");
            foreach (string n in notes)
            {
                Console.WriteLine(n);
            }

            return 0;
        }
        Console.Error.WriteLine($"{findings.Count} KB finding(s):");
        foreach (string f in findings)
        {
            Console.Error.WriteLine("  " + f);
        }

        Console.Error.WriteLine();
        Console.Error.WriteLine(Pointer);
        foreach (string n in notes)
        {
            Console.Error.WriteLine(n);
        }

        return 1;
    }

    const int CitersShown = 12;
    const int StaleShown = 12;

    /// <summary>Every stamp against the tree, or against the index in staged mode. Three git calls per distinct
    /// stamped commit (resolve it, its file list, what differs from it), whatever the number of records.</summary>
    internal static List<StampState> Stamps(string root, IEnumerable<FunctionRecord> records, bool staged)
    {
        var commits = new Dictionary<string, (IReadOnlySet<string>, IReadOnlySet<string>)?>(StringComparer.Ordinal);
        return FunctionKb.StampStates(records, commit =>
        {
            if (commits.TryGetValue(commit, out (IReadOnlySet<string>, IReadOnlySet<string>)? known))
            {
                return known;
            }

            string full = Repo.RunGit(root, "rev-parse", "-q", "--verify", commit + "^{commit}").Trim();
            if (full.Length == 0)
            {
                return commits[commit] = null;
            }

            // --no-renames: a moved file must show under the path the record names, as deleted.
            string[] diff = staged ? ["diff", "--cached", "--no-renames", "--name-only", full] : ["diff", "--no-renames", "--name-only", full];
            return commits[commit] = (Source.Paths(Repo.RunGit(root, "ls-tree", "-r", "--name-only", full)), Source.Paths(Repo.RunGit(root, diff)));
        });
    }

    /// <summary>A range check (CI's <c>--since</c>) runs after the commits were made: a stamp fresh when the
    /// range last touched its record, and stale only through a later commit to the code, was not stale in the
    /// change that touched it. True when the record is touched in the working tree only.</summary>
    internal static bool StaleAsLastCommitted(string root, string baseRef, StampState state)
    {
        if (!state.CommitKnown)
        {
            return true;
        }

        string last = Repo.RunGit(root, "log", "-1", "--format=%H", $"{baseRef}..HEAD", "--", state.Record.RelativePath).Trim();
        if (last.Length == 0)
        {
            return true;
        }

        string[] diff = ["diff", "--no-renames", "--name-only", state.Record.Verified!.Commit, last, "--", .. state.ChangedSince];
        return Repo.RunGit(root, diff).Trim().Length > 0;
    }

    /// <summary>The counts, the stale stamps (the first few unless <paramref name="all"/>) and the gaps whose
    /// question has closed. Nothing when no record carries a stamp.</summary>
    static IEnumerable<string> StampNotes(List<FunctionRecord> records, List<StampState> stamps,
        Dictionary<string, string> questions, bool all)
    {
        if (stamps.Count == 0)
        {
            yield break;
        }

        yield return "kb check: " + FunctionKb.Count(records, stamps);
        var stale = stamps.Where(s => s.Stale).ToList();
        foreach (StampState s in all ? stale : stale.Take(StaleShown))
        {
            yield return $"  stale 0x{s.Record.Address}: {s.Why}";
        }

        if (!all && stale.Count > StaleShown)
        {
            yield return $"  (and {stale.Count - StaleShown} more stale; kb verified lists them)";
        }

        foreach (string closed in FunctionKb.ClosedGaps(records, questions))
        {
            yield return "  " + closed;
        }
    }

    /// <summary>dk2tools kb verified: the counts, then every not-ok record with its gaps and every stale stamp.</summary>
    static int Verified(string root)
    {
        var errors = new List<string>();
        List<FunctionRecord> records = Load(new Source(root, staged: false), errors);
        if (errors.Count > 0) { foreach (string e in errors) { Console.Error.WriteLine(e); } return 1; }
        List<StampState> stamps = Stamps(root, records, staged: false);
        Console.WriteLine($"kb verified: {records.Count} records, {FunctionKb.Count(records, stamps)}");
        foreach (StampState s in stamps.Where(s => s.Record.Verified!.Verdict == Verification.NotOk))
        {
            Console.WriteLine($"not-ok 0x{s.Record.Address} {s.Record.Name} ({s.Record.Status}, {s.Record.Verified!.Date} {s.Record.Verified.Commit})");
            foreach (VerificationGap gap in s.Record.Verified.Gaps)
            {
                Console.WriteLine($"  {(gap.WontBuild ? "won't build:" : gap.Question)} {gap.Text}");
            }
        }

        foreach (StampState s in stamps.Where(s => s.Stale))
        {
            Console.WriteLine($"stale 0x{s.Record.Address} {s.Record.Name}: {s.Why}");
        }

        return 0;
    }

    /// <summary>Prints the next deep-check slice and its verifier units (<see cref="FunctionKb.Slice"/>). With
    /// --addresses it writes the slice's addresses for <c>FuncFacts.py</c>; with --facts it reads that script's
    /// JSON back and sizes the units.</summary>
    static int Slice(string root, string[] args)
    {
        var errors = new List<string>();
        List<FunctionRecord> records = Load(new Source(root, staged: false), errors);
        if (errors.Count > 0) { foreach (string e in errors) { Console.Error.WriteLine(e); } return 1; }
        if (!int.TryParse(Repo.OptionValue(args, "--count") ?? "50", out int count) || count < 1)
        {
            return Usage();
        }

        Dictionary<string, int>? instructions = null;
        if (Repo.OptionValue(args, "--facts") is string facts)
        {
            instructions = new Dictionary<string, int>(StringComparer.Ordinal);
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(facts));
            foreach (System.Text.Json.JsonProperty f in doc.RootElement.EnumerateObject())
            {
                if (f.Value.TryGetProperty("instructions", out System.Text.Json.JsonElement n))
                {
                    instructions[f.Name] = n.GetInt32();
                }
            }
        }

        List<SliceEntry> slice = FunctionKb.Slice(records, count, instructions);
        List<List<SliceEntry>> units = FunctionKb.Units(slice);
        int unverified = records.Count(r => r.Status is "BUILT" or "PARTIAL" && r.Verified is null);
        Console.WriteLine($"kb slice: {slice.Count} of {unverified} unverified BUILT and PARTIAL records, {units.Count} units{(instructions is null ? " (not sized: run FuncFacts.py on --addresses, then pass --facts)" : "")}");
        for (int u = 0; u < units.Count; u++)
        {
            int sum = units[u].Sum(e => Math.Max(e.Instructions, 0));
            Console.WriteLine($"unit {u + 1:00}: {units[u].Count} records{(instructions is null ? "" : $", {sum} instructions")}");
            foreach (SliceEntry e in units[u])
            {
                Console.WriteLine($"  {e.Record.Address} {e.Tier} {(e.Instructions < 0 ? "-" : e.Instructions.ToString(System.Globalization.CultureInfo.InvariantCulture))} {e.Record.Status} {e.Record.Name} {e.File}");
            }
        }

        if (Repo.OptionValue(args, "--addresses") is string outPath)
        {
            File.WriteAllLines(outPath, slice.Select(e => e.Record.Address));
        }

        return 0;
    }

    /// <summary>Writes verifiers' sheets into the records and opens their question rows
    /// (<see cref="FunctionKb.ParseSheet"/>, <see cref="FunctionKb.ApplyStamp"/>). Nothing is written unless
    /// every sheet applies and every stamped record then passes the record rules and is not stale.</summary>
    internal static int Stamp(string root, string[] args)
    {
        string? agent = Repo.OptionValue(args, "--agent");
        string date = Repo.OptionValue(args, "--date") ?? DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string[] optionsWithValue = ["--agent", "--date", "--first-question"];
        var sheets = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            if (Array.IndexOf(optionsWithValue, args[i]) >= 0) { i++; }
            else if (!args[i].StartsWith("--", StringComparison.Ordinal)) { sheets.Add(args[i]); }
        }

        if (agent is null || sheets.Count == 0)
        {
            return Usage();
        }

        var errors = new List<string>();
        var source = new Source(root, staged: false);
        string[] questionLines = source.Lines(FunctionKb.QuestionsFile);
        int next = int.TryParse(Repo.OptionValue(args, "--first-question"), out int first) ? first : HighestQuestionEverywhere(root) + 1;
        var rows = new List<(string Question, string Row)>();
        var written = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var stamped = new List<FunctionRecord>();
        foreach (string path in sheets)
        {
            StampSheet sheet = FunctionKb.ParseSheet(Path.GetFileName(path), File.ReadAllLines(path), errors);
            var numbers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string label, string row) in sheet.Rows)
            {
                numbers[label] = "Q" + next++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                rows.Add((numbers[label], row));
            }

            foreach (SheetRecord record in sheet.Records.Where(r => r.Gaps.All(g => g.Target[0] != '@' || numbers.ContainsKey(g.Target))))
            {
                string relative = $"{FunctionKb.Folder}/{record.Address}.md";
                if (!source.Exists(relative) || written.ContainsKey(relative))
                {
                    errors.Add($"{Path.GetFileName(path)}: {record.Address} {(written.ContainsKey(relative) ? "is on two sheets" : "has no record file")}");
                    continue;
                }

                written[relative] = FunctionKb.ApplyStamp(source.Lines(relative), record, numbers, date, agent, errors);
                stamped.Add(FunctionKb.Parse(relative, written[relative], errors));
            }
        }

        string[] questions = rows.Count > 0 ? FunctionKb.AppendRows(questionLines, rows, date, errors) : questionLines;
        errors.AddRange(FunctionKb.UntrackedGaps(stamped, FunctionKb.QuestionStates(questions)));
        errors.AddRange(Stamps(root, stamped, staged: false).Where(s => s.Stale)
            .Select(s => $"{s.Record.RelativePath}: the stamp would be stale at once ({s.Why}); the commit must hold the code that was read"));
        if (errors.Count > 0)
        {
            foreach (string e in errors) { Console.Error.WriteLine(e); }
            Console.Error.WriteLine($"kb stamp: {errors.Count} problem(s); nothing written.");
            return 1;
        }

        foreach (FunctionRecord r in stamped)
        {
            Console.WriteLine($"{r.Address} {r.Verified!.Verdict} {r.Status} {string.Join(" ", r.Verified.Gaps.Select(g => g.Question).Distinct())}".TrimEnd());
        }

        Console.WriteLine($"kb stamp: {stamped.Count} records, {rows.Count} new question rows{(rows.Count > 0 ? $" ({rows[0].Question} to {rows[^1].Question})" : "")}{(args.Contains("--dry-run") ? "; dry run, nothing written" : "")}");
        if (args.Contains("--dry-run"))
        {
            return 0;
        }

        // The rows first: if a write fails part way, a row no record cites yet is harmless; a gap citing a
        // row that was never written fails the gate.
        if (rows.Count > 0)
        {
            WriteKeepingNewlines(source.Full(FunctionKb.QuestionsFile), questions);
        }

        foreach ((string relative, string[] lines) in written)
        {
            WriteKeepingNewlines(source.Full(relative), lines);
        }

        return 0;
    }

    /// <summary>Rewrites a text file with the line ending and the byte-order mark it already has, so the diff
    /// shows only the lines that changed.</summary>
    internal static void WriteKeepingNewlines(string path, string[] lines)
    {
        byte[] old = File.ReadAllBytes(path);
        bool bom = old.Length >= 3 && old[0] == 0xEF && old[1] == 0xBB && old[2] == 0xBF;
        string newline = System.Text.Encoding.UTF8.GetString(old).Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        File.WriteAllText(path, string.Join(newline, lines).TrimEnd('\r', '\n') + newline, new System.Text.UTF8Encoding(bom));
    }

    /// <summary>Question numbers are taken across every worktree, since a branch elsewhere may hold rows this
    /// one has not merged (docs/TRAPS.md).</summary>
    static int HighestQuestionEverywhere(string root)
    {
        int highest = FunctionKb.HighestQuestion(File.ReadAllLines(Path.Combine(root, FunctionKb.QuestionsFile)));
        foreach (string line in Repo.RunGit(root, "worktree", "list", "--porcelain").Split('\n'))
        {
            string file = line.StartsWith("worktree ", StringComparison.Ordinal) ? Path.Combine(line["worktree ".Length..].Trim(), FunctionKb.QuestionsFile) : "";
            if (file.Length > 0 && File.Exists(file))
            {
                highest = Math.Max(highest, FunctionKb.HighestQuestion(File.ReadAllLines(file)));
            }
        }

        return highest;
    }

    /// <summary>The files a changed record's address is cited in and this change leaves alone, as a note:
    /// they were written against the old reading (<see cref="FunctionKb.UntouchedCiters"/>).</summary>
    static IEnumerable<string> CitersNote(string root, Source source, List<string> addresses, HashSet<string> changed)
    {
        if (addresses.Count == 0)
        {
            yield break;
        }

        IEnumerable<(string f, string)> files = Repo.AllTrackedFiles(root)
            .Where(f => (f.StartsWith("src/", StringComparison.Ordinal) || f.StartsWith("docs/", StringComparison.Ordinal)
                || f.StartsWith("tests/", StringComparison.Ordinal)) && (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".md", StringComparison.Ordinal)))
            .Select(f => (f, string.Join("\n", source.Lines(f))));
        bool first = true;
        foreach ((string? address, IReadOnlyList<string>? citers) in FunctionKb.UntouchedCiters(addresses, files, changed))
        {
            if (first)
            {
                yield return "note: these records gained a reading; files that cite them and are not in this change may still state the old one:";
            }

            first = false;
            string more = citers.Count > CitersShown ? $" (and {citers.Count - CitersShown} more)" : "";
            yield return $"  0x{address}: {string.Join(", ", citers.Take(CitersShown))}{more}";
        }
    }
}

/// <summary>The table dk2tools kb apply-names hands to tools/ghidra/scripts/ApplyNames.py.</summary>
public static class FunctionKbNames
{
    /// <summary>ADDRESS&lt;TAB&gt;name rows by address: every record whose name is not Ghidra's FUN_ default,
    /// except SUPERSEDED ones, whose address may not even be a function entry.</summary>
    public static string Table(IEnumerable<FunctionRecord> records)
    {
        return string.Concat(records
                .Where(r => r.Address.Length > 0 && r.Name.Length > 0 && !r.Name.StartsWith("FUN_", StringComparison.Ordinal))
                .Where(r => r.Status != "SUPERSEDED")
                .OrderBy(r => r.Address, StringComparer.Ordinal)
                .Select(r => $"{r.Address}\t{GhidraName(r)}\n"));
    }

    /// <summary>The name a decompile shows: a CONFIRMED or STRONGLY INFERRED record's name as it is, any
    /// other with its confidence appended (Treasury_Tick_HYPOTHESIS), because a plain name in Ghidra reads
    /// as settled (owner, 2026-10-14; scale ADR-0642).</summary>
    public static string GhidraName(FunctionRecord record)
    {
        return record.Confidence is "CONFIRMED" or "STRONGLY INFERRED" or "" ? record.Name : $"{record.Name}_{record.Confidence}";
    }
}
