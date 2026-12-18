using System;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HelixToolkit;
using HelixToolkit.Geometry;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using Point3D = System.Windows.Media.Media3D.Point3D;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace MPC.Renderer.Probe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            return Run(Array.Exists(args, static arg => arg == "--ci"));
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static int Run(bool automatic)
    {
        var app = new Application();
        using var effects = new DefaultEffectsManager();
        using var viewport = new Viewport3DX
        {
            EffectsManager = effects,
            Camera = new PerspectiveCamera
            {
                Position = new Point3D(4, 3, 5),
                LookDirection = new Vector3D(-4, -3, -5),
                UpDirection = new Vector3D(0, 0, 1)
            },
            ModelUpDirection = new Vector3D(0, 0, 1),
            BackgroundColor = Colors.WhiteSmoke,
            EnableSwapChainRendering = false,
            ShowViewCube = false,
            ShowCoordinateSystem = false,
            ShowTriangleCountInfo = true
        };

        var builder = new MeshBuilder();
        builder.AddBox(Vector3.Zero, 2, 2, 2);
        if (builder.TriangleIndices.Count != 36)
        {
            throw new InvalidOperationException("Expected a 12-triangle reference cube.");
        }

        var cube = new MeshGeometryModel3D
        {
            Geometry = builder.ToMeshGeometry3D(),
            Material = PhongMaterials.Blue
        };
        viewport.Items.Add(new AmbientLight3D { Color = Colors.DimGray });
        viewport.Items.Add(new DirectionalLight3D
        {
            Color = Colors.White,
            Direction = new Vector3D(-4, -3, -5)
        });
        viewport.Items.Add(cube);

        var window = new Window
        {
            Title = "MPC Renderer Probe",
            Width = 900,
            Height = 600,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = viewport
        };

        var elapsed = Stopwatch.StartNew();
        var frames = 0;
        Exception? renderError = null;
        var observed = false;
        viewport.OnRendered += (_, _) => Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred += (_, e) =>
        {
            Interlocked.CompareExchange(ref renderError, e.Exception, null);
            e.Handled = true;
        };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (Volatile.Read(ref renderError) is { } error)
            {
                Console.Error.WriteLine(error);
                timer.Stop();
                window.Close();
                return;
            }

            var host = viewport.RenderHost;
            var triangleCount = host?.RenderStatistics?.NumTriangles ?? 0;
            if (!observed && Volatile.Read(ref frames) > 0 &&
                cube.SceneNode.IsAttached && cube.SceneNode.IsRenderable &&
                host?.Device is not null && triangleCount >= 12)
            {
                observed = true;
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    result = "RENDER_FRAME_OBSERVED",
                    frames = Volatile.Read(ref frames),
                    sourceTriangles = builder.TriangleIndices.Count / 3,
                    reportedTriangles = triangleCount,
                    driver = effects.DriverType.ToString(),
                    featureLevel = effects.Device?.FeatureLevel.ToString(),
                    elapsedMs = elapsed.ElapsedMilliseconds
                }));
                if (automatic)
                {
                    timer.Stop();
                    window.Close();
                }
            }
            else if (!observed && automatic && elapsed.ElapsedMilliseconds >= 30000)
            {
                Console.Error.WriteLine("No attached, renderable cube frame observed within 30 seconds.");
                timer.Stop();
                window.Close();
            }
        };
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
        app.Run(window);
        if (Volatile.Read(ref renderError) is not null || (automatic && !observed))
        {
            return 1;
        }

        return 0;
    }
}
