using System.Runtime;
using System.Text.Json;

public static class StartupHook
{
    public static void Initialize()
    {
        string? path = Environment.GetEnvironmentVariable("MPC_P2R_GC_PATH");
        if (string.IsNullOrWhiteSpace(path)) return;
        long initial = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        int start0 = GC.CollectionCount(0), start1 = GC.CollectionCount(1), start2 = GC.CollectionCount(2);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            long final = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
            int gen0 = GC.CollectionCount(0) - start0, gen1 = GC.CollectionCount(1) - start1,
                gen2 = GC.CollectionCount(2) - start2;
            try
            {
                File.WriteAllText(path, JsonSerializer.Serialize(new {
                    Runtime = Environment.Version.ToString(), ServerGC = GCSettings.IsServerGC,
                    InitialAvailableBytes = initial, FinalAvailableBytes = final,
                    ExplicitGcHex = Environment.GetEnvironmentVariable("DOTNET_GCHeapHardLimit"),
                    Gen0 = gen0, Gen1 = gen1, Gen2 = gen2
                }));
            }
            catch (Exception) { /* Missing diagnostic is inconclusive. */ }
        };
    }
}
