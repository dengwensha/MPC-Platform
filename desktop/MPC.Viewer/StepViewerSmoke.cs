using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HelixToolkit.Wpf.SharpDX;
using MPC.Viewer.Presentation;

namespace MPC.Viewer;

// CI-only orchestration. Uses exactly the same asynchronous file-loading
// action as the Open STEP button. No mesh JSON or prebuilt geometry input.
internal sealed class StepViewerSmoke(string prism, string negative, string pocket, string evidenceDirectory, string? islands,
    string? cylinder, string? sphere, string? sphereNegative)
{
    private int phase;
    private int previousFrame;
    private Task? pending;
    internal int Phase => phase;
    internal bool DenseEnabled => sphere is not null;
    private readonly Stopwatch denseElapsed = new();

    internal bool Advance(ViewerWindow window, Viewport3DX viewport, int frames, int? triangles)
    {
        if (phase == 0)
        {
            if (triangles == 0 && !window.IsMeshVisible && window.ViewModel.State == ViewerState.Ready)
                Begin(window, prism, frames);
            return false;
        }

        if (pending is not { IsCompleted: true } finished)
            return false;
        finished.GetAwaiter().GetResult();
        if (frames <= previousFrame)
            return false;

        if (phase is 1 or 3 or 4 or 6 or 8 or 9 or 10 or 12)
        {
            if (window.ViewModel.State != ViewerState.PreviewVisible || window.LastSourceFingerprint is null)
                throw new InvalidOperationException("VIEWER_STEP_EXPECTED_PREVIEW");
            int expected = phase == 4 ? 28 : phase == 6 ? 76 : phase == 9 ? 632 : phase == 10 ? 99224 : 12;
            if (triangles != expected || !window.IsMeshVisible || !window.IsMeshRenderable)
                return false;
            string label = phase switch
            {
                1 => "first", 3 => "reload", 4 => "pocket", 6 => "islands", 8 => "after-islands-reload",
                9 => "cylinder", 10 => "sphere", 12 => "after-sphere-reload",
                _ => throw new InvalidOperationException("VIEWER_STEP_UNEXPECTED_PHASE")
            };
            Console.WriteLine($"VIEWER_REAL_STEP_FRAME_PASS {label} triangles={expected} source={window.LastSourceFingerprint}");
            if (phase == 1)
                Capture(viewport, evidenceDirectory, "viewer-t001.png", "VIEWER_STEP_IMAGE_PASS");
            if (phase == 4)
                Capture(viewport, evidenceDirectory, "viewer-t101.png", "VIEWER_POCKET_IMAGE_PASS");
            if (phase == 6)
                Capture(viewport, evidenceDirectory, "viewer-t103.png", "VIEWER_ISLANDS_IMAGE_PASS");
            if (phase == 8)
            {
                if (cylinder is null)
                    return true;
                Begin(window, cylinder, frames);
                return false;
            }
            if (phase == 9)
            {
                Capture(viewport, evidenceDirectory, "viewer-t003.png", "VIEWER_CYLINDER_IMAGE_PASS");
                SampleDense("baseline");
                denseElapsed.Restart();
                Begin(window, sphere ?? throw new InvalidOperationException("VIEWER_STEP_MISSING_SPHERE"), frames);
                return false;
            }
            if (phase == 10)
            {
                denseElapsed.Stop();
                Console.WriteLine($"VIEWER_DENSE_FIRST_FRAME elapsed_ms={denseElapsed.ElapsedMilliseconds}");
                SampleDense("visible");
                Capture(viewport, evidenceDirectory, "viewer-t002.png", "VIEWER_SPHERE_IMAGE_PASS");
                Begin(window, sphereNegative ?? negative, frames);
                return false;
            }
            if (phase == 12)
            {
                SampleDense("reloaded");
                return true;
            }
            Begin(window, phase == 3 ? pocket : negative, frames);
            return false;
        }

        if (window.ViewModel.State != ViewerState.LoadFailed ||
            window.LastDiagnosticCode != "MESH_UNSUPPORTED_PLANAR_SOLID" ||
            window.LastSourceFingerprint is not null || window.IsMeshVisible)
            throw new InvalidOperationException("VIEWER_STEP_EXPECTED_REJECTION");
        if (triangles != 0)
            return false;
        string rejection = phase switch
        {
            2 => cylinder is null ? "cylinder" : "unpinned-cylinder", 5 => "after-pocket", 7 => "after-islands",
            11 => "after-sphere",
            _ => throw new InvalidOperationException("VIEWER_STEP_UNEXPECTED_PHASE")
        };
        Console.WriteLine($"VIEWER_STEP_REJECTION_PASS {rejection} triangles=0");
        if (phase == 5)
        {
            if (islands is null)
                return true;
            Begin(window, islands, frames);
        }
        else
            Begin(window, prism, frames);
        return false;
    }

    // Point-in-time process samples only, not GPU allocation or transient peak.
    private static void SampleDense(string stage)
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        Console.WriteLine($"VIEWER_DENSE_SAMPLE stage={stage} managed_bytes={GC.GetTotalMemory(false)} private_bytes={process.PrivateMemorySize64} working_set_bytes={process.WorkingSet64} handles={process.HandleCount}");
    }

    private void Begin(ViewerWindow window, string path, int frames)
    {
        previousFrame = frames;
        phase++;
        pending = window.LoadStepAsync(path);
    }

    private static void Capture(Viewport3DX viewport, string directory, string fileName, string marker)
    {
        Directory.CreateDirectory(directory);
        var bitmap = HelixToolkit.Wpf.SharpDX.ViewportExtensions.RenderBitmap(viewport)
            ?? throw new InvalidOperationException("VIEWER_STEP_CAPTURE_MISSING");
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int width = converted.PixelWidth, height = converted.PixelHeight;
        if (width < 100 || height < 100)
            throw new InvalidOperationException("VIEWER_STEP_CAPTURE_SIZE");
        int stride = checked(width * 4);
        var pixels = new byte[checked(stride * height)];
        converted.CopyPixels(pixels, stride, 0);
        int blue = 0, center = 0;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = y * stride + x * 4;
            if (pixels[i] > 45 && pixels[i] > pixels[i + 1] + 30 && pixels[i] > pixels[i + 2] + 30)
            {
                blue++;
                if (x >= width / 4 && x < 3 * width / 4 && y >= height / 4 && y < 3 * height / 4)
                    center++;
            }
        }
        long total = (long)width * height;
        if (blue < total / 100 || center < total / 200)
            throw new InvalidOperationException("VIEWER_STEP_CAPTURE_NO_MODEL");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(directory, fileName));
        encoder.Save(file);
        Console.WriteLine($"{marker} width={width} height={height} blue={blue} center={center}");
    }
}
