using System.Reflection;
using System.Xml.Linq;

namespace M3UAnalyzer.Application.Tests.Architecture;

/// <summary>
/// Enforces the dependency rules in AGENTS.md. A new project or reference must be added
/// here deliberately, in the same change that introduces it, by a card that says so.
/// </summary>
[TestClass]
public sealed class ArchitectureRulesTests
{
    private static readonly Dictionary<string, string[]> AllowedProjectReferences = new(StringComparer.Ordinal)
    {
        ["M3UAnalyzer.Domain"] = [],
        ["M3UAnalyzer.Ingestion"] = ["M3UAnalyzer.Domain"],
        ["M3UAnalyzer.Analysis"] = ["M3UAnalyzer.Domain"],
        ["M3UAnalyzer.Data"] = ["M3UAnalyzer.Domain"],
        ["M3UAnalyzer.Application"] = ["M3UAnalyzer.Analysis", "M3UAnalyzer.Data", "M3UAnalyzer.Domain", "M3UAnalyzer.Ingestion"],
        ["M3UAnalyzer.Desktop"] = ["M3UAnalyzer.Application"],
        ["M3UAnalyzer.TestSupport"] = ["M3UAnalyzer.Domain"],
    };

    private static readonly Dictionary<string, string[]> AllowedPackages = new(StringComparer.Ordinal)
    {
        ["M3UAnalyzer.Domain"] = [],
        ["M3UAnalyzer.Ingestion"] = [],
        ["M3UAnalyzer.Analysis"] = [],
        ["M3UAnalyzer.Data"] = ["Microsoft.Data.Sqlite", "Microsoft.EntityFrameworkCore.Design", "Microsoft.EntityFrameworkCore.Sqlite", "SQLitePCLRaw.lib.e_sqlite3"],
        ["M3UAnalyzer.Application"] = [],
        ["M3UAnalyzer.Desktop"] = ["Microsoft.Maui.Controls"],
        ["M3UAnalyzer.TestSupport"] = [],
    };

    private static readonly HashSet<string> ProjectsImportingCore = new(StringComparer.Ordinal)
    {
        "M3UAnalyzer.Ingestion",
        "M3UAnalyzer.Analysis",
        "M3UAnalyzer.Application",
    };

    private static readonly string RepoRoot = FindRepoRoot();

    [TestMethod]
    public void EveryProductionProject_HasARule()
    {
        var projects = ProductionProjects().Select(static p => p.Name).ToArray();

        foreach (var project in projects)
        {
            Assert.IsTrue(AllowedProjectReferences.ContainsKey(project), $"No architecture rule for {project}. Add one deliberately.");
        }
    }

    [TestMethod]
    public void ProductionProjects_ReferenceOnlyAllowedProjects()
    {
        foreach (var (name, path) in ProductionProjects())
        {
            var actual = ProjectReferences(path).OrderBy(static r => r, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(AllowedProjectReferences[name], actual, $"Project references of {name}: {string.Join(", ", actual)}");
        }
    }

    [TestMethod]
    public void ProductionProjects_UseOnlyAllowedPackages()
    {
        foreach (var (name, path) in ProductionProjects())
        {
            var actual = PackageReferences(path).OrderBy(static r => r, StringComparer.Ordinal).ToArray();
            CollectionAssert.AreEqual(AllowedPackages[name], actual, $"Package references of {name}: {string.Join(", ", actual)}");
        }
    }

    [TestMethod]
    public void OnlyAllowedProjects_ImportCoreTargets()
    {
        foreach (var (name, path) in ProductionProjects())
        {
            var imports = XDocument.Load(path).Descendants("Import")
                .Any(static e => ((string?)e.Attribute("Project") ?? string.Empty).EndsWith("M3UndleCore.targets", StringComparison.Ordinal));
            Assert.AreEqual(ProjectsImportingCore.Contains(name), imports, $"Core targets import for {name}");
        }
    }

    [TestMethod]
    public void TestProjects_ReferenceOnlyTheirProjectAndTestSupport()
    {
        foreach (var path in Directory.GetFiles(Path.Combine(RepoRoot, "tests"), "*.Tests.csproj", SearchOption.AllDirectories))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var target = name[..^".Tests".Length];
            var references = ProjectReferences(path).ToArray();

            Assert.IsTrue(references.Contains(target, StringComparer.Ordinal), $"{name} must reference {target}.");
            foreach (var reference in references)
            {
                Assert.IsTrue(
                    reference == target || reference == "M3UAnalyzer.TestSupport",
                    $"{name} references {reference}; only {target} and M3UAnalyzer.TestSupport are allowed.");
            }
        }
    }

