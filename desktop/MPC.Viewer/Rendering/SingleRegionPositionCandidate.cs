using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MPC.Mesh.Contract;

namespace MPC.Viewer.Rendering;

internal readonly record struct RegionalLocalPosition(float X, float Y, float Z);

// CPU candidate only. Source triangles, normals and face associations are not copied,
// recomputed or changed. This is not admission or a GPU-ready geometry object.
internal sealed class SingleRegionPositionCandidate
{
    private const double ComponentLimit = 1e-5;
    private readonly ReadOnlyCollection<RegionalLocalPosition> positions;

    internal RegionalCoordinatePlan Plan { get; }
    internal IReadOnlyList<RegionalLocalPosition> Positions => positions;

    private SingleRegionPositionCandidate(RegionalCoordinatePlan plan, RegionalLocalPosition[] ownedPositions)
    {
        Plan = plan;
        positions = Array.AsReadOnly(ownedPositions);
    }

    internal static SingleRegionPositionCandidate Create(MeshSnapshot source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var lo = source.Bounds.Minimum;
        var hi = source.Bounds.Maximum;
        // Half each endpoint before adding: avoids overflow in min+max or max-min.
        var origin = new MeshPoint(Midpoint(lo.X,hi.X),Midpoint(lo.Y,hi.Y),Midpoint(lo.Z,hi.Z));
        var triangles = new int[source.TriangleCount];
        for (int i=0;i<triangles.Length;i++)
            triangles[i]=i;
        var plan = new RegionalCoordinatePlan(source,[new(origin,triangles)]);

        var local = new RegionalLocalPosition[source.Positions.Count];
        for (int i=0;i<local.Length;i++)
        {
            var p=source.Positions[i];
            local[i]=new(ConvertComponent(p.X,origin.X),ConvertComponent(p.Y,origin.Y),ConvertComponent(p.Z,origin.Z));
        }
        return new(plan,local);
    }

    private static double Midpoint(double a,double b) => a*0.5+b*0.5;

    internal static float ConvertComponent(double value,double origin)
    {
        double relative=value-origin;
        float converted=(float)relative;
        if (!double.IsFinite(relative) || !float.IsFinite(converted))
            throw new InvalidOperationException("REGION_POSITION_PRECISION");

        // Conservative bound for subtraction rounding plus float quantization.
        // Full neighbouring binary64 spacing bounds round-to-nearest subtraction;
        // upward rounding of nonnegative terms avoids understating the sum.
        double spacing=Math.Max(Math.BitIncrement(relative)-relative,relative-Math.BitDecrement(relative));
        double quantization=Math.BitIncrement(Math.Abs((double)converted-relative));
        double bound=Math.BitIncrement(spacing+quantization);
        if (!double.IsFinite(bound) || bound>ComponentLimit)
            throw new InvalidOperationException("REGION_POSITION_PRECISION");
        return converted;
    }
}
