// Owner-approved prototype validation policy only; not a release capacity or GC setting.
internal static class WorkerMemoryPolicy
{
    public const ulong ResidentLimitBytes = 512UL * 1024 * 1024;
    public const ulong JobCommitLimitBytes = 512UL * 1024 * 1024;

    public static string? Rejection(WorkerResourceObservation? resources)
    {
        if (resources is null || resources.ResidentPeakBytes == 0 || resources.JobCommitPeakBytes == 0 ||
            resources.ProcessCommitPeakBytes == 0 || resources.ProcessCommitPeakBytes > resources.JobCommitPeakBytes)
            return "RESOURCE_OBSERVATION_INVALID";
        if (resources.JobCommitLimitBytes != JobCommitLimitBytes) return "RESOURCE_LIMIT_READBACK";
        if (resources.ResidentPeakBytes > ResidentLimitBytes) return "RESOURCE_RESIDENT_LIMIT";
        if (resources.JobCommitPeakBytes > JobCommitLimitBytes) return "RESOURCE_JOB_COMMIT_LIMIT";
        return null;
    }

    public static void RequireAccepted(WorkerResourceObservation? resources)
    {
        if (Rejection(resources) is { } reason) throw new InvalidDataException(reason);
    }

    public static void VerifyBoundaries()
    {
        ulong r = ResidentLimitBytes, c = JobCommitLimitBytes;
        Expect(new(r - 1, c - 1, c - 1, c), null);
        Expect(new(r, c, c, c), null);
        Expect(new(r + 1, c - 1, c - 1, c), "RESOURCE_RESIDENT_LIMIT");
        Expect(new(r - 1, c + 1, c + 1, c), "RESOURCE_JOB_COMMIT_LIMIT");
        Expect(null, "RESOURCE_OBSERVATION_INVALID");
        Expect(new(0, c, c, c), "RESOURCE_OBSERVATION_INVALID");
        Expect(new(r, 0, 0, c), "RESOURCE_OBSERVATION_INVALID");
        Expect(new(r, c, c, c - 1), "RESOURCE_LIMIT_READBACK");
        Expect(new(r, c, c + 1, c), "RESOURCE_OBSERVATION_INVALID");
        Console.WriteLine("MESH_WORKER_MEMORY_POLICY_PASS cases=9 positive=2 negative=7");

        static void Expect(WorkerResourceObservation? resources, string? expected)
        {
            if (Rejection(resources) != expected) throw new InvalidOperationException("MEMORY_POLICY_BOUNDARY");
        }
    }
}
