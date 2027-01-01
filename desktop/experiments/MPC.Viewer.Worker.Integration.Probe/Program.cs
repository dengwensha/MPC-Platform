using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Windows.Media;
using B6P3.Library;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Preview;
using MPC.Viewer;
using MPC.Viewer.Presentation;
using Point3D = System.Windows.Media.Media3D.Point3D;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace MPC.Viewer.Worker.Integration.Probe;

// Separate Windows integration probe. Normal Viewer dispatch is unchanged.
internal static class IntegrationProgram
{
    [STAThread]
    private static int Main(string[] args)
    {
        if(args.Length==1&&OperatingSystem.IsWindows()&&Environment.Is64BitProcess&&
            (args[0] is "--v1-regional-publication-ci" or "--v1-regional-plane-manual" or "--v1-regional-plane-manual-ci"))
            return RegionalPublicationSmoke.Run(args[0]!="--v1-regional-publication-ci",args[0]=="--v1-regional-plane-manual-ci");
        if(args.Length==1&&args[0]=="--v1-depth-binding-ci"&&OperatingSystem.IsWindows()&&Environment.Is64BitProcess)
            return CameraDepthBindingSmoke.Run();
        if (args.Length is not (3 or 4 or 5) || !OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            return 2;
        string label = args.Length >= 4 ? args[3] : "legacy";
        if (label is not ("legacy" or "oblique-absent" or "oblique-explicit" or "oblique-below" or "cone-45-z" or "cone-45-oblique" or "cone-5-z" or "cone-5-oblique"))
            return 2;
        if (args.Length >= 4 && label == "legacy") return 2;
        bool physical = args.Length == 5 && (args[4] is "--physical" or "--physical-ci");
        bool autoClosePhysical = physical && args[4] == "--physical-ci";
        bool overhead = args.Length == 5 && args[4] == "--pb01-overhead-ci";
        bool projectionAB = args.Length == 5 && args[4] == "--step-projection-pan-ab-ci";
        if (projectionAB && label is not ("oblique-absent" or "cone-45-oblique")) return 2;
        bool regionalManual = args.Length == 5 && (args[4] is "--v1-regional-manual" or "--v1-regional-manual-ci");
        bool regionalHold = regionalManual && args[4]=="--v1-regional-manual";
        bool regional = regionalManual || (args.Length == 5 && args[4] == "--v1-regional-worker-ci");
        if (regional && label is not ("oblique-absent" or "cone-45-oblique")) return 2;
        if (overhead && label != "cone-5-oblique") return 2;
        if (physical && (label is "legacy" or "oblique-explicit" or "oblique-below")) return 2;
        string? faultExecutable = args.Length == 5 && !physical && !overhead && !regional && !projectionAB ? args[4] : null;
        if (faultExecutable is not null && label != "oblique-absent") return 2;
        if (faultExecutable is not null)
        {
            Require(!HasGeometryFaultType(args[0]) && HasGeometryFaultType(faultExecutable), "GEOMETRY_FAULT_BUILD_ISOLATION");
            Console.WriteLine("VIEWER_V2_GEOMETRY_FAULT_ISOLATION_PASS normal_type=0 test_type=1");
        }
        bool cone = label.StartsWith("cone-", StringComparison.Ordinal);
        bool smallCone = label.StartsWith("cone-5-", StringComparison.Ordinal);
        var profile = cone
            ? new ParametricMeshProfile(0.1, smallCone ? 0.005 : 0.025,
                label.EndsWith("-oblique", StringComparison.Ordinal) ? (smallCone ? 8 : 10) * Math.PI / 180 : null)
            : new ParametricMeshProfile(label == "oblique-below" ? 60 : 2, 0.01,
                label == "oblique-explicit" ? Math.PI / 360 : null);
        int expectedTriangles = label switch
        {
            "cone-45-z" => 36, "cone-45-oblique" => 76, "cone-5-z" => 24, "cone-5-oblique" => 96,
            "oblique-explicit" => 1448, _ => 632
        };
        if (projectionAB)
        {
            var qualification = new WorkerPublicationSmoke(args[0], args[1], args[2], label, profile, expectedTriangles, null);
            try { return qualification.RunStepProjectionAB(); }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
        var app = new global::System.Windows.Application();
        using var effects = new DefaultEffectsManager();
        using var viewport = new Viewport3DX
        {
            EffectsManager = effects,
            Camera = new PerspectiveCamera
            {
                Position = new Point3D(4, 3, 5), LookDirection = new Vector3D(-4, -3, -5),
                UpDirection = new Vector3D(0, 0, 1), FieldOfView = 45
            },
            ModelUpDirection = new Vector3D(0, 0, 1),
            BackgroundColor = Colors.WhiteSmoke,
            EnableSwapChainRendering = false,
            ShowViewCube = false, ShowCoordinateSystem = false, ShowTriangleCountInfo = true
        };
        var probe = new WorkerPublicationSmoke(args[0], args[1], args[2], label, profile, expectedTriangles, faultExecutable);
        var window = ViewerWindow.WithWorkerReader(viewport, probe.Read, probe.MarkAdmission, probe.MarkPublication,
            probeCameraDepth: regional, probeRegionalFrame: regional);
        bool completed = false, closed = false, failed = false;
        window.Closed += (_, _) => closed = true;
        viewport.RenderExceptionOccurred += (_, e) =>
        {
            if (e.Exception is OutOfMemoryException or StackOverflowException) return;
            e.Handled = true;
            _ = window.Dispatcher.BeginInvoke(new Action(() =>
            {
                failed = true;
                window.StopForRenderFailure();
                Console.Error.WriteLine("VIEWER_V2_RENDER_FAILED");
                if (!window.IsClosing) window.Close();
            }));
        };
        window.Loaded += async (_, _) =>
        {
            try
            {
                await WaitUntil(() => viewport.RenderHost?.Device is not null &&
                    viewport.RenderHost?.RenderStatistics?.NumTriangles == 0);
                window.ViewModel.UpdateState(ViewerState.Ready);
                Console.WriteLine($"VIEWER_V2_ENV driver={effects.DriverType} runtime={Environment.Version} process64={Environment.Is64BitProcess} logical_processors={Environment.ProcessorCount}");
                if (regional)
                {
                    await probe.RunRegionalPublication(window, viewport, regionalManual);
                    if (regionalHold) ObservePhysicalPan(viewport);
                }
                else if (overhead)
                    await probe.RunDiagnosticOverhead(window, viewport);
                else if (physical)
                {
                    await probe.RunPhysical(window, () => viewport.RenderHost?.RenderStatistics?.NumTriangles);
                    if (autoClosePhysical)
                    {
                        if (cone) await probe.VerifyCameraIsolation(window, viewport);
                        else await VerifyCameraForces(viewport);
                    }
                    else
                        ObservePhysicalPan(viewport);
                }
                else
                    await probe.Run(window, () => viewport.RenderHost?.RenderStatistics?.NumTriangles, () => closed);
                completed = true;
            }
            catch (Exception error)
            {
                failed = true;
                Console.Error.WriteLine(error);
            }
            finally
            {
                if (((!physical && !regionalHold) || autoClosePhysical || failed) && !window.IsClosing) window.Close();
            }
        };
        app.Run(window);
        if (!completed || failed || !closed) return 1;
        if (regional)
        {
            probe.VerifyRegionalClosed(window, regionalManual);
            return 0;
        }
        if (overhead)
        {
            probe.VerifyOverheadClosed(window);
            return 0;
        }
        if (physical)
        {
            probe.VerifyPhysicalClosed(window);
            if (autoClosePhysical && label == "cone-45-z") VerifyResourceBoundaries(profile);
            return 0;
        }
        probe.VerifyClosed(window);
        Console.WriteLine($"VIEWER_V2_WORKER_INTEGRATION_PASS producers={(faultExecutable is null && !cone ? 6 : 7)} stale=2 rejected={(faultExecutable is null && !cone ? 2 : 3)} visible=1 close_drain=1");
        return 0;
    }

    // Exercise the actual loaded Helix viewport. This covers camera-force
    // separation and winding-neutral translation, not native mouse routing.
    internal static async Task VerifyCameraForces(Viewport3DX viewport, Action? checkpoint = null)
    {
        Require(!viewport.IsInertiaEnabled && !viewport.InfiniteSpin, "CAMERA_INERTIA_POLICY");
        var camera = viewport.Camera as PerspectiveCamera
            ?? throw new InvalidOperationException("VIEWER_CAMERA_TYPE");
        var initial = camera.LookDirection;
        viewport.AddRotateForce(20, 12);
        await WaitUntil(() => OrientationChanged(camera.LookDirection, initial));
        checkpoint?.Invoke();
        var beforePosition = camera.Position;
        var beforeLook = camera.LookDirection;
        var beforeUp = camera.UpDirection;
        viewport.AddPanForce(20, -15);
        await WaitUntil(() => (camera.Position - beforePosition).Length > 1e-6);
        // Sample over multiple dispatcher/render updates after rotation then pan.
        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(50);
            Require(!OrientationChanged(camera.LookDirection, beforeLook) &&
                !OrientationChanged(camera.UpDirection, beforeUp), "CAMERA_PAN_ORIENTATION");
        }
        checkpoint?.Invoke();
        var distance = camera.LookDirection.Length;
        viewport.AddZoomForce(0.2);
        await WaitUntil(() => Math.Abs(camera.LookDirection.Length - distance) > 1e-6);
        checkpoint?.Invoke();
        if (checkpoint is not null)
        {
            await Task.Delay(300);
            checkpoint();
        }
        Console.WriteLine("VIEWER_PV03_CAMERA_FORCE_PASS inertia=0 infinite_spin=0 orbit=1 pan_translation=1 pan_orientation_unchanged=1 zoom=1 samples=6");
    }

    private static bool OrientationChanged(Vector3D current, Vector3D baseline)
        => (current - baseline).Length > 1e-6 * Math.Max(1, baseline.Length);

    // Owner-only diagnostic, no gesture interception. Capture pre-gesture
    // orientation and report the released state after WPF input routing.
    internal static void ObservePhysicalPan(Viewport3DX viewport)
    {
        if (viewport.Camera is not PerspectiveCamera camera) return;
        (Point3D Position, Vector3D Look, Vector3D Up)? start = null;
        viewport.AddHandler(System.Windows.Input.Mouse.PreviewMouseDownEvent,
            new System.Windows.Input.MouseButtonEventHandler((_, e) =>
            {
                if (e.ChangedButton == System.Windows.Input.MouseButton.Right &&
                    System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift)
                    start = (camera.Position, camera.LookDirection, camera.UpDirection);
                else start = null;
            }), true);
        viewport.AddHandler(System.Windows.Input.Mouse.PreviewMouseUpEvent,
            new System.Windows.Input.MouseButtonEventHandler((_, e) =>
            {
                if (e.ChangedButton != System.Windows.Input.MouseButton.Right || start is not { } before) return;
                start = null;
                _ = viewport.Dispatcher.BeginInvoke(new Action(() =>
                {
                    double translation = (camera.Position - before.Position).Length;
                    double look = (camera.LookDirection - before.Look).Length;
                    double up = (camera.UpDirection - before.Up).Length;
                    bool moved = translation > 1e-6;
                    bool stable = !OrientationChanged(camera.LookDirection, before.Look) &&
                        !OrientationChanged(camera.UpDirection, before.Up);
                    Console.WriteLine(FormattableString.Invariant($"VIEWER_PV03_PAN_OBSERVED translation={translation:R} look_delta={look:R} up_delta={up:R} moved={(moved ? 1 : 0)} stable={(stable ? 1 : 0)}"));
                }), System.Windows.Threading.DispatcherPriority.Background);
            }), true);
        ObserveNativePanTrace(viewport, camera);
    }

    // Manual-evidence only: endpoint equality cannot exclude a transient jump.
    // Capture WPF input, camera notifications and composition samples on one
    // monotonic clock. Composition is not a GPU-present timestamp. Do not
    // intercept input, alter camera parameters or write logs during a drag.
    private readonly record struct PanTraceSample(int Gesture, string Phase, long Ticks,
        System.Windows.Point Cursor, Point3D Eye, Vector3D Look, Vector3D Up,
        double Near, double Far, double Fov, double Width, double Height,
        bool Shift, bool Right);

    private static void ObserveNativePanTrace(Viewport3DX viewport, PerspectiveCamera camera)
    {
        var owner = System.Windows.Window.GetWindow(viewport);
        if (owner is null)
        {
            Console.WriteLine("CP01_NATIVE_PAN_TRACE_UNAVAILABLE reason=NO_WINDOW");
            return;
        }

        const int capacity = 16384;
        var samples = new List<PanTraceSample>(capacity);
        long origin = Stopwatch.GetTimestamp();
        int gesture = 0, released = 0, interrupted = 0, dropped = 0;
        bool active = false, ending = false;
        System.Windows.Point cursor = default;

        void Sample(string phase)
        {
            if (!active) return;
            if (samples.Count == capacity)
            {
                dropped++;
                return;
            }
            samples.Add(new PanTraceSample(gesture, phase, Stopwatch.GetTimestamp() - origin,
                cursor, camera.Position, camera.LookDirection, camera.UpDirection,
                camera.NearPlaneDistance, camera.FarPlaneDistance, camera.FieldOfView,
                viewport.ActualWidth, viewport.ActualHeight,
                (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0,
                System.Windows.Input.Mouse.RightButton == System.Windows.Input.MouseButtonState.Pressed));
        }

        void CameraChanged(object? sender, EventArgs e) => Sample("camera");
        void CompositionFrame(object? sender, EventArgs e) => Sample("composition");

        void Finish(bool normalRelease)
        {
            if (!active) return;
            Sample(normalRelease ? "after_release" : "interrupted");
            active = false;
            ending = false;
            camera.Changed -= CameraChanged;
            CompositionTarget.Rendering -= CompositionFrame;
            if (normalRelease) released++;
            else interrupted++;
        }

        void Down(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ChangedButton != System.Windows.Input.MouseButton.Right) return;
            if (active) Finish(ending);
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Shift) return;
            gesture++;
            cursor = e.GetPosition(viewport);
            active = true;
            Sample("down");
            camera.Changed += CameraChanged;
            CompositionTarget.Rendering += CompositionFrame;
        }

        void Move(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!active) return;
            cursor = e.GetPosition(viewport);
            Sample("move");
        }

