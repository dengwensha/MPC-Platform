using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using MPC.Application.Inventory;

namespace MPC.Application.Tests.Inventory;

public sealed class B6ArchitectureGuardTests
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    // VM-020: declared product project graph. This intentionally does not require
    // a new runtime project or forbid the existing STEP-specific Application path.
    [Fact]
    public void ProductProjectGraph_PreservesCadBoundaryAndHasNoCycles()
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "MPC.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        string source = Path.Combine(root.FullName, "src");
        var projects = Directory.EnumerateFiles(source, "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p)!, p => p, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("MPC.Host.SolidWorks", projects.Keys);
        Assert.Contains("MPC.Worker", projects.Keys);
        Assert.Contains("MPC.Application", projects.Keys);
        Assert.Contains("MPC.Contracts", projects.Keys);

        var graph = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, path) in projects)
        {
            var xml = XDocument.Load(path);
            var references = xml.Descendants()
                .Where(e => e.Name.LocalName is "ProjectReference" or "Reference" or "PackageReference")
                .Select(e => (LocalName: e.Name.LocalName, Include: (string?)e.Attribute("Include") ?? ""))
                .ToArray();
            string[] dependencies = references.Where(r => r.LocalName == "ProjectReference")
                .Select(r => Path.GetFileNameWithoutExtension(r.Include.Replace('\\', '/'))!).ToArray();
            graph.Add(name, dependencies);
            Assert.All(dependencies, d => Assert.Contains(d, projects.Keys));

            if (name == "MPC.Host.SolidWorks")
            {
                Assert.Equal(new[] { "MPC.Contracts" }, dependencies);
                continue;
            }

            Assert.DoesNotContain(references, r =>
                r.Include.Contains("SolidWorks.Interop", StringComparison.OrdinalIgnoreCase) ||
                r.Include.Contains("MPC.Host.", StringComparison.OrdinalIgnoreCase));
        }

        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var complete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Visit(string name)
        {
            if (complete.Contains(name)) return;
            Assert.True(active.Add(name), $"Product project dependency cycle at {name}.");
            foreach (string dependency in graph[name]) Visit(dependency);
            active.Remove(name);
            complete.Add(name);
        }
        foreach (string name in graph.Keys) Visit(name);
    }

    // VM-023: assembly-wide direct decision-return paths, not just Inventory.
    [Theory]
    [InlineData(typeof(InventoryDecision), typeof(InventoryDecision.InventoryEvidenceGate))]
    [InlineData(typeof(TargetDecision), typeof(TargetDecision.TargetEvidenceGate))]
    public void DecisionIssuer_IsRestrictedToOwnedEvidenceGate(Type decision, Type issuer)
    {
        Assert.True(decision.IsSealed);
        Assert.False(decision.IsVisible);
        var constructor = Assert.Single(decision.GetConstructors(Declared));
        Assert.True(constructor.IsPrivate);
        Assert.All(decision.GetProperties(Declared), p => Assert.Null(p.SetMethod));

        var producers = decision.Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(Declared))
            .Where(m => m.ReturnType == decision)
            .ToArray();
        var method = Assert.Single(producers);
        Assert.Equal(issuer, method.DeclaringType);
        Assert.Equal("Evaluate", method.Name);
        Assert.True(method.IsStatic);
        Assert.True(method.IsAssembly);
        Assert.Equal(new[] { typeof(InventoryEvidence), typeof(InventoryEvidence.ImportSession) },
            method.GetParameters().Select(p => p.ParameterType).ToArray());
    }

    [Fact]
    public void Application_ExposesNoAdditionalFriendAssemblyOrCadReference()
    {
        Assembly assembly = typeof(InventoryDecision).Assembly;
        Assert.Equal(new[] { "MPC.Application.Tests" },
            assembly.GetCustomAttributes<InternalsVisibleToAttribute>()
                .Select(a => a.AssemblyName).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a =>
            (a.Name ?? "").StartsWith("MPC.Host.", StringComparison.OrdinalIgnoreCase) ||
            (a.Name ?? "").StartsWith("SolidWorks.Interop", StringComparison.OrdinalIgnoreCase));
    }
}
