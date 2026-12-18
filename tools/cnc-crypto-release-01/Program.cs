using System.Text.Json;
using NSec.Cryptography;
using System.Diagnostics;
using System.Security.Cryptography;
// Isolated .NET 9 measurement harness. No MPC runtime dependency.
// Only the independently dual-admitted immutable key set is consumable here.
using var input = JsonDocument.Parse(File.ReadAllBytes(args[0]));
using var trust = JsonDocument.Parse(File.ReadAllBytes(args[1]));
var keys = trust.RootElement.GetProperty("keys").EnumerateArray().Select(x=>x.GetString()!).ToHashSet(StringComparer.Ordinal);
var rows = new List<object>();
foreach (var v in input.RootElement.GetProperty("vectors").EnumerateArray())
{
    var key=v.GetProperty("key").GetString()!;
    bool admitted=keys.Contains(key), verified=false;
    if (admitted)
    {
        var k=PublicKey.Import(SignatureAlgorithm.Ed25519,Convert.FromHexString(key),KeyBlobFormat.RawPublicKey);
        var signature=Convert.FromHexString(v.GetProperty("signature").GetString()!);
        verified=signature.Length==64 && SignatureAlgorithm.Ed25519.Verify(k,Convert.FromHexString(v.GetProperty("message").GetString()!),signature);
    }
    rows.Add(new {id=v.GetProperty("id").GetString(),keyAdmitted=admitted,verified});
}
File.WriteAllText(args[2],JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
// Do not let an ambient native DLL silently satisfy the experiment.
var loaded=Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Where(m=>string.Equals(Path.GetFileName(m.FileName),"libsodium.dll",StringComparison.OrdinalIgnoreCase)).ToArray();
if(loaded.Length!=1)throw new InvalidOperationException("Expected exactly one loaded libsodium.dll");
var actual=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(loaded[0].FileName))).ToLowerInvariant();
using var locks=JsonDocument.Parse(File.ReadAllBytes(args[3]));
var pin=locks.RootElement.EnumerateArray().Single(s=>s.GetProperty("name").GetString()=="libsodium").GetProperty("files").GetProperty("runtimes/win-x64/native/libsodium.dll").GetString();
if(actual!=pin)throw new InvalidOperationException("Loaded native binary pin mismatch");
