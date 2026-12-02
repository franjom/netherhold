// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DK2.Simulation.Tests;

/// <summary>
/// Guards the project's central architectural rule: the simulation must never
/// depend on an engine (docs/DECISIONS.md ADR-0002), and the engine adapters
/// only draw (ADR-0805).
/// </summary>
public class ArchitectureTests
{
    [Theory]
    [InlineData("DK2.Core")]
    [InlineData("DK2.Data.Model")]
    [InlineData("DK2.Simulation")]
    [InlineData("DK2.Pathfinding")]
    // DK2.Assets, DK2.Data, DK2.Presentation and DK2.AI are guarded the same way
    // in their own test projects — the guard lives beside the assembly it guards
    // rather than dragging references into the simulation's own tests. Between
    // them the five files cover the engine-neutral assemblies on both rules.
    public void SimulationAssemblies_DoNotReferenceAnEngine(string assemblyName)
    {
        var assembly = Assembly.Load(assemblyName);
        var offenders = assembly.GetReferencedAssemblies()
            .Where(r => r.Name is not null &&
                        (r.Name.StartsWith("Unity", StringComparison.OrdinalIgnoreCase)
                         || r.Name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase)))
            .Select(r => r.Name)
            .ToList();

        Assert.Empty(offenders);
    }

    /// <summary>Checks the target framework on the compiled simulation assemblies.</summary>
    [Theory]
    [InlineData("DK2.Core")]
    [InlineData("DK2.Data.Model")]
    [InlineData("DK2.Simulation")]
    [InlineData("DK2.Pathfinding")]
    public void SimulationAssemblies_TargetNet10(string assemblyName)
    {
        var assembly = Assembly.Load(assemblyName);

        string? target = assembly
            .GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()
            ?.FrameworkName;

        Assert.Equal(".NETCoreApp,Version=v10.0", target);
    }

    /// <summary>No assembly under <c>src/</c> references Godot (ADR-0805): no Godot SDK or package in a project file and
    /// no <c>using Godot</c> in its source, so every one stays engine-neutral in every build.</summary>
    [Fact]
    public void NothingUnderSrcReferencesGodot()
    {
        string src = Path.Combine(RepositoryRoot(), "src");
        string[] projects = Directory.GetFiles(src, "*.csproj", SearchOption.AllDirectories);
        Assert.NotEmpty(projects);
        string[] offenders = [.. projects
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"Godot\.NET\.Sdk|Include=""Godot|GodotSharp", RegexOptions.IgnoreCase))
            .Concat(SourceFiles(src).Where(f => Regex.IsMatch(File.ReadAllText(f), @"^\s*using\s+(static\s+)?Godot\b", RegexOptions.Multiline)))
            .Select(f => Path.GetRelativePath(src, f))];
        Assert.Empty(offenders);
    }

    /// <summary>The Godot adapter draws <c>DK2.Presentation</c>'s output and forwards input (ADR-0805): its project
    /// references are <c>DK2.Presentation</c> and <c>DK2.PlayerRuns</c> (the watched campaign player's engine-neutral run),
    /// it takes no NuGet package beyond its SDK, and its C# never opens the keeper AI or the tools. It is C# only; GDScript lives only in the third-party <c>addons/</c>.</summary>
    [Fact]
    public void TheGodotAdapterOnlyDraws()
    {
        string root = RepositoryRoot();
        string adapter = Path.Combine(root, "godot", "DK2.Godot");
        XElement project = System.Xml.Linq.XDocument.Load(Path.Combine(adapter, "DK2.Godot.csproj")).Root!;
        Assert.StartsWith("Godot.NET.Sdk/", (string?)project.Attribute("Sdk"));
        string[] references = [.. project.Descendants("ProjectReference")
            .Select(r => Path.GetRelativePath(root, Path.GetFullPath(Path.Combine(adapter, (string)r.Attribute("Include")!)))
                .Replace('\\', '/'))];
        Assert.Equal(["src/DK2.Presentation/DK2.Presentation.csproj", "src/DK2.PlayerRuns/DK2.PlayerRuns.csproj"], references);
        Assert.Empty(project.Descendants("PackageReference"));

        string[] sources = [.. AdapterFiles(adapter, "*.cs")];
        Assert.NotEmpty(sources);
        IEnumerable<string> reachesPast = sources
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"^\s*using\s+(static\s+)?DK2\.(AI|Tools|Harness|Convert)\b", RegexOptions.Multiline))
            .Select(f => Path.GetRelativePath(adapter, f));
        Assert.Empty(reachesPast);
        Assert.Empty(AdapterFiles(adapter, "*.gd").Select(f => Path.GetRelativePath(adapter, f)));
    }

    /// <summary>The adapter's own files: not Godot's <c>.godot</c> cache, the build output or the third-party addons.</summary>
    private static IEnumerable<string> AdapterFiles(string adapter, string pattern)
    {
        char s = Path.DirectorySeparatorChar;
        return SourceFiles(adapter, pattern).Where(f => !f.Contains($"{s}.godot{s}", StringComparison.Ordinal)
                                                        && !f.Contains($"{s}addons{s}", StringComparison.Ordinal));
    }

    private static IEnumerable<string> SourceFiles(string directory, string pattern = "*.cs")
    {
        char s = Path.DirectorySeparatorChar;
        return Directory.GetFiles(directory, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{s}obj{s}", StringComparison.Ordinal) && !f.Contains($"{s}bin{s}", StringComparison.Ordinal));
    }

    [Fact]
    public void SimulationSystemsCannotBypassTheWorldAngerGate()
    {
        string root = RepositoryRoot();
        string source = string.Join('\n', Directory.GetFiles(
                Path.Combine(root, "src", "DK2.Simulation", "Systems"), "*.cs")
            .Select(File.ReadAllText));
        const string call = @"CreatureAngerRules\.(?:Apply|Slap|Held)\s*\(";
        const string gated = call + @"\s*(?:context\.World|world)\s*,";

        MatchCollection calls = Regex.Matches(source, call);
        Assert.NotEmpty(calls);
        Assert.Equal(calls.Count, Regex.Matches(source, gated).Count);
    }

    [Fact]
    public void NothingOutsideTheStateMachineAssignsADk2StateId()
    {
        // ADR-0135 step one. The point of the gate is that thirty activities retire onto
        // state ids one group at a time, over months, and a single direct assignment
        // anywhere is a transition rule this project invented rather than read. There is
        // nothing to count yet - nothing writes the field - so this guards the future,
        // which is the only moment it can be added without also rewriting callers.
        string root = RepositoryRoot();
        string[] files = [.. Directory
            .GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))];
        Assert.NotEmpty(files);

        const string write = @"[.\s]Dk2StateId\s*(?:=[^=]|\+\+|--)";
        string[] offenders = [.. files
            .Where(f => Regex.IsMatch(File.ReadAllText(f), write))
            .Select(f => Path.GetFileName(f))
            // The gate itself; the field's own declaration; and the snapshot reader and the
            // generated world copy (ADR-0693), which restore a state a gate already allowed
            // rather than taking a transition.
            .Where(f => f is not "CreatureStateMachine.cs"
                         and not "CreatureState.cs"
                         and not "WorldSnapshot.cs"
                         and not "StateCopy.g.cs")];

        Assert.Empty(offenders);

        // And the guard is not vacuous: the four files it exempts do contain a write, so
        // a pattern that stopped matching would fail here rather than pass everything.
        Assert.Equal(4, files.Count(f => Regex.IsMatch(File.ReadAllText(f), write)));
    }

    [Fact]
    public void NothingUnderSrcCallsEnumHasFlag()
    {
        // Enum.HasFlag boxes both operands under IL2CPP and Mono: a tick and a frame full of flag
        // tests allocated about 20 KB a frame through it (ADR-0695). The bitwise test reads the same.
        string root = RepositoryRoot();
        string[] offenders = [.. Directory
            .GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && Regex.IsMatch(File.ReadAllText(f), @"\.HasFlag\("))
            .Select(f => Path.GetRelativePath(root, f))];
        Assert.Empty(offenders);
    }

    /// <summary>Static fields allowed to hold shared mutable state, with the reason each is safe.</summary>
    private static readonly Dictionary<string, string> SharedStaticAllowList = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DK2.Simulation.StateEntryLog.FirstCaller"] = "diagnostics only, outside the state hash; a ConcurrentDictionary",
        ["DK2.Simulation.SimulationMarker.ById"] = "profiling registry, outside the state hash; written under its lock",
        ["DK2.Simulation.SimulationMarker.ByName"] = "profiling registry, outside the state hash; written under its lock",
        ["DK2.Simulation.ActivityRules.JobStates"] = "a lookup filled by its initialiser and only read",
        ["DK2.Simulation.InputLog.TagKinds"] = "the default tag filter, filled by its initialiser and only read",
        ["DK2.Simulation.TileState.s_keyWriteCount"] = "a count of tile key changes, only incremented (Interlocked); a racing or stale read costs a recheck",
    };

    [Fact]
    public void NoStaticFieldSharesMutableStateBetweenSimulations()
    {
        // Two worlds tick on different threads (worker execution and parallel tests), and a static
        // they both write races: FightRules.RouteScratch did (cbee8a3d). A mutable static, or a
        // static readonly mutable collection, must be [ThreadStatic] or on the allow-list.
        string[] offenders = [.. typeof(WorldState).Assembly.GetTypes()
            .Where(t => !t.IsDefined(typeof(CompilerGeneratedAttribute), false))
            .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(f => !f.IsLiteral
                     && !f.IsDefined(typeof(ThreadStaticAttribute), false)
                     && !f.IsDefined(typeof(CompilerGeneratedAttribute), false)
                     && !f.Name.StartsWith('<')
                     && (!f.IsInitOnly || IsMutableCollection(f.FieldType)))
            .Select(f => $"{f.DeclaringType!.FullName}.{f.Name}")
            .Where(name => !SharedStaticAllowList.ContainsKey(name))
            .Order(StringComparer.Ordinal)];
        Assert.Empty(offenders);
        Assert.All(SharedStaticAllowList.Keys, name => Assert.NotNull(
            typeof(WorldState).Assembly.GetType(name[..name.LastIndexOf('.')])?
                .GetField(name[(name.LastIndexOf('.') + 1)..], BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)));
    }

    /// <summary>A System.Collections type that can be written through: not an array (lookup tables
    /// are readonly arrays by convention) and not a read-only, immutable or frozen collection.</summary>
    private static bool IsMutableCollection(Type type)
    {
        return !type.IsArray
               && type.Namespace is { } ns
               && ns.StartsWith("System.Collections", StringComparison.Ordinal)
               && !ns.Contains("Immutable", StringComparison.Ordinal)
               && !ns.Contains("Frozen", StringComparison.Ordinal)
               && !type.Name.StartsWith("ReadOnly", StringComparison.Ordinal)
               && !type.Name.StartsWith("IReadOnly", StringComparison.Ordinal)
               && !type.Name.StartsWith("IEnumerable", StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DK2.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
