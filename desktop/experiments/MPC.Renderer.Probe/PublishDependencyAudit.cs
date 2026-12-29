using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace MPC.Renderer.Probe;

// Evidence only. No dependency is removed, loaded by inspection, or approved.
internal static class PublishDependencyAudit
{
    internal static void Record()
    {
        string root = AppContext.BaseDirectory;
        string evidence = Environment.GetEnvironmentVariable("MPC_RENDER_EVIDENCE_DIR")
            ?? throw new InvalidOperationException("Missing publish evidence directory.");
        Directory.CreateDirectory(evidence);

        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => new
            {
                path = Path.GetRelativePath(root, path).Replace('\\', '/'),
                bytes = new FileInfo(path).Length,
                sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))
            }).ToArray();

        using var deps = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "MPC.Renderer.Probe.deps.json")));
        string targetName = deps.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString()
            ?? throw new InvalidDataException("Missing runtime target name.");
        var target = deps.RootElement.GetProperty("targets").GetProperty(targetName);
        var roslynManifest = target.EnumerateObject()
            .Where(package => IsRoslyn(package.Name.Split('/')[0]))
            .Select(package => new
            {
                package = package.Name,
                runtimeAssets = package.Value.TryGetProperty("runtime", out var runtime)
                    ? runtime.EnumerateObject().Select(asset => asset.Name).ToArray()
                    : Array.Empty<string>(),
                resourceAssets = package.Value.TryGetProperty("resources", out var resources)
                    ? resources.EnumerateObject().Select(asset => asset.Name).ToArray()
                    : Array.Empty<string>()
            }).ToArray();

        var managed = Directory.EnumerateFiles(root, "*.dll", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(ReadManagedAssembly).Where(info => info is not null).ToArray();
        var roslynFiles = files.Where(file => IsRoslyn(Path.GetFileNameWithoutExtension(file.path))).ToArray();
        var report = new
        {
            checkoutCommit = Environment.GetEnvironmentVariable("MPC_AUDIT_CHECKOUT"),
            pullRequestHead = Environment.GetEnvironmentVariable("MPC_AUDIT_HEAD"),
            architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            runtimeTarget = targetName,
            fileCount = files.Length,
            totalBytes = files.Sum(file => file.bytes),
            roslynBytes = roslynFiles.Sum(file => file.bytes),
            roslynFiles,
            roslynManifest,
            managedAssemblies = managed,
            files
        };
        File.WriteAllText(Path.Combine(evidence, "publish-dependency-audit.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            result = "PUBLISH_DEPENDENCY_AUDIT_PASS",
            report.architecture,
            report.runtimeTarget,
            report.fileCount,
            report.totalBytes,
            report.roslynBytes,
            report.roslynManifest,
            roslynFiles = roslynFiles.Select(file => file.path),
            roslynReferencers = managed.Where(info => info is not null && info.RoslynReferences.Length != 0)
        }));
    }

    internal static void RecordLoadedAssemblies(string mode)
    {
        // Snapshot after the render path returned successfully; not evidence
        // of absence in untested paths or assemblies unloaded before this point.
        var assemblies = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetName())
            .OrderBy(name => name.Name, StringComparer.Ordinal).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            result = "PUBLISH_RUNTIME_OBSERVATION",
            mode,
            architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            loadedAssemblyCount = assemblies.Length,
            loadedRoslyn = assemblies.Where(name => IsRoslyn(name.Name ?? ""))
                .Select(name => name.FullName).ToArray()
        }));
    }

    private static AssemblyEvidence? ReadManagedAssembly(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata) return null; // Native library.
        var metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly) return null;
        var definition = metadata.GetAssemblyDefinition();
        var references = metadata.AssemblyReferences.Select(handle =>
        {
            var reference = metadata.GetAssemblyReference(handle);
            return new ReferenceEvidence(metadata.GetString(reference.Name), reference.Version.ToString());
        }).Where(reference => IsRoslyn(reference.Name)).ToArray();
        return new AssemblyEvidence(Path.GetRelativePath(AppContext.BaseDirectory, path).Replace('\\', '/'),
            metadata.GetString(definition.Name), definition.Version.ToString(), references);
    }

    private static bool IsRoslyn(string name) =>
        name.Equals("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Microsoft.CodeAnalysis.", StringComparison.OrdinalIgnoreCase);

    private sealed record ReferenceEvidence(string Name, string Version);
    private sealed record AssemblyEvidence(string Path, string Name, string Version, ReferenceEvidence[] RoslynReferences);
}