    [TestMethod]
    [DataRow("M3UAnalyzer.Domain")]
    [DataRow("M3UAnalyzer.Ingestion")]
    [DataRow("M3UAnalyzer.Analysis")]
    [DataRow("M3UAnalyzer.Data")]
    [DataRow("M3UAnalyzer.Application")]
    public void LowerLayers_DoNotReferenceWebFrameworksOrM3UndleApps(string assemblyName)
    {
        var forbidden = new[] { "Microsoft.AspNetCore", "MudBlazor", "Microsoft.Maui", "M3Undle.Web", "M3Undle.Cli", "M3UAnalyzer.Desktop" };

        var references = Assembly.Load(assemblyName).GetReferencedAssemblies().Select(static a => a.Name ?? string.Empty).ToArray();

        foreach (var reference in references)
        {
            Assert.IsFalse(forbidden.Any(f => reference.StartsWith(f, StringComparison.Ordinal)), $"{assemblyName} references {reference}.");
        }
    }

    [TestMethod]
    [DataRow("M3UAnalyzer.Ingestion")]
    [DataRow("M3UAnalyzer.Analysis")]
    public void PureLayers_DoNotReferencePersistence(string assemblyName)
    {
        var references = Assembly.Load(assemblyName).GetReferencedAssemblies().Select(static a => a.Name ?? string.Empty).ToArray();

        foreach (var reference in references)
        {
            Assert.IsFalse(reference.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal), $"{assemblyName} references {reference}.");
            Assert.IsFalse(reference.StartsWith("Microsoft.Data.Sqlite", StringComparison.Ordinal), $"{assemblyName} references {reference}.");
            Assert.AreNotEqual("M3UAnalyzer.Data", reference, $"{assemblyName} references M3UAnalyzer.Data.");
        }
    }

    [TestMethod]
    public void Data_DoesNotReferenceCore()
    {
        var references = Assembly.Load("M3UAnalyzer.Data").GetReferencedAssemblies().Select(static a => a.Name ?? string.Empty);

        Assert.IsFalse(references.Contains("M3Undle.Core"), "M3UAnalyzer.Data must not reference M3Undle.Core.");
    }

    [TestMethod]
    public void NoFile_ReferencesGitHubPackagesFeed()
    {
        var files = Directory.GetFiles(RepoRoot, "*", SearchOption.AllDirectories)
            .Where(static f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                            && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                            && !f.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                            && !f.Contains($"{Path.DirectorySeparatorChar}.ai_docs{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(static f => f.EndsWith(".csproj", StringComparison.Ordinal)
                            || f.EndsWith(".props", StringComparison.Ordinal)
                            || f.EndsWith(".targets", StringComparison.Ordinal)
                            || f.EndsWith(".config", StringComparison.Ordinal)
                            || f.EndsWith(".yml", StringComparison.Ordinal)
                            || f.EndsWith(".json", StringComparison.Ordinal));

        foreach (var file in files)
        {
            Assert.IsFalse(File.ReadAllText(file).Contains("nuget.pkg.github.com", StringComparison.OrdinalIgnoreCase), $"{file} references GitHub Packages.");
        }
    }

    private static IEnumerable<(string Name, string Path)> ProductionProjects() =>
        Directory.GetFiles(Path.Combine(RepoRoot, "src"), "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(RepoRoot, "tests"), "M3UAnalyzer.TestSupport.csproj", SearchOption.AllDirectories))
            .Select(static p => (System.IO.Path.GetFileNameWithoutExtension(p), p));

    private static IEnumerable<string> ProjectReferences(string csprojPath) =>
        XDocument.Load(csprojPath).Descendants("ProjectReference")
            .Select(static e => (string?)e.Attribute("Include") ?? string.Empty)
            .Where(static include => !include.Contains("M3UndleCoreProjectPath", StringComparison.Ordinal))
            .Select(static include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')));

    private static IEnumerable<string> PackageReferences(string csprojPath) =>
        XDocument.Load(csprojPath).Descendants("PackageReference")
            .Select(static e => (string?)e.Attribute("Include") ?? string.Empty);

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "M3UAnalyzer.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (M3UAnalyzer.slnx) not found.");
    }
}
