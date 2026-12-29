using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using MPC.StepMesh.Preview;
using MPC.Viewer.Presentation;

namespace MPC.Viewer;

// Deterministic delayed *real STEP* results. The test blocks after parsing,
// so cancellation cannot accidentally turn the stale-success case into an
// early producer cancellation. Normal use has no injected reader.
internal sealed class ViewerLifecycleSmoke(string prism, string cylinder)
{
    private sealed class Hold(bool releaseOnCancel = false)
    {
        internal readonly TaskCompletionSource<bool> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly bool ReleaseOnCancel = releaseOnCancel;
        internal int Entered;
        internal CancellationToken Token;
    }

    private Hold? nextHold;
    private Hold? currentHold;
    private Task? first, obsolete, latest;
    private int calls, concurrent, previewTransitions, uiThread, heartbeat;
    private int phase;
    internal int Phase => phase;

    internal StepMeshPreviewResult Read(string path, CancellationToken token)
    {
        Require(Environment.CurrentManagedThreadId != uiThread, "ON_DISPATCHER");
        int overlap = Interlocked.Increment(ref concurrent);
        try
        {
            Require(overlap == 1, "OVERLAPPING_PRODUCERS");
            Interlocked.Increment(ref calls);
            var hold = Interlocked.Exchange(ref nextHold, null);
            var result = ViewerWindow.ReadStep(path, token);
            if (hold is not null)
            {
                Require(result.Succeeded, "EXPECTED_DELAYED_SUCCESS");
                hold.Token = token;
                using var registration = hold.ReleaseOnCancel
                    ? token.Register(() => hold.Release.TrySetResult(true))
                    : default;
                Volatile.Write(ref hold.Entered, 1);
                Require(hold.Release.Task.Wait(TimeSpan.FromSeconds(15)), "HOLD_TIMEOUT");
                // Deliberately return success even after token cancellation.
            }
            return result;
        }
        finally
        {
            Interlocked.Decrement(ref concurrent);
        }
    }

    internal bool Advance(ViewerWindow window, int? triangles)
    {
        switch (phase)
        {
            case 0:
                if (window.ViewModel.State != ViewerState.Ready || triangles != 0)
                    return false;
                uiThread = Environment.CurrentManagedThreadId;
                window.ViewModel.PropertyChanged += ObservePreview;
                first = BeginHeld(window);
                phase = 1;
                return false;
            case 1:
                if (!Entered()) return false;
                Require(window.ViewModel.State == ViewerState.Loading && window.ViewModel.CanOpen &&
                    window.ViewModel.CanCancel && !window.IsMeshVisible, "LOADING_STATE");
                if (++heartbeat < 3) return false;
                Console.WriteLine("VIEWER_DISPATCHER_HEARTBEAT_PASS ticks=3 interval_ms=100");
                obsolete = window.LoadStepAsync(prism);
                latest = window.LoadStepAsync(cylinder);
                Require(currentHold!.Token.IsCancellationRequested, "SUPERSESSION_TOKEN");
                Require(Volatile.Read(ref calls) == 1, "QUEUED_PRODUCER_STARTED");
                currentHold!.Release.TrySetResult(true);
                phase = 2;
                return false;
            case 2:
                if (!Finished(first) || !Finished(obsolete) || !Finished(latest)) return false;
                Require(window.ViewModel.State == ViewerState.LoadFailed &&
                    window.LastDiagnosticCode == "MESH_UNSUPPORTED_PLANAR_SOLID" &&
                    window.LastSourceFingerprint is null && !window.IsMeshVisible &&
                    previewTransitions == 0 && Volatile.Read(ref calls) == 2 &&
                    window.OutstandingLoads == 0, "LATEST_ONLY");
                if (triangles != 0) return false;
                Console.WriteLine("VIEWER_LATEST_REQUEST_PASS submitted=3 producers=2 stale_previews=0");
                first = BeginHeld(window);
                phase = 3;
                return false;
            case 3:
                if (!Entered()) return false;
                window.CancelLoad();
                Require(currentHold!.Token.IsCancellationRequested, "CANCEL_TOKEN");
                currentHold!.Release.TrySetResult(true);
                phase = 4;
                return false;
            case 4:
                if (!Finished(first)) return false;
                Require(window.ViewModel.State == ViewerState.Cancelled &&
                    window.LastSourceFingerprint is null && window.LastDiagnosticCode is null &&
                    !window.IsMeshVisible && previewTransitions == 0 &&
                    window.OutstandingLoads == 0 && !window.ViewModel.CanCancel, "CANCEL_STATE");
                if (triangles != 0) return false;
                Console.WriteLine("VIEWER_CANCEL_PASS stale_previews=0 triangles=0");
                first = window.LoadStepAsync(prism);
                phase = 5;
                return false;
            case 5:
                if (!Finished(first)) return false;
                Require(window.ViewModel.State == ViewerState.PreviewVisible &&
                    window.LastSourceFingerprint is not null && previewTransitions == 1, "RECOVERY_STATE");
                if (triangles != 12 || !window.IsMeshRenderable) return false;
                Console.WriteLine("VIEWER_CANCEL_RECOVERY_PASS triangles=12");
                first = BeginHeld(window, releaseOnCancel: true);
                phase = 6;
                return false;
            case 6:
                if (!Entered()) return false;
                Require(window.OutstandingLoads == 1 && !window.IsMeshVisible &&
                    window.ViewModel.State == ViewerState.Loading, "CLOSE_PENDING");
                // Program calls Window.Close while the real result is blocked.
                // Only the close cancellation releases the worker.
                phase = 7;
                return true;
            default:
                throw new InvalidOperationException("VIEWER_LIFECYCLE_PHASE");
        }
    }

    internal void VerifyClosed(ViewerWindow window)
    {
        Require(phase == 7 && window.IsClosing && Finished(first) &&
            window.OutstandingLoads == 0 && window.ViewModel.State == ViewerState.Closing &&
            Volatile.Read(ref concurrent) == 0 &&
            currentHold!.Token.IsCancellationRequested && previewTransitions == 1 &&
            window.LastSourceFingerprint is null && window.LastDiagnosticCode is null &&
            Volatile.Read(ref calls) == 5, "CLOSE_DRAIN");
        window.ViewModel.PropertyChanged -= ObservePreview;
        Console.WriteLine("VIEWER_CLOSE_DRAIN_PASS producers=5 outstanding=0 late_previews=0");
    }

    private Task BeginHeld(ViewerWindow window, bool releaseOnCancel = false)
    {
        var hold = new Hold(releaseOnCancel);
        currentHold = hold;
        Require(Interlocked.Exchange(ref nextHold, hold) is null, "HOLD_ALREADY_ARMED");
        return window.LoadStepAsync(prism);
    }

    private bool Entered() => currentHold is { } hold && Volatile.Read(ref hold.Entered) == 1;

    private void ObservePreview(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewerViewModel.State) &&
            sender is ViewerViewModel { State: ViewerState.PreviewVisible })
            previewTransitions++;
    }

    private static bool Finished(Task? task)
    {
        if (task is not { IsCompleted: true }) return false;
        task.GetAwaiter().GetResult();
        return true;
    }

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new InvalidOperationException("VIEWER_LIFECYCLE_" + code);
    }
}
