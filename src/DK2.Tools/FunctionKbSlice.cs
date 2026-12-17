// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Tools;

/// <summary>One record of a deep-check slice: the file whose records it is checked with, and the function's
/// instruction count from <c>FuncFacts.py</c> (-1 when the slice was not sized).</summary>
public sealed record SliceEntry(FunctionRecord Record, string File, int Instructions)
{
    /// <summary>S takes the light check, M the five steps, L the five steps in a unit of its own.</summary>
    public string Tier
    {
        get
        {
            return Instructions < 0 ? "?" : Instructions <= FunctionKb.SmallFunction ? "S" : Instructions <= FunctionKb.LargeFunction ? "M" : "L";
        }
    }
}

public static partial class FunctionKb
{
    public const int SmallFunction = 40, LargeFunction = 250;
    /// <summary>What one verifier takes: instructions when the slice is sized, records when it is not.</summary>
    public const int UnitInstructions = 800, UnitRecords = 12, UnitRecordsUnsized = 6;

    /// <summary>Rules and state first, which a reading of functions judges best; what is drawn or played last.</summary>
    public static int LayerRank(string file)
    {
        return file.StartsWith("src/DK2.Simulation/", StringComparison.Ordinal) ? 0
            : file.StartsWith("src/DK2.Pathfinding/", StringComparison.Ordinal) ? 1
            : file.StartsWith("src/DK2.AI/", StringComparison.Ordinal) ? 2
            : file.StartsWith("src/DK2.Data", StringComparison.Ordinal) || file.StartsWith("src/DK2.Core/", StringComparison.Ordinal) ? 3
            : 4;
    }

    /// <summary>The next records to deep-check: BUILT and PARTIAL records with no stamp, grouped by the first
    /// file each names so a verifier reads our code once, the files ordered by layer and then by how many
    /// such records they hold. A file is taken whole while it fits; the first file is cut if it alone is
    /// larger than <paramref name="count"/>.</summary>
    public static List<SliceEntry> Slice(IReadOnlyCollection<FunctionRecord> records, int count, IReadOnlyDictionary<string, int>? instructions)
    {
        IOrderedEnumerable<IGrouping<string, FunctionRecord>> files = records.Where(r => r.Status is "BUILT" or "PARTIAL" && r.Verified is null)
            .GroupBy(r => StampedFiles(r).FirstOrDefault() ?? "", StringComparer.Ordinal)
            .OrderBy(g => LayerRank(g.Key)).ThenByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal);
        var slice = new List<SliceEntry>();
        foreach (IGrouping<string, FunctionRecord> file in files)
        {
            int room = count - slice.Count;
            if (room <= 0)
            {
                break;
            }

            if (file.Count() > room && slice.Count > 0)
            {
                continue;
            }

            slice.AddRange(file.OrderBy(r => r.Address, StringComparer.Ordinal).Take(room)
                .Select(r => new SliceEntry(r, file.Key, instructions is not null && instructions.TryGetValue(r.Address, out int n) ? n : -1)));
        }

        return slice;
    }

    /// <summary>Packs a slice, in its order, into verifier units: a large function alone, the rest until the
    /// instruction budget or the record limit is reached.</summary>
    public static List<List<SliceEntry>> Units(IReadOnlyList<SliceEntry> slice)
    {
        var units = new List<List<SliceEntry>>();
        var open = new List<SliceEntry>();
        void Close()
        {
            if (open.Count > 0)
            {
                units.Add(open);
                open = [];
            }
        }

        foreach (SliceEntry e in slice)
        {
            if (e.Tier == "L")
            {
                Close();
                units.Add([e]);
                continue;
            }

            bool sized = e.Instructions >= 0 && open.All(o => o.Instructions >= 0);
            if (sized ? open.Sum(o => o.Instructions) + e.Instructions > UnitInstructions || open.Count >= UnitRecords
                : open.Count >= UnitRecordsUnsized)
            {
                Close();
            }

            open.Add(e);
        }

        Close();
        return units;
    }
}
