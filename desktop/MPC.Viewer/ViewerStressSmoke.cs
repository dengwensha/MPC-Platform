using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using HelixToolkit.Wpf.SharpDX;
using MPC.Viewer.Presentation;

namespace MPC.Viewer;

// CI only: 20 real STEP import/rejection pairs on the same viewport.
// Resource counters are observations, not a leak verdict or a product limit.
internal sealed class ViewerStressSmoke
{
    private const int Cycles = 20;
    private readonly string prism;
    private readonly string cylinder;
    private readonly string expectedHash;
    private MeshGeometryModel3D? slot;
    private Task? pending;
    private int cycles;
    private int previousFrame;
    private int phase;
    internal int Phase => phase;

    internal ViewerStressSmoke(string prism, string cylinder)
    {
        this.prism = prism;
        this.cylinder = cylinder;
        expectedHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(prism)));
    }

    internal bool Advance(ViewerWindow window, Viewport3DX viewport, int frames, int? triangles)
    {
        if (phase == 0)
        {
            if (triangles != 0 || window.ViewModel.State != ViewerState.Ready)
                return false;
            if (viewport.Items.Count != 3 || viewport.Items[2] is not MeshGeometryModel3D initial)
                throw new InvalidOperationException("VIEWER_STRESS_INITIAL_SLOT");
            slot = initial;
            CheckSlot(viewport);
            Require(slot!.Geometry is null && !window.IsMeshVisible, "INITIAL_EMPTY");
            Measure(0);
            Begin(window, prism, frames);
            phase = 1;
            return false;
        }

        if (pending is not { IsCompleted: true } finished)
            return false;
        finished.GetAwaiter().GetResult();
        if (frames <= previousFrame)
            return false;
        CheckSlot(viewport);
        Require(window.OutstandingLoads == 0, "OUTSTANDING_LOAD");

        if (phase == 1)
        {
            Require(window.ViewModel.State == ViewerState.PreviewVisible &&
                window.LastSourceFingerprint == expectedHash &&
                window.LastDiagnosticCode is null && slot!.Geometry is not null &&
                window.IsMeshVisible, "EXPECTED_PREVIEW");
            if (triangles != 12 || !window.IsMeshRenderable)
                return false;
            Console.WriteLine($"VIEWER_STRESS_LOAD_PASS cycle={cycles + 1:D2} triangles=12 source={expectedHash}");
            Begin(window, cylinder, frames);
            // The previous geometry must disappear immediately, before the
            // background rejection returns.
            Require(slot!.Geometry is null && !window.IsMeshVisible, "STALE_SCENE");
            phase = 2;
            return false;
        }

        Require(phase == 2 && window.ViewModel.State == ViewerState.LoadFailed &&
            window.LastDiagnosticCode == "MESH_UNSUPPORTED_PLANAR_SOLID" &&
            window.LastSourceFingerprint is null && slot!.Geometry is null &&
            !window.IsMeshVisible, "EXPECTED_CLEAR");
        if (triangles != 0)
            return false;
        cycles++;
        Console.WriteLine($"VIEWER_STRESS_CLEAR_PASS cycle={cycles:D2} triangles=0 slot=1 outstanding=0");
        if (cycles % 5 == 0)
            Measure(cycles);
        if (cycles == Cycles)
        {
            phase = 3;
            return true;
        }
        Begin(window, prism, frames);
        phase = 1;
        return false;
    }

    internal void VerifyClosed(ViewerWindow window)
    {
        Require(phase == 3 && cycles == Cycles && window.IsClosing &&
            window.OutstandingLoads == 0 && pending is { IsCompletedSuccessfully: true },
            "CLOSE");
        slot = null;
        pending = null;
        Console.WriteLine("VIEWER_STRESS_CLOSE_PASS cycles=20 outstanding=0");
    }

    private void Begin(ViewerWindow window, string path, int frames)
    {
        previousFrame = frames;
        pending = window.LoadStepAsync(path);
    }

    private void CheckSlot(Viewport3DX viewport)
    {
        Require(viewport.Items.Count == 3 && ReferenceEquals(viewport.Items[2], slot), "SLOT_CHANGED");
    }

    private static void Measure(int cycle)
    {
        // No forced collection: capture ordinary process behavior, with the
        // same sampling point after each observed empty frame.
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        Console.WriteLine($"VIEWER_STRESS_SAMPLE cycle={cycle:D2} managed_bytes={GC.GetTotalMemory(false)} " +
            $"private_bytes={process.PrivateMemorySize64} working_set_bytes={process.WorkingSet64} handles={process.HandleCount}");
    }

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new InvalidOperationException("VIEWER_STRESS_" + code);
    }
}