        void LostCapture(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (active) Sample("lost_capture");
        }

        void Up(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!active || ending || e.ChangedButton != System.Windows.Input.MouseButton.Right) return;
            cursor = e.GetPosition(viewport);
            Sample("up");
            ending = true;
            int current = gesture;
            _ = viewport.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (active && ending && current == gesture) Finish(true);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        var down = new System.Windows.Input.MouseButtonEventHandler(Down);
        var move = new System.Windows.Input.MouseEventHandler(Move);
        var up = new System.Windows.Input.MouseButtonEventHandler(Up);
        var lost = new System.Windows.Input.MouseEventHandler(LostCapture);
        viewport.AddHandler(System.Windows.Input.Mouse.PreviewMouseDownEvent, down, true);
        viewport.AddHandler(System.Windows.Input.Mouse.PreviewMouseMoveEvent, move, true);
        viewport.AddHandler(System.Windows.Input.Mouse.PreviewMouseUpEvent, up, true);
        viewport.AddHandler(System.Windows.Input.Mouse.LostMouseCaptureEvent, lost, true);
        owner.Closed += (_, _) =>
        {
            Finish(ending);
            viewport.RemoveHandler(System.Windows.Input.Mouse.PreviewMouseDownEvent, down);
            viewport.RemoveHandler(System.Windows.Input.Mouse.PreviewMouseMoveEvent, move);
            viewport.RemoveHandler(System.Windows.Input.Mouse.PreviewMouseUpEvent, up);
            viewport.RemoveHandler(System.Windows.Input.Mouse.LostMouseCaptureEvent, lost);
            foreach (var s in samples)
                Console.WriteLine(FormattableString.Invariant($"CP01_NATIVE_PAN_SAMPLE gesture={s.Gesture} phase={s.Phase} ticks={s.Ticks} cursor_x={s.Cursor.X:R} cursor_y={s.Cursor.Y:R} eye_x={s.Eye.X:R} eye_y={s.Eye.Y:R} eye_z={s.Eye.Z:R} look_x={s.Look.X:R} look_y={s.Look.Y:R} look_z={s.Look.Z:R} up_x={s.Up.X:R} up_y={s.Up.Y:R} up_z={s.Up.Z:R} near={s.Near:R} far={s.Far:R} fov={s.Fov:R} width={s.Width:R} height={s.Height:R} shift={(s.Shift ? 1 : 0)} right={(s.Right ? 1 : 0)}"));
            Console.WriteLine($"CP01_NATIVE_PAN_TRACE gestures={gesture} released={released} interrupted={interrupted} samples={samples.Count} dropped={dropped} capacity={capacity} frequency={Stopwatch.Frequency} scope=WPF_INPUT_CAMERA_COMPOSITION owner_visual_review=REQUIRED");
        };
    }

    // Bounded synthetic contract checks, after the resource samples, never
    // a geometric or rendered model and never an attempted OS OOM.
    private static void VerifyResourceBoundaries(ParametricMeshProfile profile)
    {
        WorkerMemoryPolicy.VerifyBoundaries();
        int sourceCap = MeshResultEnvelope.MaxSourceBytes, payloadCap = BoundedMeshPayload.MaxBytes;
        Require(sourceCap == 1048576 && payloadCap == 16777728 &&
            MeshSnapshot.MaxPositions == 4096 && MeshSnapshot.MaxTriangles == 8192 &&
            MeshSnapshot.DensePrototypeMaxPositions == 65536 && MeshSnapshot.DensePrototypeMaxTriangles == 131072 &&
            WorkerMemoryPolicy.ResidentLimitBytes == 536870912 && WorkerMemoryPolicy.JobCommitLimitBytes == 536870912,
            "PB01_LIMIT_DRIFT");
        static void RejectArgument(Action action, string code)
        {
            try { action(); }
            catch (ArgumentException e) when (e.Message.StartsWith(code, StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException("PB01_BOUNDARY_EXPECTED_" + code);
        }
        static void RejectData(Action action, string code)
        {
            try { action(); }
            catch (InvalidDataException e) when (e.Message == code) { return; }
            throw new InvalidOperationException("PB01_BOUNDARY_EXPECTED_" + code);
        }
        byte[] source = new byte[sourceCap + 1];
        var request = ExpectedParametricMeshRequest.CreateCone(Guid.NewGuid(), source.AsSpan(0, sourceCap), payloadCap, profile);
        var read = ParametricMeshEnvelopes.ReadRequest(new MemoryStream(ParametricMeshEnvelopes.EncodeRequest(request)),
            new MemoryStream(source, 0, sourceCap, false), request);
        Require(read.SourceBytes.Length == sourceCap, "PB01_SOURCE_CAP");
        RejectArgument(() => ExpectedParametricMeshRequest.CreateCone(Guid.NewGuid(), source, payloadCap, profile), "V2_EXPECTED_SOURCE_SIZE");
        RejectArgument(() => ExpectedParametricMeshRequest.CreateCone(Guid.NewGuid(), source.AsSpan(0, 1), payloadCap + 1, profile), "V2_EXPECTED_LIMIT");
        // Exact cap is a real opaque envelope; this is not decoded/published.
        byte[] payload = new byte[payloadCap + 1];
        byte[] header = ParametricMeshEnvelopes.EncodeSuccess(request, payload.AsSpan(0, payloadCap));
        var packet = ParametricMeshEnvelopes.ReadResult(new MemoryStream(header),
            new MemoryStream(payload, 0, payloadCap, false), request, 0, true, true, false);
        Require(packet.Bytes.Length == payloadCap, "PB01_PAYLOAD_CAP");
        RejectData(() => ParametricMeshEnvelopes.EncodeSuccess(request, payload), "V2_RESULT_LENGTH");
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(64, 4), payloadCap + 1);
        RejectData(() => ParametricMeshEnvelopes.ReadResult(new MemoryStream(header), Stream.Null,
            request, 0, true, true, false), "V2_RESULT_LENGTH");
        foreach (bool dense in new[] { false, true })
        {
            int pc = dense ? MeshSnapshot.DensePrototypeMaxPositions : MeshSnapshot.MaxPositions;
            int tc = dense ? MeshSnapshot.DensePrototypeMaxTriangles : MeshSnapshot.MaxTriangles;
            var points = new MeshPoint[pc + 1];
            points[1] = new(1, 0, 0); points[2] = new(0, 1, 0);
            int[] indices = new int[(tc + 1) * 3];
            for (int i = 0; i < indices.Length; i++) indices[i] = i % 3;
            MeshSnapshot Make(int p, int t) => dense
                ? MeshSnapshot.CreateDensePrototype(Guid.NewGuid(), MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp,
                    points.AsSpan(0, p), indices.AsSpan(0, t * 3), default, default)
                : new MeshSnapshot(Guid.NewGuid(), MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp,
                    points.AsSpan(0, p), indices.AsSpan(0, t * 3));
            Require(Make(pc, 1).Positions.Count == pc && Make(3, tc).TriangleCount == tc, "PB01_MESH_CAP");
            RejectArgument(() => Make(pc + 1, 1), "MESH_POSITION_COUNT");
            RejectArgument(() => Make(3, tc + 1), "MESH_INDEX_COUNT");
        }
        Console.WriteLine("PB01_V05_BOUNDARY_PASS source_cap=1048576 payload_cap=16777728 normal_positions=4096 normal_triangles=8192 dense_positions=65536 dense_triangles=131072 worker_resident_cap=536870912 worker_job_commit_cap=536870912 source_cases=2 payload_cases=4 mesh_cases=8 memory_cases=9 scope=CONTRACT_ONLY");
    }

    private static bool HasGeometryFaultType(string executable)
    {
        using var file = File.OpenRead(Path.ChangeExtension(executable, ".dll"));
        using var pe = new PEReader(file);
        var md = pe.GetMetadataReader();
        return md.TypeDefinitions.Any(h => md.GetString(md.GetTypeDefinition(h).Name) == "WorkerGeometryFaultProbe");
    }

    internal static async Task WaitUntil(Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!condition()) await Task.Delay(50, deadline.Token);
    }

    internal static void Require(bool condition, string code)
    {
        if (!condition) throw new InvalidOperationException("VIEWER_V2_" + code);
    }
}

