using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Contract;
using MPC.Viewer.Presentation;
using Point3D = System.Windows.Media.Media3D.Point3D;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace MPC.Viewer;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool smoke = args.Length == 1 && args[0] == "--viewer-smoke";
        bool stepSmoke = (args.Length is 5 or 6 or 8 or 9) && args[0] == "--viewer-step-smoke";
        bool islandsSmoke = stepSmoke && args.Length >= 6;
        bool cylinderSmoke = stepSmoke && args.Length >= 8;
        bool lifecycleSmoke = args.Length == 3 && args[0] == "--viewer-lifecycle-smoke";
        bool stressSmoke = args.Length == 3 && args[0] == "--viewer-stress-smoke";
        bool errorSmoke = args.Length == 3 && args[0] == "--viewer-error-smoke";
        bool resourceSmoke = args.Length == 3 && args[0] == "--viewer-resource-smoke";
        bool denseResourceSmoke = args.Length == 3 && args[0] == "--viewer-dense-resource-smoke";
        if (args.Length != 0 && !smoke && !stepSmoke && !lifecycleSmoke && !stressSmoke && !errorSmoke && !resourceSmoke && !denseResourceSmoke)
        {
            Console.Error.WriteLine("VIEWER_UNSUPPORTED_ARGUMENT");
            return 2;
        }

        // A successful smoke marker is emitted only after the window,
        // viewport and effects manager have completed their lifetimes.
        try
        {
            int code = Run(smoke, stepSmoke ? new StepViewerSmoke(args[1], args[2], args[3], args[^1], islandsSmoke ? args[4] : null,
                cylinderSmoke ? args[5] : null, cylinderSmoke ? args[6] : null, args.Length == 9 ? args[7] : null) : null,
                lifecycleSmoke ? new ViewerLifecycleSmoke(args[1], args[2]) : null,
                stressSmoke || resourceSmoke || denseResourceSmoke ? new ViewerStressSmoke(args[1], args[2], resourceSmoke, denseResourceSmoke) : null,
                errorSmoke ? new ViewerErrorSmoke(args[1], args[2]) : null, resourceSmoke, denseResourceSmoke);
            if (smoke && code == 0)
                Console.WriteLine("VIEWER_FOUNDATION_PASS empty=1 mesh=1 cleared=1 disposed=1");
            if (stepSmoke && code == 0)
                Console.WriteLine(cylinderSmoke
                    ? "VIEWER_STEP_SMOKE_PASS loaded=8 rejected=4 disposed=1"
                    : islandsSmoke ? "VIEWER_STEP_SMOKE_PASS loaded=5 rejected=3 disposed=1"
                    : "VIEWER_STEP_SMOKE_PASS loaded=3 rejected=2 disposed=1");
            if (lifecycleSmoke && code == 0)
                Console.WriteLine("VIEWER_LIFECYCLE_SMOKE_PASS disposed=1");
            if (stressSmoke && code == 0)
                Console.WriteLine("VIEWER_STRESS_SMOKE_PASS cycles=20 disposed=1");
            if (resourceSmoke && code == 0)
                Console.WriteLine("VIEWER_RESOURCE_SMOKE_PASS cycles=200 samples=21 disposed=1");
            if (denseResourceSmoke && code == 0)
                Console.WriteLine("VIEWER_DENSE_RESOURCE_SMOKE_PASS cycles=40 samples=18 disposed=1");
            if (errorSmoke && code == 0)
                Console.WriteLine("VIEWER_ERROR_SMOKE_PASS errors=2 recoveries=2 disposed=1");
            return code;
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            Console.Error.WriteLine("VIEWER_START_OR_LIFETIME_FAILED " + error.GetType().Name);
            if ((stepSmoke || lifecycleSmoke || stressSmoke || errorSmoke || resourceSmoke || denseResourceSmoke) && error is InvalidOperationException && error.Message.StartsWith("VIEWER_", StringComparison.Ordinal))
                Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static int Run(bool smoke, StepViewerSmoke? stepSmoke, ViewerLifecycleSmoke? lifecycleSmoke,
        ViewerStressSmoke? stressSmoke, ViewerErrorSmoke? errorSmoke, bool resourceSmoke, bool denseResourceSmoke)
    {
        bool automatic = smoke || stepSmoke is not null || lifecycleSmoke is not null || stressSmoke is not null || errorSmoke is not null;
        var app = new global::System.Windows.Application();
        using var effects = new DefaultEffectsManager();
        using var viewport = new Viewport3DX
        {
            EffectsManager = effects,
            Camera = new PerspectiveCamera
            {
                Position = new Point3D(4, 3, 5),
                LookDirection = new Vector3D(-4, -3, -5),
                UpDirection = new Vector3D(0, 0, 1),
                FieldOfView = 45
            },
            ModelUpDirection = new Vector3D(0, 0, 1),
            BackgroundColor = Colors.WhiteSmoke,
            EnableSwapChainRendering = false,
            ShowViewCube = false,
            ShowCoordinateSystem = false,
            // Helix computes NumTriangles only when TriangleInfo is enabled.
            // Keep the overlay hidden in normal use; smoke needs real frame statistics.
            ShowTriangleCountInfo = automatic
        };
        var window = new ViewerWindow(viewport, errorSmoke is not null ? errorSmoke.Read :
            lifecycleSmoke is not null ? lifecycleSmoke.Read : null);
        int frames = 0;
        int phase = 0;
        int phaseFrame = 0;
        int renderFailed = 0;
        bool ready = false;
        bool completed = false;
        var elapsed = Stopwatch.StartNew();

        viewport.OnRendered += (_, _) => Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred += (_, e) =>
        {
            if (e.Exception is OutOfMemoryException or StackOverflowException)
                return;
            Interlocked.Exchange(ref renderFailed, 1);
            e.Handled = true;
        };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (Volatile.Read(ref renderFailed) != 0)
            {
                timer.Stop();
                window.StopForRenderFailure();
                Console.Error.WriteLine("VIEWER_RENDER_FAILED");
                if (automatic)
                    window.Close();
                return;
            }

            var host = viewport.RenderHost;
            int observed = Volatile.Read(ref frames);
            if (host?.Device is not null && observed > 0)
            {
                if (!ready)
                {
                    ready = true;
                    window.ViewModel.UpdateState(ViewerState.Ready);
                    if (resourceSmoke)
                        Console.WriteLine($"VIEWER_RESOURCE_ENV driver={effects.DriverType} runtime={Environment.Version} process64={Environment.Is64BitProcess} logical_processors={Environment.ProcessorCount}");
                    if (denseResourceSmoke)
                        Console.WriteLine($"VIEWER_DENSE_RESOURCE_ENV driver={effects.DriverType} runtime={Environment.Version} process64={Environment.Is64BitProcess} logical_processors={Environment.ProcessorCount}");
                    if (stepSmoke?.DenseEnabled == true)
                        Console.WriteLine($"VIEWER_DENSE_ENV driver={effects.DriverType} runtime={Environment.Version} process64={Environment.Is64BitProcess}");
                }

                if (stepSmoke is not null && stepSmoke.Advance(window, viewport, observed, host.RenderStatistics?.NumTriangles))
                {
                    completed = true;
                    timer.Stop();
                    window.Close();
                    return;
                }

                if (lifecycleSmoke is not null && lifecycleSmoke.Advance(window, host.RenderStatistics?.NumTriangles))
                {
                    completed = true;
                    // Keep the dispatcher alive for deferred close. The smoke
                    // reader releases its last result only after close cancels.
                    window.Close();
                    timer.Stop();
                    return;
                }

                if (stressSmoke is not null && stressSmoke.Advance(window, viewport, observed, host.RenderStatistics?.NumTriangles))
                {
                    completed = true;
                    timer.Stop();
                    window.Close();
                    return;
                }

                if (errorSmoke is not null && errorSmoke.Advance(window, viewport, observed, host.RenderStatistics?.NumTriangles))
                {
                    completed = true;
                    timer.Stop();
                    window.Close();
                    return;
                }

                if (smoke && observed > phaseFrame)
                {
                    var triangles = host.RenderStatistics?.NumTriangles;
                    if (phase == 0 && triangles == 0 && !window.IsMeshVisible)
                    {
                        Console.WriteLine($"VIEWER_EMPTY_FRAME_PASS driver={effects.DriverType}");
                        phaseFrame = observed;
                        window.ShowMesh(CreateSmokeMesh());
                        phase = 1;
                    }
                    else if (phase == 1 && triangles == 1 && window.IsMeshVisible &&
                        window.ViewModel.State == ViewerState.PreviewVisible)
                    {
                        Console.WriteLine("VIEWER_MESH_FRAME_PASS triangles=1");
                        phaseFrame = observed;
                        window.ClearMesh();
                        window.ViewModel.UpdateState(ViewerState.Ready);
                        phase = 2;
                    }
                    else if (phase == 2 && triangles == 0 && !window.IsMeshVisible &&
                        window.ViewModel.State == ViewerState.Ready)
                    {
                        Console.WriteLine("VIEWER_CLEARED_FRAME_PASS triangles=0");
                        completed = true;
                        timer.Stop();
                        window.Close();
                    }
                }
            }

            if (!completed && elapsed.ElapsedMilliseconds >= (resourceSmoke || denseResourceSmoke ? 300000 : stressSmoke is not null ? 120000 : stepSmoke is null && lifecycleSmoke is null && errorSmoke is null ? 30000 : 60000) && (automatic || !ready))
            {
                timer.Stop();
                window.StopForRenderFailure();
                Interlocked.Exchange(ref renderFailed, 1);
                Console.Error.WriteLine($"VIEWER_FRAME_TIMEOUT phase={stepSmoke?.Phase ?? lifecycleSmoke?.Phase ?? stressSmoke?.Phase ?? errorSmoke?.Phase ?? phase} frames={observed} phaseFrame={phaseFrame} " +
                    $"triangles={host?.RenderStatistics?.NumTriangles} meshVisible={window.IsMeshVisible} " +
                    $"state={window.ViewModel.State}");
                if (automatic)
                    window.Close();
            }
        };
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
        app.Run(window);
        if (lifecycleSmoke is not null && completed && Volatile.Read(ref renderFailed) == 0)
            lifecycleSmoke.VerifyClosed(window);
        if (stressSmoke is not null && completed && Volatile.Read(ref renderFailed) == 0)
            stressSmoke.VerifyClosed(window);
        if (errorSmoke is not null && completed && Volatile.Read(ref renderFailed) == 0)
            errorSmoke.VerifyClosed(window);
        return Volatile.Read(ref renderFailed) != 0 || (automatic && !completed) ? 1 : 0;
    }

    // Smoke-only neutral input, not a default model or a STEP fixture.
    private static MeshSnapshot CreateSmokeMesh() => new(
        new Guid("c0424fc8-f10a-4aae-b4fa-45f8d6dc9351"),
        MeshLengthUnit.Millimetre,
        MeshCoordinateFrame.RightHandedZUp,
        [new(-1, -1, 0), new(1, -1, 0), new(0, 1, 0)],
        [0, 1, 2],
        [new(0, 0, 1), new(0, 0, 1), new(0, 0, 1)],
        [0],
        new MeshProvenance("probe.viewer-foundation", "1", MeshNormalPolicy.Flat,
            MeshSurfaceDeviationPolicy.PlanarNotApplicable));
}
