using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MPC.Connectors.Diagnostics;
using MPC.Connectors.Step.Models;
using MPC.Connectors.Step.Readers;
using MPC.Connectors.Step.Validation;

if (args.Length != 2 || (args[1] != "phases" && args[1] != "control"))
    throw new ArgumentException("Expected input and phases|control.");
string input = args[0], mode = args[1];
string HashFile(string path) { using var f = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(f)); }
string inputHash = HashFile(input);
var phases = new List<object>();
T Measure<T>(string name, Func<T> action)
{
    long start = GC.GetTotalAllocatedBytes(true);
    int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
    var watch = Stopwatch.StartNew();
    T result = action();
    watch.Stop();
    long allocated = GC.GetTotalAllocatedBytes(true) - start;
    using var p = Process.GetCurrentProcess();
    p.Refresh();
    phases.Add(new { Name = name, ElapsedMs = watch.Elapsed.TotalMilliseconds, AllocatedBytes = allocated,
        PeakWorkingSetBytes = p.PeakWorkingSet64, WorkingSetBytes = p.WorkingSet64,
        ManagedHeapApproxBytes = GC.GetTotalMemory(false), Gen0 = GC.CollectionCount(0)-g0,
        Gen1 = GC.CollectionCount(1)-g1, Gen2 = GC.CollectionCount(2)-g2 });
    return result;
}
var validator = new StepDataInventoryValidator();
var reader = new StepDataEntityReader(validator);
StepDataInventory inventory;
IReadOnlyList<CadDiagnostic> diagnostics;
byte[] bytes = Measure("SourceCapture", () => File.ReadAllBytes(input));
using var stream = new MemoryStream(bytes, writable: false);
if (mode == "control")
{
    var result = Measure("ReadCaptured", () => reader.ReadCaptured(stream));
    inventory = result.Value ?? throw new InvalidOperationException("Inventory unavailable.");
    diagnostics = result.Diagnostics;
}
else
{
    const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
    var extract = typeof(StepDataEntityReader).GetMethod("ExtractDataSection", flags)!.CreateDelegate<Func<string,string?>>();
    var split = typeof(StepDataEntityReader).GetMethod("SplitStatements", flags)!.CreateDelegate<Func<string,IReadOnlyList<string>>>();
    var create = typeof(StepDataEntityReader).GetMethod("CreateEntityRecord", flags)!.CreateDelegate<Func<string,StepDataEntityRecord>>();
    using var textReader = new StreamReader(stream, Encoding.UTF8, true, 1024, true);
    string content = Measure("ReadToEnd", textReader.ReadToEnd);
    string section = Measure("ExtractDataSection", () => extract(content)) ?? throw new InvalidOperationException("DATA unavailable.");
    var statements = Measure("SplitStatements", () => split(section));
    var allDiagnostics = new List<CadDiagnostic>();
    var entities = Measure("CreateEntityRecord", () => {
        var list = new List<StepDataEntityRecord>();
        foreach (var statement in statements)
        {
            var record = create(statement);
            list.Add(record);
            allDiagnostics.AddRange(record.Diagnostics);
        }
        return list;
    });
    Measure("Validate", () => { allDiagnostics.AddRange(validator.Validate(entities)); return allDiagnostics.Count; });
    inventory = Measure("StepDataInventory", () => new StepDataInventory(entities));
    diagnostics = allDiagnostics;
}
using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
foreach (var entity in inventory.Entities)
{
    hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(entity));
    hash.AppendData(new byte[] { 10 });
}
foreach (var diagnostic in diagnostics)
{
    hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(diagnostic));
    hash.AppendData(new byte[] { 10 });
}
var fingerprint = Convert.ToHexString(hash.GetHashAndReset());
if (HashFile(input) != inputHash) throw new InvalidOperationException("Input changed.");
Console.WriteLine(JsonSerializer.Serialize(new { InputSha256 = inputHash, Mode = mode,
    RecordCount = inventory.TotalEntityCount, DiagnosticCount = diagnostics.Count,
    Fingerprint = fingerprint, Runtime = Environment.Version.ToString(),
    ReaderAssemblySha256 = HashFile(typeof(StepDataEntityReader).Assembly.Location), Phases = phases }));