internal sealed class WorkerPublicationSmoke(string executable, string cylinder, string rejectedSource,
    string label, ParametricMeshProfile profile, int expectedTriangles, string? faultExecutable)
{
    private sealed class Hold
    {
        internal readonly TaskCompletionSource<bool> Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<bool> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationToken Token;
    }

    private Hold? nextHold;
    private int calls, concurrent, previews, corruptNext, geometryFaultNext, closeNext, cleanupCount;
    private int uiThread, closePid;
    private int workerStarts, parentAudits, admissionAttempts, publicationCount;
    private bool stageDiagnostics = true;
    private bool regionalQualification;
    private ViewerLoadResult? regionalRead;
    private long StageStart() => stageDiagnostics ? Stopwatch.GetTimestamp() : 0;
    private long StageElapsed(long start) => stageDiagnostics ? Stopwatch.GetTimestamp() - start : 0;
    internal void MarkAdmission() => Interlocked.Increment(ref admissionAttempts);
    internal void MarkPublication() => Interlocked.Increment(ref publicationCount);
    private readonly TaskCompletionSource<bool> rootContained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WorkerObservation? closeObservation;
    private Task? pendingClose;
    private string? lastAuditedContent;
    private string? lastConeBinding;
    private string? physicalSource;
    private bool Cone => label.StartsWith("cone-", StringComparison.Ordinal);
    private string UnsupportedCode => Cone ? "MESH_UNSUPPORTED_CONICAL_SOLID" : "MESH_UNSUPPORTED_CYLINDER_SOLID";

    internal ViewerLoadResult Read(string path, CancellationToken token)
    {
        IntegrationProgram.Require(Environment.CurrentManagedThreadId != uiThread, "DISPATCHER");
        IntegrationProgram.Require(Interlocked.Increment(ref concurrent) == 1, "OVERLAP");
        try
        {
            Interlocked.Increment(ref calls);
            var hold = Interlocked.Exchange(ref nextHold, null);
            bool corrupt = Interlocked.Exchange(ref corruptNext, 0) == 1;
            bool closing = Interlocked.Exchange(ref closeNext, 0) == 1;
            bool geometryFault = Interlocked.Exchange(ref geometryFaultNext, 0) == 1;
            var result = RunWorker(path, token, corrupt, closing, geometryFault);
            if (regionalQualification) regionalRead = result;
            if (hold is not null)
            {
                IntegrationProgram.Require(result.Mesh is not null, "HELD_RESULT");
                hold.Token = token;
                hold.Entered.SetResult(true);
                IntegrationProgram.Require(hold.Release.Task.Wait(TimeSpan.FromSeconds(20)), "HOLD_TIMEOUT");
                // Deliberately return the valid real result even after cancellation.
            }
            return result;
        }
        finally { Interlocked.Decrement(ref concurrent); }
    }

    private ViewerLoadResult RunWorker(string path, CancellationToken token, bool corrupt, bool closing, bool geometryFault)
    {
        token.ThrowIfCancellationRequested();
        long captureStart = StageStart();
        byte[] source;
        using (var input = File.OpenRead(path))
        {
            IntegrationProgram.Require(input.Length is > 0 and <= MeshResultEnvelope.MaxSourceBytes, "SOURCE_SIZE");
            source = new byte[checked((int)input.Length)];
            input.ReadExactly(source);
            IntegrationProgram.Require(input.ReadByte() == -1, "SOURCE_TRAILING");
        }
        long captureTicks = StageElapsed(captureStart);
        long stagingStart = StageStart();
        string dir = Directory.CreateTempSubdirectory("mpc-viewer-v2-").FullName;
        bool cleanup = true;
        try
        {
            // Caller-owned fixture profile; no implicit angular tolerance.
            var expected = Cone
                ? ParametricWorkerStaging.StageCone(dir, source, Guid.NewGuid(), BoundedMeshPayload.MaxBytes, profile)
                : ParametricWorkerStaging.Stage(dir, source, Guid.NewGuid(), BoundedMeshPayload.MaxBytes, profile);
            IntegrationProgram.Require(!dir.Contains('"') && !dir.EndsWith('\\'), "STAGING_ARGUMENT");
            long stagingTicks = StageElapsed(stagingStart);
            cleanup = false;
            long workerStart = StageStart();
            Interlocked.Increment(ref workerStarts);
            var observed = WorkerLifecycle.Run(global::Program.AdmissionKey,
                geometryFault && !Cone ? faultExecutable ?? throw new InvalidOperationException("FAULT_WORKER_REQUIRED") : executable,
                "\"" + dir + "\" " + (Cone ? ParametricWorkerStaging.ConeMode : geometryFault ? "--probe-parametric-wrong-radius" : ParametricWorkerStaging.Mode),
                TimeSpan.FromSeconds(30), token, captureResources: true,
                beforeResumeForProbe: closing ? id =>
                {
                    // Qualified lease already contains a live suspended root.
                    closePid = id;
                    rootContained.SetResult(true);
                    IntegrationProgram.Require(token.WaitHandle.WaitOne(TimeSpan.FromSeconds(20)), "CLOSE_CANCEL_TIMEOUT");
                } : null);
            long workerTicks = StageElapsed(workerStart);
            cleanup = true;
            using (var readmission = Lease.TryAcquire(global::Program.AdmissionKey, out string decision))
                IntegrationProgram.Require(readmission is not null && decision == "ADMITTED" &&
                    readmission.ActiveProcesses == 0, "READMISSION");
            if (closing)
            {
                closeObservation = observed;
                IntegrationProgram.Require(observed.Outcome == WorkerOutcome.Cancelled &&
                    observed.Pid == closePid && observed.ExitCode is null && observed.ActiveBeforeStop >= 1, "CLOSE_TERMINAL");
            }
            token.ThrowIfCancellationRequested();
            IntegrationProgram.Require(observed.Outcome == WorkerOutcome.Completed &&
                observed.Pid.HasValue && observed.Pid.Value != Environment.ProcessId && observed.ExitCode.HasValue, "TERMINAL");
            WorkerMemoryPolicy.RequireAccepted(observed.Resources);
            string header = Path.Combine(dir, ParametricWorkerStaging.ResultName);
            string payload = Path.Combine(dir, ParametricWorkerStaging.PayloadName);
            string diagnostic = Path.Combine(dir, ParametricFailureEnvelope.FileName);
            if (observed.ExitCode != 0)
            {
                using var d = File.OpenRead(diagnostic);
                var code = ParametricFailureEnvelope.Read(d, expected, observed.ExitCode.GetValueOrDefault(),
                    true, true, token.IsCancellationRequested, File.Exists(header), File.Exists(payload));
                IntegrationProgram.Require(code == ParametricDiagnosticCode.UnsupportedGeometry, "DIAGNOSTIC");
                return new(null, null, UnsupportedCode);
            }
            IntegrationProgram.Require(!File.Exists(diagnostic), "SUCCESS_CONFLICT");
            if (corrupt)
            {
                using var file = new FileStream(payload, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                int first = file.ReadByte();
                IntegrationProgram.Require(first >= 0, "CORRUPT_INPUT");
                file.Position = 0; file.WriteByte((byte)(first ^ 1));
            }
            long referenceStart = StageStart();
            var reference = StepCanonicalGeometryPreviewService.ImportCaptured(source).Geometry
                ?? throw new InvalidOperationException("VIEWER_V2_REFERENCE");
            IntegrationProgram.Require(reference.Fingerprint == expected.SourceSha256, "REFERENCE_HASH");
            long referenceTicks = StageElapsed(referenceStart);
            long envelopeStart = StageStart();
            using var h = File.OpenRead(header);
            using var p = File.OpenRead(payload);
            VerifiedParametricOpaquePayload opaque;
            try { opaque = ParametricMeshEnvelopes.ReadResult(h, p, expected, 0, true, true, token.IsCancellationRequested); }
            catch (InvalidDataException e) when (corrupt && e.Message == "V2_PAYLOAD_HASH")
            {
                return new(null, null, "VIEWER_WORKER_PAYLOAD_INVALID");
            }
            long envelopeTicks = StageElapsed(envelopeStart);
            IntegrationProgram.Require(!corrupt, "CORRUPTION_NOT_REJECTED");
            if (Cone)
                return AuditCone(source, expected, opaque, geometryFault, token, observed.Pid.GetValueOrDefault(),
                    (captureTicks, stagingTicks, workerTicks, referenceTicks, envelopeTicks),
                    observed.Resources ?? throw new InvalidOperationException("PB01_WORKER_RESOURCES"));
            var decoded = ParametricCylinderPayload.Decode(opaque, expected, reference.Root, reference.SourceFaces.Keys.ToArray());
            var cylinderSurface = reference.SourceFaces.Values.Select(f => f.Surface).OfType<Cylinder3D>().First();
            var plan = new ParametricGeometryTolerance(profile).PlanCircularSection(cylinderSurface.Radius);
            IntegrationProgram.Require(decoded.Declaration.MaximumChordalDeviationMillimetres == plan.LocalChordBudgetMillimetres, "CHORD_PLAN");
            bool oblique = label != "legacy";
            IntegrationProgram.Require(!oblique || ReviewedCylinderReferences.Find(reference.Fingerprint)?.Producer == "oriented",
                "OBLIQUE_REFERENCE");
            if (geometryFault)
            {
                // Exit zero, exact envelope, content digest, face map, declared
                // profile and independent inspection must pass before audit.
                IntegrationProgram.Require(observed.ExitCode == 0 && oblique &&
                    decoded.Mesh.TriangleCount == expectedTriangles &&
                    lastAuditedContent is not null && decoded.MeshContentSha256 != lastAuditedContent,
                    "GEOMETRY_FAULT_CONTROL");
                ParametricCylinderPayload.VerifyInspection(reference, decoded.Faces, profile, decoded.Inspection);
                Interlocked.Increment(ref parentAudits);
                try { _ = ParametricCylinderPayloadAssertions.Audit(decoded, reference); }
                catch (InvalidDataException error) when (error.Message == "OBLIQUE_AUDIT_RADIAL")
                {
                    string payloadHash = Convert.ToHexString(SHA256.HashData(opaque.Bytes));
                    Console.WriteLine($"VIEWER_V2_GEOMETRY_AUDIT_REJECT_PASS source_sha256={expected.SourceSha256} profile_sha256={profile.ProfileSha256} payload_sha256={payloadHash} content_sha256={decoded.MeshContentSha256} worker_exit=0 transport_valid=1 inspection_valid=1 code=OBLIQUE_AUDIT_RADIAL");
                    return new(null, null, "VIEWER_WORKER_GEOMETRY_INVALID");
                }
                throw new InvalidOperationException("VIEWER_V2_GEOMETRY_FAULT_NOT_REJECTED");
            }
            Interlocked.Increment(ref parentAudits);
            _ = ParametricCylinderPayloadAssertions.Audit(decoded, reference, reportTrim: oblique);
            IntegrationProgram.Require(decoded.Mesh.TriangleCount == expectedTriangles, "AUDITED_TRIANGLES");
            lastAuditedContent = decoded.MeshContentSha256;
            token.ThrowIfCancellationRequested();
            return new(decoded.Mesh, expected.SourceSha256, null, decoded.Declaration);
        }
        finally
        {
            // Retain staging if owner could not prove terminal cleanup.
            if (cleanup)
            {
                foreach (string name in new[] { ParametricWorkerStaging.HeaderName, ParametricWorkerStaging.SourceName,
                    ParametricWorkerStaging.ResultName, ParametricWorkerStaging.PayloadName, ParametricFailureEnvelope.FileName })
                    File.Delete(Path.Combine(dir, name));
                Directory.Delete(dir);
                IntegrationProgram.Require(!Directory.Exists(dir), "STAGING_LEAK");
                Interlocked.Increment(ref cleanupCount);
            }
        }
    }

    private ViewerLoadResult AuditCone(byte[] source, ExpectedParametricMeshRequest expected,
        VerifiedParametricOpaquePayload packet, bool wrongGeometry, CancellationToken token, int workerPid,
        (long Capture, long Staging, long Worker, long Reference, long Envelope) timing, WorkerResourceObservation resources)
    {
        long decodeStart = StageStart();
        var decoded = ConicalMeshPayload.Decode(packet, expected);
        long decodeTicks = StageElapsed(decodeStart);
        IntegrationProgram.Require(decoded.Mesh.TriangleCount == expectedTriangles, "CONE_TRIANGLES");
        if (wrongGeometry)
        {
            // Alter only the parent-side packet, after a real Worker exit-zero
            // result. Re-bind it and decode it again. Not a Worker fault injection.
            var raw = decoded.Mesh;
            var shifted = new MeshSnapshot(raw.Revision, raw.Unit, raw.Frame,
                raw.Positions.Select(x => new MeshPoint(x.X + 0.1, x.Y + 0.1, x.Z + 0.1)).ToArray(),
                raw.TriangleIndices.ToArray(), raw.Normals.ToArray(), raw.FaceIndices.ToArray());
            byte[] payload = ConicalMeshPayload.Encode(expected, shifted);
            var altered = ParametricMeshEnvelopes.ReadResult(
                new MemoryStream(ParametricMeshEnvelopes.EncodeSuccess(expected, payload)),
                new MemoryStream(payload), expected, 0, true, true, false);
            var bad = ConicalMeshPayload.Decode(altered, expected);
            IntegrationProgram.Require(lastAuditedContent is not null && bad.ContentSha256 != lastAuditedContent, "CONE_MUTATION");
            Interlocked.Increment(ref parentAudits);
            try { _ = IndependentConicalReferenceAudit.Verify(expected.SourceSha256, source, bad.Mesh,
                bad.SourceByOrdinal, profile, bad.ContentSha256); }
            catch (InvalidDataException error) when (error.Message.StartsWith("CONE_AUDIT_", StringComparison.Ordinal))
            {
                Console.WriteLine($"VIEWER_CONE_AUDIT_REJECT_PASS case={label} transport_valid=1 mutated_parent_packet=1 code={error.Message}");
                return new(null, null, "VIEWER_WORKER_GEOMETRY_INVALID");
            }
            throw new InvalidOperationException("VIEWER_CONE_GEOMETRY_NOT_REJECTED");
        }
        long auditStart = StageStart();
        Interlocked.Increment(ref parentAudits);
        var audit = IndependentConicalReferenceAudit.Verify(expected.SourceSha256, source, decoded.Mesh,
            decoded.SourceByOrdinal, profile, decoded.ContentSha256);
        long auditTicks = StageElapsed(auditStart);
        lastAuditedContent = audit.ContentSha256;
        lastConeBinding = audit.BindingSha256;
        IntegrationProgram.Require(audit.Coverage.Length == 5, "CONE_COVERAGE");
        Console.WriteLine($"VIEWER_CONE_PARENT_AUDIT_PASS case={label} source={audit.SourceSha256} profile_sha256={audit.ProfileSha256} content_sha256={audit.ContentSha256} binding_sha256={audit.BindingSha256} relation={audit.SectionRadii.Relation} faces=5");
        token.ThrowIfCancellationRequested();
        // A successful parent read is not proof of publication: held/stale
        // reads also reach this point. Frame evidence is emitted separately.
        if (stageDiagnostics)
        {
            Console.WriteLine(FormattableString.Invariant($"PB01_V03_WORKER_STAGE_PASS case={label} source={audit.SourceSha256} profile_sha256={audit.ProfileSha256} content_sha256={audit.ContentSha256} binding_sha256={audit.BindingSha256} triangles={decoded.Mesh.TriangleCount} source_bytes={source.Length} payload_bytes={packet.Bytes.Length} worker_pid={workerPid} parent_pid={Environment.ProcessId} frequency={Stopwatch.Frequency} capture_ticks={timing.Capture} staging_ticks={timing.Staging} worker_ticks={timing.Worker} reference_ticks={timing.Reference} envelope_ticks={timing.Envelope} decode_ticks={decodeTicks} audit_ticks={auditTicks} worker_mode=FRESH_PROCESS publication=NOT_ASSERTED"));
            Console.WriteLine($"PB01_V05_WORKER_RESOURCE_PASS case={label} source={audit.SourceSha256} profile_sha256={audit.ProfileSha256} content_sha256={audit.ContentSha256} binding_sha256={audit.BindingSha256} triangles={decoded.Mesh.TriangleCount} worker_pid={workerPid} parent_pid={Environment.ProcessId} resident_peak={resources.ResidentPeakBytes} job_commit_peak={resources.JobCommitPeakBytes} process_commit_peak={resources.ProcessCommitPeakBytes} resident_limit={WorkerMemoryPolicy.ResidentLimitBytes} job_commit_limit={resources.JobCommitLimitBytes} scope=OS_TERMINAL_PEAKS");
        }
        return new(decoded.Mesh, expected.SourceSha256, null, ConicalAdmission:
            new(decoded.Mesh, audit.SourceSha256, profile, audit.ContentSha256, audit.BindingSha256));
    }

    // Same real Worker reader, audit and publication gate; leave the window
    // open for owner orbit/pan/zoom and screenshots. CI exercises initial frame
    // and automatic close through the identical path, not physical hardware.
    // CP01 S05G: real allowlisted STEP, isolated Worker, parent audit, and
    // the opt-in local-frame publication path. No product dispatch change.
    // One real Worker read, the existing independent audit, then an isolated
    // viewport. No Viewer publication count is implied by this diagnostic.
    internal int RunStepProjectionAB()
    {
        uiThread=Environment.CurrentManagedThreadId;
        string hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(cylinder)));
        var read=Task.Run(()=>Read(cylinder,CancellationToken.None)).GetAwaiter().GetResult();
        var mesh=read.Mesh??throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_READ");
        string content=lastAuditedContent??throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_CONTENT");
        string binding=lastConeBinding??"n/a";
        int checkpoints=0;
        void Check()
        {
            IntegrationProgram.Require(read.SourceFingerprint==hash && mesh.TriangleCount==expectedTriangles &&
                (!Cone || binding!="n/a") && lastAuditedContent==content && (lastConeBinding??"n/a")==binding &&
                calls==1 && workerStarts==1 && parentAudits==1 && cleanupCount==1 &&
                admissionAttempts==0 && publicationCount==0 && Volatile.Read(ref concurrent)==0,"STEP_PROJECTION_IDENTITY");
            checkpoints++;
        }
        Check();
        int result=StepProjectionPanQualification.Run(read,label,Check);
        if(result!=0) return result;
        IntegrationProgram.Require(checkpoints==8,"STEP_PROJECTION_CHECKPOINTS");
        var rejected=Task.Run(()=>Read(rejectedSource,CancellationToken.None)).GetAwaiter().GetResult();
        IntegrationProgram.Require(rejected.Mesh is null && rejected.DiagnosticCode==UnsupportedCode &&
            calls==2 && workerStarts==2 && parentAudits==1 && cleanupCount==2 &&
            admissionAttempts==0 && publicationCount==0 && Volatile.Read(ref concurrent)==0,"STEP_PROJECTION_REJECT");
        Console.WriteLine($"CP01_STEP_PROJECTION_AB_PASS case={label} source={hash} profile_sha256={profile.ProfileSha256} content_sha256={content} binding_sha256={binding} triangles={expectedTriangles} frames=6 comparisons=2 hidden=1 checkpoints={checkpoints} reads=2 workers=2 audits=1 admissions=0 publications=0 cleanup=2 reject={UnsupportedCode}");
        return 0;
    }

    internal async Task RunRegionalPublication(ViewerWindow window, Viewport3DX viewport, bool manual)
    {
        uiThread = Environment.CurrentManagedThreadId;
        regionalQualification = true;
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(cylinder)));
        int frames = 0;
        viewport.OnRendered += (_, _) => Interlocked.Increment(ref frames);
        await window.LoadStepAsync(cylinder);
        var source = regionalRead?.Mesh ?? throw new InvalidOperationException("CP01_REAL_SOURCE");
        var candidate = window.PublishedRegionalCandidate ?? throw new InvalidOperationException("CP01_REAL_CANDIDATE");
        var model = viewport.Items.OfType<MeshGeometryModel3D>().Single();
        var geometry = model.Geometry as HelixToolkit.SharpDX.MeshGeometry3D ??
            throw new InvalidOperationException("CP01_REAL_GEOMETRY");
        var positions = geometry.Positions ?? throw new InvalidOperationException("CP01_REAL_POSITIONS");
        var normals = geometry.Normals ?? throw new InvalidOperationException("CP01_REAL_NORMALS");
        var indices = geometry.Indices ?? throw new InvalidOperationException("CP01_REAL_INDICES");
        var camera = viewport.Camera as PerspectiveCamera ?? throw new InvalidOperationException("CP01_REAL_CAMERA");
        IntegrationProgram.Require(ReferenceEquals(candidate.Plan.Source, source) &&
            regionalRead?.SourceFingerprint == hash && window.LastSourceFingerprint == hash &&
            candidate.Plan.Regions.Count == 1 && source.TriangleCount == expectedTriangles &&
            candidate.Plan.Regions[0].TriangleOrdinals.SequenceEqual(Enumerable.Range(0, expectedTriangles)) &&
            source.FaceIndices.Count == expectedTriangles && indices.SequenceEqual(source.TriangleIndices) &&
            positions.Count == source.Positions.Count && normals.Count == source.Normals.Count &&
            lastAuditedContent is not null && (!Cone || lastConeBinding is not null), "CP01_REAL_IDENTITY");
        var origin = candidate.Plan.Regions[0].Origin;
        double maxError = 0;
        for (int i = 0; i < positions.Count; i++)
        {
            var p = source.Positions[i];
            var local = positions[i];
            var n = source.Normals[i];
            var normal = normals[i];
            // Check actual render buffers against the original source in double,
            // never compare only to the float candidate produced by the converter.
            double error = Math.Max(Math.Abs((p.X-origin.X)-local.X),
                Math.Max(Math.Abs((p.Y-origin.Y)-local.Y), Math.Abs((p.Z-origin.Z)-local.Z)));
            IntegrationProgram.Require(double.IsFinite(error) && error <= 1e-5 &&
                normal.X == (float)n.X && normal.Y == (float)n.Y && normal.Z == (float)n.Z,
                "CP01_REAL_BUFFERS");
            maxError = Math.Max(maxError, error);
        }
        string content = lastAuditedContent ?? throw new InvalidOperationException("CP01_REAL_CONTENT");
        string binding = lastConeBinding ?? "n/a";
        async Task ObserveFrame()
        {
            int before = Volatile.Read(ref frames);
            await IntegrationProgram.WaitUntil(() =>
            {
                viewport.RenderHost?.InvalidateRender();
                return Volatile.Read(ref frames) >= before + 2 &&
                    viewport.RenderHost?.RenderStatistics?.NumTriangles == expectedTriangles && window.IsMeshRenderable;
            });
        }
        int checkpoints = 0;
        void Check()
        {
            IntegrationProgram.Require(calls == 1 && workerStarts == 1 && parentAudits == 1 &&
                admissionAttempts == 1 && publicationCount == 1 && cleanupCount == 1 &&
                window.OutstandingLoads == 0 && Volatile.Read(ref concurrent) == 0 &&
                ReferenceEquals(candidate, window.PublishedRegionalCandidate) &&
                ReferenceEquals(geometry, model.Geometry) && window.LastSourceFingerprint == hash &&
                content == lastAuditedContent && binding == (lastConeBinding ?? "n/a") &&
                window.ViewModel.State == ViewerState.PreviewVisible && window.IsMeshVisible &&
                window.IsMeshRenderable && window.LastDiagnosticCode is null, "CP01_REAL_CAMERA_IDENTITY");
            checkpoints++;
        }
        await ObserveFrame();
        var direction = camera.LookDirection;
        direction.Normalize();
        foreach (var point in positions)
        {
            double depth = Vector3D.DotProduct(new Vector3D(point.X-camera.Position.X,
                point.Y-camera.Position.Y, point.Z-camera.Position.Z), direction);
            IntegrationProgram.Require(camera.NearPlaneDistance < depth && depth < camera.FarPlaneDistance,
                "CP01_REAL_FIT_DEPTH");
        }
        Check();
        await IntegrationProgram.VerifyCameraForces(viewport, Check);
        await ObserveFrame();
        Check();
        IntegrationProgram.Require(checkpoints == 6, "CP01_REAL_CHECKPOINTS");
        Console.WriteLine(FormattableString.Invariant($"CP01_REGIONAL_WORKER_FRAME_PASS case={label} source={hash} profile_sha256={profile.ProfileSha256} content_sha256={content} binding_sha256={binding} triangles={expectedTriangles} max_component_mm={maxError:R} checkpoints={checkpoints} reads=1 workers=1 audits=1 admissions=1 publications=1"));
        if (manual)
        {
            Console.WriteLine($"CP01_REGIONAL_MANUAL_READY case={label} owner_visual_review=REQUIRED");
            return;
        }
        // A hash-unreviewed STEP must still be refused without reaching the adapter.
        await window.LoadStepAsync(rejectedSource);
        IntegrationProgram.Require(window.ViewModel.State == ViewerState.LoadFailed &&
            window.LastDiagnosticCode == UnsupportedCode && !window.IsMeshVisible &&
            window.PublishedRegionalCandidate is null && model.Geometry is null &&
            window.LastSourceFingerprint is null && regionalRead?.Mesh is null &&
            calls == 2 && workerStarts == 2 && parentAudits == 1 &&
            admissionAttempts == 1 && publicationCount == 1 && cleanupCount == 2,
            "CP01_REAL_UNREVIEWED");
        Console.WriteLine($"CP01_REGIONAL_WORKER_REJECT_PASS case={label} code={UnsupportedCode} visible=0 publications=1");
    }

    internal void VerifyRegionalClosed(ViewerWindow window, bool manual)
    {
        if (manual)
        {
            IntegrationProgram.Require(window.IsClosing && window.OutstandingLoads==0 &&
                window.PublishedRegionalCandidate is null && Volatile.Read(ref concurrent)==0 &&
                calls==1 && workerStarts==1 && parentAudits==1 && admissionAttempts==1 &&
                publicationCount==1 && cleanupCount==1, "CP01_MANUAL_CLOSE");
            Console.WriteLine($"CP01_REGIONAL_MANUAL_CLOSE_PASS case={label} reads=1 workers=1 audits=1 admissions=1 publications=1 cleanup=1 outstanding=0");
            return;
        }
        IntegrationProgram.Require(window.IsClosing && window.OutstandingLoads == 0 &&
            window.PublishedRegionalCandidate is null && Volatile.Read(ref concurrent) == 0 &&
            calls == 2 && workerStarts == 2 && parentAudits == 1 &&
            admissionAttempts == 1 && publicationCount == 1 && cleanupCount == 2, "CP01_REAL_CLOSE");
        Console.WriteLine($"CP01_REGIONAL_WORKER_PASS case={label} reads=2 workers=2 audits=1 admissions=1 publications=1 cleanup=2 outstanding=0");
    }

    internal async Task RunPhysical(ViewerWindow window, Func<int?> triangles)
    {
        uiThread = Environment.CurrentManagedThreadId;
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(cylinder)));
        physicalSource = hash;
        if (Cone) ReportParentResource("before_load");
        long loadStart = Stopwatch.GetTimestamp();
        await window.LoadStepAsync(cylinder);
        long loadTicks = Stopwatch.GetTimestamp() - loadStart;
        IntegrationProgram.Require(window.ViewModel.State == ViewerState.PreviewVisible, "PHYSICAL_PUBLICATION_" + window.LastDiagnosticCode);
        await IntegrationProgram.WaitUntil(() => triangles() == expectedTriangles && window.IsMeshRenderable);
        long observedTicks = Stopwatch.GetTimestamp() - loadStart;
        IntegrationProgram.Require(window.IsMeshVisible && window.LastSourceFingerprint == hash && lastAuditedContent is not null, "PHYSICAL_FRAME");
        if (Cone)
        {
            ReportObserved("physical_entry", hash, loadTicks, observedTicks);
            ReportParentResource("after_frame");
        }
        Console.WriteLine($"VIEWER_PV03_FRAME_PASS case={label} triangles={expectedTriangles} source={hash} profile_sha256={profile.ProfileSha256} content_sha256={lastAuditedContent} binding_sha256={lastConeBinding ?? "n/a"}");
    }

    // Same executable, same Viewer and fresh real Worker for each load.
    // Only additional PB01 stage clocks and two post-audit logs are toggled.
    // All original audits, limit checks, counters and publication remain active.
    internal async Task RunDiagnosticOverhead(ViewerWindow window, Viewport3DX viewport)
    {
        uiThread = Environment.CurrentManagedThreadId;
        string source = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(cylinder)));
        string? firstContent = null, firstBinding = null;
        int frames = 0;
        viewport.OnRendered += (_, _) => Interlocked.Increment(ref frames);
        async Task<(long Load,long Observed)> Sample(bool diagnostics)
        {
            int before = Volatile.Read(ref calls);
            stageDiagnostics = diagnostics;
            long start = Stopwatch.GetTimestamp();
            await window.LoadStepAsync(cylinder);
            long load = Stopwatch.GetTimestamp() - start;
            int afterLoad = Volatile.Read(ref frames);
            viewport.RenderHost?.InvalidateRender();
            await IntegrationProgram.WaitUntil(() => Volatile.Read(ref frames) > afterLoad &&
                viewport.RenderHost?.RenderStatistics?.NumTriangles == expectedTriangles && window.IsMeshRenderable);
            long observed = Stopwatch.GetTimestamp() - start;
            int expected = before + 1;
            IntegrationProgram.Require(window.ViewModel.State == ViewerState.PreviewVisible && window.IsMeshVisible &&
                window.LastSourceFingerprint == source && window.LastDiagnosticCode is null &&
                lastAuditedContent is not null && lastConeBinding is not null &&
                window.OutstandingLoads == 0 && Volatile.Read(ref concurrent) == 0 &&
                Volatile.Read(ref calls) == expected && Volatile.Read(ref workerStarts) == expected &&
                Volatile.Read(ref parentAudits) == expected && Volatile.Read(ref admissionAttempts) == expected &&
                Volatile.Read(ref publicationCount) == expected && Volatile.Read(ref cleanupCount) == expected,
                "PB01_OVERHEAD_MANDATORY_PATH");
            firstContent ??= lastAuditedContent;
            firstBinding ??= lastConeBinding;
            IntegrationProgram.Require(firstContent == lastAuditedContent && firstBinding == lastConeBinding &&
                load > 0 && observed >= load, "PB01_OVERHEAD_IDENTITY");
            return(load,observed);
        }
        const int warmups=2, pairs=10;
        for (int i=0;i<warmups+pairs;i++)
        {
            bool onFirst = i%2!=0;
            (long Load,long Observed) on,off;
            if(onFirst){on=await Sample(true);off=await Sample(false);}
            else{off=await Sample(false);on=await Sample(true);}
            string phase=i<warmups?"warmup":"measured";
            int pair=i<warmups?i+1:i-warmups+1;
            Console.WriteLine($"PB01_V07_OVERHEAD_PAIR_PASS case={label} phase={phase} pair={pair} order={(onFirst?"ON_OFF":"OFF_ON")} source={source} profile_sha256={profile.ProfileSha256} content_sha256={firstContent} binding_sha256={firstBinding} triangles={expectedTriangles} frequency={Stopwatch.Frequency} off_load_ticks={off.Load} on_load_ticks={on.Load} off_observed_ticks={off.Observed} on_observed_ticks={on.Observed} mandatory_audits=2 publications=2 worker_mode=FRESH_PROCESS");
        }
        stageDiagnostics = true;
    }

    internal void VerifyOverheadClosed(ViewerWindow window)
    {
        const int count=24;
        IntegrationProgram.Require(window.IsClosing && window.OutstandingLoads == 0 && Volatile.Read(ref concurrent) == 0 &&
            calls == count && workerStarts == count && parentAudits == count && admissionAttempts == count &&
            publicationCount == count && cleanupCount == count, "PB01_OVERHEAD_CLOSE");
        Console.WriteLine("PB01_V07_OVERHEAD_SCOPE_PASS warmup_pairs=2 measured_pairs=10 loads=24 mandatory_audits=24 publications=24 cleanup=24 outstanding=0 budget=NOT_SET");
    }

    private void ReportParentResource(string phase)
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        long managed = GC.GetTotalMemory(false);
        Console.WriteLine($"PB01_V05_PARENT_RESOURCE_PASS case={label} phase={phase} source={physicalSource} profile_sha256={profile.ProfileSha256} content_sha256={lastAuditedContent ?? "n/a"} binding_sha256={lastConeBinding ?? "n/a"} parent_pid={process.Id} managed={managed} private={process.PrivateMemorySize64} working_set={process.WorkingSet64} handles={process.HandleCount} gpu_bytes=UNAVAILABLE scope=POINT_SAMPLE");
    }

    private void ReportObserved(string phase, string source, long loadTicks, long observedTicks)
    {
        IntegrationProgram.Require(lastAuditedContent is not null && lastConeBinding is not null, "PB01_FRAME_IDENTITY");
        Console.WriteLine(FormattableString.Invariant($"PB01_V03_OBSERVED_PASS case={label} phase={phase} source={source} profile_sha256={profile.ProfileSha256} content_sha256={lastAuditedContent} binding_sha256={lastConeBinding} triangles={expectedTriangles} frequency={Stopwatch.Frequency} load_ticks={loadTicks} observed_ticks={observedTicks} observation=POLL_RENDER_STATS"));
    }

    // Prove isolation at the existing packaged auto-close entry, not native
    // mouse routing or GPU timing. Counts are taken at actual call boundaries;
    // no verifier, hashing, or logging is run by the camera itself.
    internal async Task VerifyCameraIsolation(ViewerWindow window, Viewport3DX viewport)
    {
        var model = viewport.Items.OfType<MeshGeometryModel3D>().Single();
        var geometry = model.Geometry;
        string? source = window.LastSourceFingerprint;
        string? content = lastAuditedContent;
        string? binding = lastConeBinding;
        (int Reads, int Workers, int Audits, int Admissions, int Publications) Counts() =>
            (Volatile.Read(ref calls), Volatile.Read(ref workerStarts), Volatile.Read(ref parentAudits),
             Volatile.Read(ref admissionAttempts), Volatile.Read(ref publicationCount));
        var baseline = Counts();
        IntegrationProgram.Require(Cone && geometry is not null && source is not null && content is not null &&
            binding is not null && baseline == (1, 1, 1, 1, 1), "PB01_CAMERA_BASELINE");
        int checkpoints = 0;
        void Check()
        {
            IntegrationProgram.Require(Counts() == baseline && Volatile.Read(ref concurrent) == 0 &&
                window.OutstandingLoads == 0 && !window.IsClosing &&
                window.ViewModel.State == ViewerState.PreviewVisible && window.LastDiagnosticCode is null &&
                window.IsMeshVisible && window.IsMeshRenderable && ReferenceEquals(geometry, model.Geometry) &&
                window.LastSourceFingerprint == source && lastAuditedContent == content && lastConeBinding == binding,
                "PB01_CAMERA_ISOLATION");
            checkpoints++;
        }
        Check();
        await IntegrationProgram.VerifyCameraForces(viewport, Check);
        await IntegrationProgram.WaitUntil(() => viewport.RenderHost?.RenderStatistics?.NumTriangles == expectedTriangles);
        Check();
        IntegrationProgram.Require(checkpoints == 6, "PB01_CAMERA_CHECKPOINTS");
        var after = Counts();
        ReportParentResource("after_camera");
        Console.WriteLine($"PB01_V04_CAMERA_ISOLATION_PASS case={label} source={source} profile_sha256={profile.ProfileSha256} content_sha256={content} binding_sha256={binding} triangles={expectedTriangles} reads_before={baseline.Reads} reads_after={after.Reads} workers_before={baseline.Workers} workers_after={after.Workers} audits_before={baseline.Audits} audits_after={after.Audits} admissions_before={baseline.Admissions} admissions_after={after.Admissions} publications_before={baseline.Publications} publications_after={after.Publications} checkpoints={checkpoints} idle_ms=300 geometry_same=1 outstanding=0 scope=FORCE_CI");
    }

    internal void VerifyPhysicalClosed(ViewerWindow window)
    {
        int n = Volatile.Read(ref calls);
        IntegrationProgram.Require(window.IsClosing && window.OutstandingLoads == 0 && n >= 1 &&
            Volatile.Read(ref concurrent) == 0 && Volatile.Read(ref cleanupCount) == n, "PHYSICAL_CLOSE");
        if (Cone) ReportParentResource("after_close");
        Console.WriteLine($"VIEWER_PV03_CLOSE_PASS case={label} calls={n} cleanup={n} outstanding=0");
    }

    internal async Task Run(ViewerWindow window, Func<int?> triangles, Func<bool> closed)
    {
        uiThread = Environment.CurrentManagedThreadId;
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(cylinder)));
        if(Cone) IntegrationProgram.Require(ReviewedConicalReferences.Find(hash) is not null, "CONE_SOURCE");
        else if (label != "legacy")
            IntegrationProgram.Require(ReviewedCylinderReferences.Find(hash)?.Producer == "oriented", "OBLIQUE_SOURCE");
        window.ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewerViewModel.State) && window.ViewModel.State == ViewerState.PreviewVisible)
            {
                IntegrationProgram.Require(window.LastSourceFingerprint == hash && window.IsMeshVisible, "ATOMIC_PUBLICATION");
                previews++;
            }
        };

        var held = Arm();
        var first = window.LoadStepAsync(cylinder);
        await held.Entered.Task.WaitAsync(TimeSpan.FromSeconds(40));
        var obsolete = window.LoadStepAsync(cylinder);
        var latest = window.LoadStepAsync(rejectedSource);
        IntegrationProgram.Require(held.Token.IsCancellationRequested && Volatile.Read(ref calls) == 1, "SUPERSESSION");
        held.Release.SetResult(true);
        await Task.WhenAll(first, obsolete, latest);
        IntegrationProgram.Require(window.ViewModel.State == ViewerState.LoadFailed &&
            window.LastDiagnosticCode == UnsupportedCode &&
            previews == 0 && !window.IsMeshVisible && Volatile.Read(ref calls) == 2, "LATEST_ONLY");
        Console.WriteLine("VIEWER_V2_LATEST_PASS submitted=3 producers=2 stale=0 bound_failure=1");

        held = Arm();
        first = window.LoadStepAsync(cylinder);
        await held.Entered.Task.WaitAsync(TimeSpan.FromSeconds(40));
        window.CancelLoad();
        IntegrationProgram.Require(held.Token.IsCancellationRequested, "CANCEL_TOKEN");
        held.Release.SetResult(true);
        await first;
        IntegrationProgram.Require(window.ViewModel.State == ViewerState.Cancelled && previews == 0 &&
            window.LastSourceFingerprint is null && !window.IsMeshVisible, "CANCEL_STATE");
        Console.WriteLine("VIEWER_V2_CANCEL_PASS stale=0");

        long loadStart = Stopwatch.GetTimestamp();
        await window.LoadStepAsync(cylinder);
        long loadTicks = Stopwatch.GetTimestamp() - loadStart;
        IntegrationProgram.Require(window.ViewModel.State == ViewerState.PreviewVisible,
            "RECOVERY_PUBLICATION_" + window.LastDiagnosticCode);
        await IntegrationProgram.WaitUntil(() => triangles() == expectedTriangles && window.IsMeshRenderable);
        long observedTicks = Stopwatch.GetTimestamp() - loadStart;
        IntegrationProgram.Require(previews == 1 && window.LastSourceFingerprint == hash, "RECOVERY");
        if (Cone) ReportObserved("recovery", hash, loadTicks, observedTicks);
        Console.WriteLine($"VIEWER_V2_FRAME_PASS triangles={expectedTriangles} source={hash}");
        if (Cone)
        {
            IntegrationProgram.Require(lastAuditedContent is not null && lastConeBinding is not null, "CONE_FRAME_BINDING");
            Console.WriteLine($"VIEWER_CONE_FRAME_PASS case={label} triangles={expectedTriangles} source={hash} profile_sha256={profile.ProfileSha256} content_sha256={lastAuditedContent} binding_sha256={lastConeBinding}");
        }
        else if (label != "legacy")
        {
            IntegrationProgram.Require(lastAuditedContent is not null, "OBLIQUE_AUDITED_CONTENT");
            Console.WriteLine($"VIEWER_V2_OBLIQUE_FRAME_PASS case={label} triangles={expectedTriangles} source={hash} profile_sha256={profile.ProfileSha256} content_sha256={lastAuditedContent}");
        }

        Interlocked.Exchange(ref corruptNext, 1);
        await window.LoadStepAsync(cylinder);
        await IntegrationProgram.WaitUntil(() => triangles() == 0);
        IntegrationProgram.Require(window.ViewModel.State == ViewerState.LoadFailed &&
            window.LastDiagnosticCode == "VIEWER_WORKER_PAYLOAD_INVALID" && previews == 1 && !window.IsMeshVisible &&
            window.LastSourceFingerprint is null && window.OutstandingLoads == 0, "CORRUPT_PUBLICATION");
        Console.WriteLine("VIEWER_V2_CORRUPT_REJECT_PASS visible=0");

        if (faultExecutable is not null || Cone)
        {
            Interlocked.Exchange(ref geometryFaultNext, 1);
            await window.LoadStepAsync(cylinder);
            await IntegrationProgram.WaitUntil(() => triangles() == 0);
            IntegrationProgram.Require(window.ViewModel.State == ViewerState.LoadFailed &&
                window.LastDiagnosticCode == "VIEWER_WORKER_GEOMETRY_INVALID" && previews == 1 &&
                !window.IsMeshVisible && window.LastSourceFingerprint is null && window.OutstandingLoads == 0,
                "GEOMETRY_FAULT_PUBLICATION");
            Console.WriteLine("VIEWER_V2_GEOMETRY_PUBLICATION_REJECT_PASS visible=0 triangles=0 published=0");
        }

        Interlocked.Exchange(ref closeNext, 1);
        pendingClose = window.LoadStepAsync(cylinder);
        await rootContained.Task.WaitAsync(TimeSpan.FromSeconds(40));
        IntegrationProgram.Require(closePid > 0 && window.OutstandingLoads == 1, "CLOSE_LIVE_ROOT");
        window.Close();
        IntegrationProgram.Require(!closed() && window.IsClosing && window.OutstandingLoads == 1 &&
            window.ViewModel.State == ViewerState.Closing, "CLOSE_DEFERRED");
    }

    internal void VerifyClosed(ViewerWindow window)
    {
        int expectedCalls = faultExecutable is null && !Cone ? 6 : 7;
        IntegrationProgram.Require(pendingClose is { IsCompletedSuccessfully: true } &&
            closeObservation is { Outcome: WorkerOutcome.Cancelled, Pid: var pid, ActiveBeforeStop: >= 1 } && pid == closePid &&
            window.IsClosing && window.OutstandingLoads == 0 && window.ViewModel.State == ViewerState.Closing &&
            Volatile.Read(ref concurrent) == 0 && Volatile.Read(ref calls) == expectedCalls &&
            Volatile.Read(ref cleanupCount) == expectedCalls && previews == 1 && window.LastSourceFingerprint is null,
            "CLOSE_DRAIN");
        Console.WriteLine($"VIEWER_V2_CLOSE_DRAIN_PASS contained_root=1 terminal=1 readmission=1 staging={expectedCalls} outstanding=0");
    }

    private Hold Arm()
    {
        var hold = new Hold();
        IntegrationProgram.Require(Interlocked.Exchange(ref nextHold, hold) is null, "ARM");
        return hold;
    }
}
