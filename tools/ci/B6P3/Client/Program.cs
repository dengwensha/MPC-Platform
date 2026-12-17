using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using B6P3.Library;

internal static class Program
{
    private static string Quote(string value) => "\"" + value + "\"";
    private static void Mark(string dir, string name, string text)
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path + ".tmp", text);
        File.Move(path + ".tmp", path);
    }
    private static string WaitMarker(string dir, string name)
    {
        string path = Path.Combine(dir, name);
        var watch = Stopwatch.StartNew();
        while (!File.Exists(path))
        {
            if (watch.ElapsedMilliseconds > 60000) throw new TimeoutException(name);
            Thread.Sleep(20);
        }
        return File.ReadAllText(path);
    }
    private static string LibraryHash()
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(typeof(Lease).Assembly.Location))).Replace("-", "");
    }
    private static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    private static int Run(string[] args)
    {
        string mode = args[0];
        if (mode == "quick-worker") return 0;
        if (mode == "grandchild")
        {
            WaitMarker(args[1], "release");
            Mark(args[1], "grandchild-completed", "normal");
            return 0;
        }
        if (mode == "worker")
        {
            string dir = args[1], executable = args[2];
            int breakawayError = Lease.AttemptBreakawayForTest(executable);
            using (var child = Process.Start(new ProcessStartInfo(executable, "grandchild " + Quote(dir)) { UseShellExecute = false })
                ?? throw new InvalidOperationException("grandchild not started"))
            {
                Mark(dir, "tree", Process.GetCurrentProcess().Id + "|" + child.Id + "|" + breakawayError);
                WaitMarker(dir, "release");
                if (!child.WaitForExit(10000) || child.ExitCode != 0) throw new InvalidOperationException("grandchild exit failed");
                Mark(dir, "worker-completed", "normal");
            }
            return 0;
        }
        if (mode == "observer")
        {
            using (Lease.HoldOldJobForTest(args[1]))
            {
                Mark(args[2], "observer-ready", "ok");
                WaitMarker(args[2], "observer-release");
            }
            return 0;
        }
        string key = args[1];
        if (mode == "lifecycle-stress")
        {
            const int warmup = 5, cycles = 30;
            using (var self = Process.GetCurrentProcess())
            {
                Action cycle = () =>
                {
                    using (var item = Lease.TryAcquire(key, out string d))
                    {
                        if (item == null || d != "ADMITTED") throw new InvalidOperationException("stress admission");
                        item.Start(args[3], "quick-worker");
                        if (item.WaitWorkerTerminal(10000) != 0) throw new InvalidOperationException("stress worker exit");
                        item.WaitEmpty(5000);
                    }
                };
                for (int i = 0; i < warmup; i++) cycle();
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                self.Refresh();
                int handlesBefore = self.HandleCount, threadsBefore = self.Threads.Count;
                long privateBefore = self.PrivateMemorySize64;
                int maxHandles = handlesBefore, maxThreads = threadsBefore;
                for (int i = 0; i < cycles; i++)
                {
                    cycle();
                    self.Refresh();
                    maxHandles = Math.Max(maxHandles, self.HandleCount);
                    maxThreads = Math.Max(maxThreads, self.Threads.Count);
                }
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                self.Refresh();
                int handlesAfter = self.HandleCount, threadsAfter = self.Threads.Count;
                long privateAfter = self.PrivateMemorySize64;
                // Experimental screening thresholds, not a general leak proof.
                Mark(args[2], "stress-proof", string.Join("|", new[] { cycles.ToString(),
                    handlesBefore.ToString(), handlesAfter.ToString(), maxHandles.ToString(),
                    threadsBefore.ToString(), threadsAfter.ToString(), maxThreads.ToString(),
                    privateBefore.ToString(), privateAfter.ToString() }));
                if (handlesAfter > handlesBefore + 4 || threadsAfter > threadsBefore + 2 ||
                    privateAfter > privateBefore + 16L * 1024 * 1024)
                    throw new InvalidOperationException("stress resource growth screen failed");
            }
            return 0;
        }
        if (mode == "cleanup-fault")
        {
            using (var item = Lease.TryAcquire(key, out string d))
            {
                if (item == null || d != "ADMITTED") throw new InvalidOperationException("fault admission");
                string folder = args[2], exe = args[3];
                int pid = item.Start(exe, "worker " + Quote(folder) + " " + Quote(exe));
                var ids = WaitMarker(folder, "tree").Split('|');
                if (pid != int.Parse(ids[0]) || item.ActiveProcesses != 2) throw new InvalidOperationException("fault tree missing");
                item.InjectCleanupFailureOnceForTest();
                bool failed = false;
                try { item.Dispose(); }
                catch (InvalidOperationException e) when (e.Message == "INJECTED_CLEANUP_PROOF_FAILURE") { failed = true; }
                if (!failed || item.ActiveProcesses != 2) throw new InvalidOperationException("fault proof absent");
                using (var second = Lease.TryAcquire(key, out string busy))
                    if (second != null || busy != "BUSY") throw new InvalidOperationException("fault lost local reservation");
                bool relaunchRejected = false;
                try { item.Start(exe, "never-run"); }
                catch (InvalidOperationException) { relaunchRejected = true; }
                if (!relaunchRejected) throw new InvalidOperationException("fault lease relaunched");
                Mark(folder, "fault-ready", ids[0] + "|" + ids[1]);
                WaitMarker(folder, "fault-cleanup");
                // Explicit test-controller retry, not automatic recovery.
                item.Dispose();
                Mark(folder, "fault-terminal", "confirmed");
            }
            return 0;
        }
        if (mode == "inspect-recovery")
        {
            string state = Lease.InspectRecovery(key, out uint? active);
            Mark(args[2], args[3], state + "|" + (active.HasValue ? active.Value.ToString() : "unknown"));
            return 0;
        }
        if (mode == "local-admission")
        {
            string same, other = "", independent, after;
            Exception? threadError = null;
            using (var first = Lease.TryAcquire(key, out string initial))
            {
                if (first == null || initial != "ADMITTED") throw new InvalidOperationException("initial admission failed");
                using (var duplicate = Lease.TryAcquire(key.ToUpperInvariant(), out same))
                    if (duplicate != null || same != "BUSY") throw new InvalidOperationException("same-thread duplicate admitted");
                var thread = new Thread(() =>
                {
                    try
                    {
                        using (var duplicate = Lease.TryAcquire(key, out other))
                            if (duplicate != null || other != "BUSY") throw new InvalidOperationException("cross-thread duplicate admitted");
                    }
                    catch (Exception e) { threadError = e; }
                }) { IsBackground = true };
                thread.Start();
                if (!thread.Join(5000)) throw new TimeoutException("admission must not queue");
                if (threadError != null) throw new InvalidOperationException("cross-thread admission", threadError);
                using (var distinct = Lease.TryAcquire(Guid.NewGuid().ToString("N"), out independent))
                    if (distinct == null || independent != "ADMITTED") throw new InvalidOperationException("distinct key wrongly blocked");
            }
            using (var again = Lease.TryAcquire(key, out after))
                if (again == null || after != "ADMITTED") throw new InvalidOperationException("local reservation not released");
            Mark(args[2], "admission-proof", string.Join("|", new[] { same, other, independent, after }));
            return 0;
        }
        if (mode == "cross-thread-release")
        {
            Lease? acquired = null;
            Exception? acquisitionError = null;
            var acquiring = new Thread(() =>
            {
                try
                {
                    acquired = Lease.TryAcquire(key, out string d);
                    if (acquired == null || d != "ADMITTED") throw new InvalidOperationException("admission failed");
                }
                catch (Exception e) { acquisitionError = e; }
            }) { IsBackground = true };
            acquiring.Start();
            if (!acquiring.Join(10000) || acquisitionError != null || acquired == null)
                throw new InvalidOperationException("acquisition thread failed", acquisitionError);
            using (var held = acquired)
            {
                string folder = args[2], exe = args[3];
                int pid = held.Start(exe, "worker " + Quote(folder) + " " + Quote(exe));
                var treeIds = WaitMarker(folder, "tree").Split('|');
                if (pid != int.Parse(treeIds[0]) || held.ActiveProcesses != 2 ||
                    !held.Contains(int.Parse(treeIds[1]))) throw new InvalidOperationException("tree proof missing");
                Mark(folder, "cross-ready", treeIds[0] + "|" + treeIds[1]);
                WaitMarker(folder, "cross-dispose");
                Exception? firstError = null, secondError = null;
                var first = new Thread(() => { try { held.Dispose(); } catch (Exception e) { firstError = e; } }) { IsBackground = true };
                var second = new Thread(() => { try { held.Dispose(); } catch (Exception e) { secondError = e; } }) { IsBackground = true };
                first.Start(); second.Start();
                if (!first.Join(15000) || !second.Join(15000) || firstError != null || secondError != null)
                    throw new InvalidOperationException("cross-thread cleanup failed", firstError ?? secondError);
                Mark(folder, "cross-terminal", "confirmed");
            }
            return 0;
        }
        var lease = Lease.TryAcquire(key, out string decision);
        Console.WriteLine(decision);
        if (lease == null) return decision == "BUSY" ? 10 : 11;
        using (lease)
        {
            if (mode == "try") return 0;
            if (mode == "invalid-attribute")
            {
                bool rejected = false;
                try { lease.Start(args[3], "never-run", invalidJobAttributeForTest: true); }
                catch (System.ComponentModel.Win32Exception) { rejected = true; }
                if (!rejected || lease.ActiveProcesses != 0) throw new InvalidOperationException("invalid attribute was not rejected");
                Mark(args[2], "invalid-rejected", "0");
                return 0;
            }
            if (mode != "hold" && mode != "pre-resume-crash" && mode != "forced") throw new InvalidOperationException("unknown mode");
            string dir = args[2], executable = args[3];
            int workerPid = lease.Start(executable, "worker " + Quote(dir) + " " + Quote(executable), pid =>
            {
                Mark(dir, "atomic-member", pid + "|1");
                if (mode == "pre-resume-crash") WaitMarker(dir, "never-resume");
            });
            var tree = WaitMarker(dir, "tree").Split('|');
            int childPid = int.Parse(tree[0]), grandchildPid = int.Parse(tree[1]), breakaway = int.Parse(tree[2]);
            if (workerPid != childPid || !lease.Contains(childPid) || !lease.Contains(grandchildPid) || lease.ActiveProcesses != 2 || breakaway != 5)
                throw new InvalidOperationException("tree membership or breakaway check failed: " + string.Join("|", tree));
            Mark(dir, "host-ready", string.Join("|", new[] { childPid.ToString(), grandchildPid.ToString(), breakaway.ToString(),
                lease.ActiveProcesses.ToString(), LibraryHash(), Environment.Version.ToString() }));
            WaitMarker(dir, mode == "forced" ? "force-owner" : "release");
            if (mode == "forced")
            {
                // Dispose on the owning thread terminates the Job and verifies the retained handle.
                lease.Dispose();
                Mark(dir, "forced-terminal", "confirmed");
                return 0;
            }
            if (lease.WaitWorkerTerminal(15000) != 0) throw new InvalidOperationException("worker nonzero exit");
            lease.WaitEmpty(15000);
            Mark(dir, "retained-terminal", "0");
            Mark(dir, "job-empty", "0");
        }
        return 0;
    }
}
