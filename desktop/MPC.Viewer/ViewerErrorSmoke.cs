using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using HelixToolkit.Wpf.SharpDX;
using MPC.StepMesh.Preview;
using MPC.Viewer.Presentation;

namespace MPC.Viewer;

// CI only. Real missing-file failure, and one controlled unexpected producer
// exception. Both exercise the actual viewer exception, status and scene path.
internal sealed class ViewerErrorSmoke
{
    private const string SensitiveSentinel = "UNEXPECTED_INTERNAL_DETAIL_DO_NOT_DISPLAY";
    private readonly string prism;
    private readonly string missing;
    private readonly string expectedHash;
    private MeshGeometryModel3D? slot;
    private int injectUnexpected, injectedCount;
    private int phase, previousFrame;
    private Task? pending;
    internal int Phase => phase;

    internal ViewerErrorSmoke(string prism, string missing)
    {
        Require(!File.Exists(missing) && !Directory.Exists(missing), "MISSING_PATH_EXISTS");
        this.prism = prism;
        this.missing = missing;
        expectedHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(prism)));
    }

    internal StepMeshPreviewResult Read(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Interlocked.Exchange(ref injectUnexpected, 0) == 1)
        {
            Interlocked.Increment(ref injectedCount);
            throw new InvalidOperationException(SensitiveSentinel);
        }
        // Do not inject the I/O error: the real Viewer reader opens an absent file.
        return ViewerWindow.ReadStep(path, token);
    }

    internal bool Advance(ViewerWindow window, Viewport3DX viewport, int frames, int? triangles)
    {
        if (phase == 0)
        {
            if (triangles != 0 || window.ViewModel.State != ViewerState.Ready)
                return false;
            if (viewport.Items.Count != 3 || viewport.Items[2] is not MeshGeometryModel3D initial)
                throw new InvalidOperationException("VIEWER_ERROR_SLOT");
            slot = initial;
            Begin(window, prism, frames);
            return false;
        }

        if (pending is not { IsCompleted: true } done) return false;
        done.GetAwaiter().GetResult();
        if (frames <= previousFrame) return false;
        Require(viewport.Items.Count == 3 && ReferenceEquals(viewport.Items[2], slot) &&
            window.OutstandingLoads == 0, "SLOT_OR_PENDING");

        if (phase is 1 or 3 or 5)
        {
            Require(window.ViewModel.State == ViewerState.PreviewVisible &&
                window.LastSourceFingerprint == expectedHash && window.LastDiagnosticCode is null &&
                window.ViewModel.CanOpen && !window.ViewModel.CanCancel &&
                slot!.Geometry is not null && window.IsMeshVisible, "RECOVERY");
            if (triangles != 12 || !window.IsMeshRenderable) return false;
            Require(Status(window) == "Preview visible", "RECOVERY_STATUS");

            if (phase == 5)
            {
                Require(Volatile.Read(ref injectedCount) == 1, "INJECTION_COUNT");
                Console.WriteLine($"VIEWER_ERROR_RECOVERY_PASS kind=unexpected triangles=12 source={expectedHash}");
                return true;
            }

            if (phase == 3)
            {
                Console.WriteLine($"VIEWER_ERROR_RECOVERY_PASS kind=file_io triangles=12 source={expectedHash}");
                Interlocked.Exchange(ref injectUnexpected, 1);
            }
            Begin(window, phase == 1 ? missing : prism, frames);
            Require(slot!.Geometry is null && !window.IsMeshVisible, "STALE_SCENE");
            return false;
        }

        Require(phase is 2 or 4, "PHASE");
        string code = phase == 2 ? "VIEWER_FILE_IO" : "VIEWER_UNEXPECTED";
        string safeStatus = phase == 2 ? "The selected file cannot be read." :
            "Could not open STEP file. See diagnostic log.";
        Require(window.ViewModel.State == ViewerState.LoadFailed &&
            window.LastDiagnosticCode == code && window.LastSourceFingerprint is null &&
            slot!.Geometry is null && !window.IsMeshVisible &&
            window.ViewModel.CanOpen && !window.ViewModel.CanCancel, "ERROR_STATE");
        if (triangles != 0) return false;
        Require(window.ViewModel.StatusText == safeStatus && Status(window) == safeStatus, "SAFE_STATUS");
        Console.WriteLine($"VIEWER_ERROR_PATH_PASS code={code} triangles=0 outstanding=0 safe_message=1");
        Begin(window, prism, frames);
        return false;
    }

    internal void VerifyClosed(ViewerWindow window)
    {
        Require(phase == 5 && window.IsClosing && window.OutstandingLoads == 0 &&
            pending is { IsCompletedSuccessfully: true }, "CLOSE");
        slot = null;
        pending = null;
    }

    private void Begin(ViewerWindow window, string path, int frames)
    {
        previousFrame = frames;
        phase++;
        pending = window.LoadStepAsync(path);
    }

    private static string Status(ViewerWindow window) =>
        window.Content is DockPanel panel && panel.Children.Count > 0 &&
        panel.Children[0] is TextBlock status ? status.Text :
        throw new InvalidOperationException("VIEWER_ERROR_STATUS_CONTROL");

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new InvalidOperationException("VIEWER_ERROR_" + code);
    }
}
