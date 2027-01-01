using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Fixtures;
using MPC.Mesh.Contract;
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
            if (args.Length == 1 && args[0] == "--publish-audit")
            {
                PublishDependencyAudit.Record();
                return 0;
            }

            if (args.Length == 1 && args[0] == "--regional-gpu-arithmetic-ci")
            {
                int arithmeticStatus=RegionalGpuArithmeticQualification.Run();
                if(arithmeticStatus==0) PublishDependencyAudit.RecordLoadedAssemblies("REGIONAL_GPU_ARITHMETIC");
                return arithmeticStatus;
            }

            if (args.Length == 1 && args[0] == "--regional-v1-occlusion-tight-ci")
            {
                int tightStatus=V1OcclusionQualification.RunTight();
                if(tightStatus==0) PublishDependencyAudit.RecordLoadedAssemblies("REGIONAL_V1_OCCLUSION_TIGHT");
                return tightStatus;
            }

            if (args.Length > 0 && args[0] == "--regional-v1-occlusion-ci")
            {
                if(args.Length!=2 || !int.TryParse(args[1],out int occlusionSpan))
                    throw new InvalidOperationException("Select one V1 occlusion span.");
                int statusOcclusion=V1OcclusionQualification.Run(occlusionSpan);
                if(statusOcclusion==0) PublishDependencyAudit.RecordLoadedAssemblies("REGIONAL_V1_OCCLUSION");
                return statusOcclusion;
            }

            if (args.Length > 0 && args[0] == "--regional-v1-ci")
            {
                if(args.Length!=2 || !int.TryParse(args[1],out int span))
                    throw new InvalidOperationException("Select one V1 qualification span.");
                int statusV1=RegionalFrameQualification.RunV1(span);
                if(statusV1==0) PublishDependencyAudit.RecordLoadedAssemblies("REGIONAL_V1");
                return statusV1;
            }

            if (args.Length == 1 && args[0] == "--orthographic-pan-ab-ci")
            {
                int projectionStatus = ProjectionPanQualification.Run();
                if (projectionStatus == 0)
                    PublishDependencyAudit.RecordLoadedAssemblies("ORTHOGRAPHIC_PAN_AB");
                return projectionStatus;
            }

            if (args.Length == 1 && args[0] == "--regional-ci")
            {
                int regionalStatus = RegionalFrameQualification.Run();
                if (regionalStatus == 0)
                    PublishDependencyAudit.RecordLoadedAssemblies("REGIONAL");
                return regionalStatus;
            }

            bool step = Array.Exists(args, static arg => arg == "--step-ci");
            bool cube = Array.Exists(args, static arg => arg == "--ci");
            bool rotated = Array.Exists(args, static arg => arg == "--step-rotated-ci");
            bool r2 = Array.Exists(args, static arg => arg == "--parametric-r2-ci");
            bool r5 = Array.Exists(args, static arg => arg == "--parametric-r5-ci");
            double? parametricRadius = r2 ? 2d : r5 ? 5d : null;
            if ((step ? 1 : 0) + (cube ? 1 : 0) + (rotated ? 1 : 0) + (r2 ? 1 : 0) + (r5 ? 1 : 0) > 1)
                throw new InvalidOperationException("Select one render mode.");
            int status = Run(step || cube || rotated || parametricRadius.HasValue, step || rotated, rotated, parametricRadius);
            if (status == 0 && (step || cube || rotated || parametricRadius.HasValue))
                PublishDependencyAudit.RecordLoadedAssemblies(r2 ? "PARAMETRIC_R2" : r5 ? "PARAMETRIC_R5" :
                    rotated ? "T001_STEP_ROTATED" : step ? "T001_STEP" : "CUBE");
            return status;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static int Run(bool automatic, bool step, bool rotated, double? parametricRadius)
    {
        var evidenceDirectory = automatic
            ? Environment.GetEnvironmentVariable("MPC_RENDER_EVIDENCE_DIR")
                ?? throw new InvalidOperationException("Missing MPC_RENDER_EVIDENCE_DIR for automatic image verification.")
            : null;
        if (evidenceDirectory is not null)
        {
            Directory.CreateDirectory(evidenceDirectory);
        }

        var stepEvidence = step ? StepMeshEvidence.Load(
            Environment.GetEnvironmentVariable("MPC_STEP_MESH_INPUT_DIR")
                ?? throw new InvalidOperationException("Missing MPC_STEP_MESH_INPUT_DIR.")) : null;
        var parametric = parametricRadius is double radius
            ? MeshAdapterProbeAssertions.CreateSmallRadiusCylinder(radius)
            : ((MeshSnapshot Mesh, ParametricMeshProvenance Declaration)?)null;
        var snapshot = parametric?.Mesh ?? stepEvidence?.Snapshot ?? ReferenceCube.Create();
        string? prefix = parametricRadius == 2 ? "parametric-r2" : parametricRadius == 5 ? "parametric-r5" : null;
        double cameraScale = parametricRadius ?? 1;
        var app = new Application();
        using var effects = new DefaultEffectsManager();
        using var viewport = new Viewport3DX
        {
            EffectsManager = effects,
            Camera = new PerspectiveCamera
            {
                Position = step ? new Point3D(140, 105, 185) : new Point3D(4*cameraScale, 3*cameraScale, 5*cameraScale),
                LookDirection = step ? new Vector3D(-140, -105, -175) : new Vector3D(-4*cameraScale, -3*cameraScale, -5*cameraScale),
                UpDirection = new Vector3D(0, 0, 1),
                FieldOfView = 45
            },
            ModelUpDirection = new Vector3D(0, 0, 1),
            BackgroundColor = Colors.WhiteSmoke,
            EnableSwapChainRendering = false,
            ShowViewCube = false,
            ShowCoordinateSystem = false,
            ShowTriangleCountInfo = true
        };

        double maxFloatError;
        var geometry = parametric is { } candidate
            ? NeutralMeshAdapter.ConvertParametric(snapshot, candidate.Declaration, out maxFloatError)
            : NeutralMeshAdapter.Convert(snapshot, out maxFloatError);
        if (!step && parametric is null) MeshAdapterProbeAssertions.VerifyReferenceCube(snapshot, geometry);
        if (automatic)
        {
            MeshAdapterProbeAssertions.VerifyRejections();
            MeshAdapterProbeAssertions.VerifyGeneralMillimetreInput();
            if (!step && parametric is null) RegionalRenderQualification.Run();
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            result = parametric is not null ? "MPC_PARAMETRIC_RENDER_ADAPTER_PASS" : step ? "MPC_STEP_RENDER_ADAPTER_PASS" : "MPC_MESH_ADAPTER_PASS",
            sourceSha256 = stepEvidence?.SourceSha256,
            meshSha256 = stepEvidence?.MeshSha256,
            meshContentSha256 = stepEvidence?.MeshContentSha256,
            maxFloatErrorMm = step || parametric is not null ? (double?)maxFloatError : null,
            revision = snapshot.Revision,
            sourcePositions = snapshot.Positions.Count,
            sourceTriangles = snapshot.TriangleCount,
            sourceFaceAssociations = snapshot.FaceIndices.Count,
            renderPositions = geometry.Positions!.Count,
            renderIndices = geometry.Indices!.Count,
            verifiedAdapterRejections = automatic ? 3 : 0,
            verifiedGeneralAdapterRejections = automatic ? 6 : 0
        }));

        var cube = new MeshGeometryModel3D
        {
            Geometry = geometry,
            Material = PhongMaterials.Blue
        };
        // Negative control changes only the presentation transform, never
        // the admitted mesh, its hash, topology or source face identity.
        if (rotated)
            cube.Transform = new System.Windows.Media.Media3D.RotateTransform3D(
                new System.Windows.Media.Media3D.AxisAngleRotation3D(new Vector3D(0, 0, 1), 90),
                new Point3D(0, 0, 10));
        viewport.Items.Add(new AmbientLight3D { Color = Colors.DimGray });
        viewport.Items.Add(new DirectionalLight3D
        {
            Color = Colors.White,
            Direction = new Vector3D(-4, -3, -5)
        });
        viewport.Items.Add(cube);

        var window = new Window
        {
            Title = step ? "MPC Renderer Probe — T001_PRISM.step" : "MPC Renderer Probe",
            Width = 900,
            Height = 600,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = viewport
        };

        var elapsed = Stopwatch.StartNew();
        var frames = 0;
        Exception? renderError = null;
        var observed = false;
        var imageVerified = false;
        PixelEvidence? cubeImage = null;
        var hiddenAtFrame = 0;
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
                host?.Device is not null && triangleCount == snapshot.TriangleCount)
            {
                observed = true;
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    result = "RENDER_FRAME_OBSERVED",
                    mode = prefix ?? (rotated ? "T001_STEP_ROTATED" : step ? "T001_STEP" : "CUBE"),
                    frames = Volatile.Read(ref frames),
                    sourceTriangles = snapshot.TriangleCount,
                    reportedTriangles = triangleCount,
                    driver = effects.DriverType.ToString(),
                    featureLevel = effects.Device?.FeatureLevel.ToString(),
                    elapsedMs = elapsed.ElapsedMilliseconds
                }));
                if (automatic && evidenceDirectory is not null)
                {
                    try
                    {
                        cubeImage = Capture(viewport, Path.Combine(evidenceDirectory, prefix is not null ? prefix + ".png" : rotated ? "step-rotated.png" : step ? "step-prism.png" : "cube.png"));
                        hiddenAtFrame = Volatile.Read(ref frames);
                        cube.IsRendering = false;
                        viewport.RenderHost?.InvalidateRender();
                    }
                    catch (Exception captureError)
                    {
                        Interlocked.CompareExchange(ref renderError, captureError, null);
                    }
                }
            }
            else if (automatic && evidenceDirectory is not null && cubeImage is not null &&
                !imageVerified && Volatile.Read(ref frames) > hiddenAtFrame && !cube.SceneNode.Visible)
            {
                try
                {
                    var emptyImage = Capture(viewport, Path.Combine(evidenceDirectory, prefix is not null ? prefix + "-empty.png" : rotated ? "step-rotated-empty.png" : step ? "step-empty.png" : "empty.png"));
                    VerifyImages(cubeImage, emptyImage);
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        result = step ? "STEP_PIXEL_SMOKE_PASS" : "PIXEL_SMOKE_PASS",
                        cube = cubeImage,
                        empty = emptyImage
                    }));
                    if (step)
                        StepSilhouetteVerifier.Verify(
                            Path.Combine(evidenceDirectory, rotated ? "step-rotated.png" : "step-prism.png"),
                            rotated);
                    imageVerified = true;
                }
                catch (Exception captureError)
                {
                    Console.Error.WriteLine(captureError);
                    Interlocked.CompareExchange(ref renderError, captureError, null);
                }

                timer.Stop();
                window.Close();
            }
            else if (automatic && elapsed.ElapsedMilliseconds >= 30000)
            {
                Console.Error.WriteLine("Reference frame or image control not verified within 30 seconds.");
                timer.Stop();
                window.Close();
            }
        };
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
        app.Run(window);
        if (Volatile.Read(ref renderError) is not null || (automatic && (!observed || !imageVerified)))
        {
            return 1;
        }

        if (parametricRadius.HasValue)
            Console.WriteLine(FormattableString.Invariant($"PARAMETRIC_SMALL_FRAME_PASS radius_mm={parametricRadius.Value:R} triangles={snapshot.TriangleCount} image=1 empty=1"));
        return 0;
    }

    private static PixelEvidence Capture(Viewport3DX viewport, string path)
    {
        var bitmap = HelixToolkit.Wpf.SharpDX.ViewportExtensions.RenderBitmap(viewport)
            ?? throw new InvalidOperationException("DirectX back-buffer capture returned no bitmap.");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(path))
        {
            encoder.Save(stream);
        }

        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var width = converted.PixelWidth;
        var height = converted.PixelHeight;
        if (width < 100 || height < 100)
        {
            throw new InvalidOperationException("Captured viewport is unexpectedly small.");
        }

        var stride = checked(width * 4);
        var pixels = new byte[checked(stride * height)];
        converted.CopyPixels(pixels, stride, 0);
        var bluePixels = 0;
        var centerBluePixels = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = y * stride + x * 4;
                var blue = pixels[offset];
                var green = pixels[offset + 1];
                var red = pixels[offset + 2];
                if (blue < 45 || blue <= red + 30 || blue <= green + 30)
                {
                    continue;
                }

                bluePixels++;
                if (x >= width / 4 && x < 3 * width / 4 && y >= height / 4 && y < 3 * height / 4)
                {
                    centerBluePixels++;
                }
            }
        }

        return new PixelEvidence(width, height, bluePixels, centerBluePixels);
    }

    private static void VerifyImages(PixelEvidence cube, PixelEvidence empty)
    {
        if (cube.Width != empty.Width || cube.Height != empty.Height)
        {
            throw new InvalidOperationException("Positive and negative captures have different dimensions.");
        }

        var totalPixels = (long)cube.Width * cube.Height;
        if (cube.BluePixels < totalPixels / 100 || cube.CenterBluePixels < totalPixels / 200)
        {
            throw new InvalidOperationException($"Reference mesh has insufficient central blue pixels: {cube}.");
        }
        if (empty.BluePixels > totalPixels / 1000 || cube.BluePixels <= 10L * empty.BluePixels)
        {
            throw new InvalidOperationException($"Hidden-mesh control still contains unexpected blue pixels: {empty}.");
        }
    }

    private sealed record PixelEvidence(int Width, int Height, int BluePixels, int CenterBluePixels);
}
