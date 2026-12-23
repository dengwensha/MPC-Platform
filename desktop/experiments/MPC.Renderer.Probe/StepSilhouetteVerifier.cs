using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace MPC.Renderer.Probe;

// Fixture-scoped image oracle: independent analytic projection of the eight
// known T001 corners. No renderer mesh, transform, depth buffer or captured
// reference image is used to calculate the expected silhouette.
internal static class StepSilhouetteVerifier
{
    private const double MinimumIoU = 0.97;
    private const double MaxBoundsError = 4.0;
    private const double MaxWrongOrientationIoU = 0.90;

    internal static void Verify(string path, bool rotated)
    {
        using var stream = File.OpenRead(path);
        var bitmap = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad).Frames[0];
        var pixels = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int width = pixels.PixelWidth, height = pixels.PixelHeight;
        if (width < 100 || height < 100 || width > 4096 || height > 4096)
            throw new InvalidOperationException("STEP_ORACLE_IMAGE_SIZE");
        int stride = checked(width * 4);
        byte[] buffer = new byte[checked(stride * height)];
        pixels.CopyPixels(buffer, stride, 0);

        var expected = Evaluate(buffer, width, height, rotated);
        if (!expected.Matches)
            throw new InvalidOperationException($"STEP_GEOMETRY_ORACLE_MISMATCH: {expected}");
        if (!rotated)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { result = "STEP_GEOMETRY_ORACLE_PASS", expected }));
            return;
        }

        // This is an actual separately rendered frame. Its own rotated
        // projection must pass, and the original unrotated expectation must
        // fail by a substantial IoU margin. An empty frame cannot pass.
        var wrong = Evaluate(buffer, width, height, false);
        if (wrong.Matches || wrong.IoU > MaxWrongOrientationIoU)
            throw new InvalidOperationException($"STEP_GEOMETRY_NEGATIVE_CONTROL_NOT_REJECTED: {wrong}");
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            result = "STEP_GEOMETRY_NEGATIVE_CONTROL_PASS",
            expectedRotated = expected,
            rejectedUnrotated = wrong
        }));
    }

    private static Metrics Evaluate(byte[] buffer, int width, int height, bool rotated)
    {
        var eye = new Point3D(140, 105, 185);
        var forward = new Vector3D(-140, -105, -175);
        forward.Normalize();
        var right = Vector3D.CrossProduct(forward, new Vector3D(0, 0, 1));
        right.Normalize();
        var up = Vector3D.CrossProduct(right, forward);
        // DirectX WARP probe uses a vertical 45 degree perspective FOV.
        double focal = height / (2.0 * Math.Tan(Math.PI / 8));
        var projected = new List<P2>(8);
        foreach (double x in new double[] { -50, 50 })
        foreach (double y in new double[] { -40, 40 })
        foreach (double z in new double[] { 0, 20 })
        {
            var point = rotated ? new Point3D(-y, x, z) : new Point3D(x, y, z);
            var delta = point - eye;
            double depth = Vector3D.DotProduct(delta, forward);
            if (depth <= 0) throw new InvalidOperationException("STEP_ORACLE_PROJECTION_DEPTH");
            projected.Add(new P2(width / 2.0 + focal * Vector3D.DotProduct(delta, right) / depth,
                height / 2.0 - focal * Vector3D.DotProduct(delta, up) / depth));
        }
        var hull = ConvexHull(projected);
        double expectedLeft = hull.Min(v => v.X), expectedRight = hull.Max(v => v.X);
        double expectedTop = hull.Min(v => v.Y), expectedBottom = hull.Max(v => v.Y);

        // The central 75% ROI excludes the triangle-count HUD; require the
        // full predicted silhouette to be inside it with a pixel margin.
        int left = width / 8, rightEdge = width - width / 8;
        int top = height / 8, bottom = height - height / 8;
        if (expectedLeft < left + 1 || expectedRight > rightEdge - 1 ||
            expectedTop < top + 1 || expectedBottom > bottom - 1)
            throw new InvalidOperationException("STEP_ORACLE_EXPECTED_OUTSIDE_ROI");

        int intersection = 0, union = 0, actualCount = 0, expectedCount = 0;
        int minX = width, minY = height, maxX = -1, maxY = -1;
        for (int y = top; y < bottom; y++)
        for (int x = left; x < rightEdge; x++)
        {
            int i = (y * width + x) * 4;
            int b = buffer[i], g = buffer[i + 1], r = buffer[i + 2];
            bool actual = b >= 45 && b > g + 30 && b > r + 30;
            bool predicted = Contains(hull, new P2(x + 0.5, y + 0.5));
            if (actual)
            {
                actualCount++;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
            if (predicted) expectedCount++;
            if (actual && predicted) intersection++;
            if (actual || predicted) union++;
        }
        if (actualCount == 0 || expectedCount == 0 || union == 0)
            throw new InvalidOperationException("STEP_ORACLE_EMPTY_MASK");
        double iou = (double)intersection / union;
        double boundsError = Math.Max(
            Math.Max(Math.Abs(minX + 0.5 - expectedLeft), Math.Abs(maxX + 0.5 - expectedRight)),
            Math.Max(Math.Abs(minY + 0.5 - expectedTop), Math.Abs(maxY + 0.5 - expectedBottom)));
        return new Metrics(iou, boundsError, actualCount, expectedCount, intersection, union,
            new[] { minX, minY, maxX, maxY },
            new[] { expectedLeft, expectedTop, expectedRight, expectedBottom },
            iou >= MinimumIoU && boundsError <= MaxBoundsError);
    }

    private static double Cross(P2 origin, P2 a, P2 b) =>
        (a.X - origin.X) * (b.Y - origin.Y) - (a.Y - origin.Y) * (b.X - origin.X);

    private static List<P2> ConvexHull(List<P2> points)
    {
        var ordered = points.OrderBy(p => p.X).ThenBy(p => p.Y).ToArray();
        var lower = new List<P2>();
        var upper = new List<P2>();
        foreach (var point in ordered) Append(lower, point);
        foreach (var point in ordered.Reverse()) Append(upper, point);
        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        lower.AddRange(upper);
        if (lower.Count < 3) throw new InvalidOperationException("STEP_ORACLE_DEGENERATE_HULL");
        return lower;

        static void Append(List<P2> chain, P2 point)
        {
            while (chain.Count >= 2 && Cross(chain[^2], chain[^1], point) <= 0)
                chain.RemoveAt(chain.Count - 1);
            chain.Add(point);
        }
    }

    private static bool Contains(List<P2> polygon, P2 p)
    {
        for (int i = 0; i < polygon.Count; i++)
            if (Cross(polygon[i], polygon[(i + 1) % polygon.Count], p) < 0) return false;
        return true;
    }

    private readonly record struct P2(double X, double Y);
    private sealed record Metrics(double IoU, double MaxBoundsErrorPx,
        int ActualPixels, int ExpectedPixels, int Intersection, int Union,
        int[] ActualBounds, double[] ExpectedBounds, bool Matches);
}
