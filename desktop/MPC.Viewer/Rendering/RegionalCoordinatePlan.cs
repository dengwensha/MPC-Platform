using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using MPC.Mesh.Contract;

namespace MPC.Viewer.Rendering;

// A proposed render-only partition, not verified geometry or publication authority.
// In this first contract a whole source triangle belongs to exactly one region.
internal sealed class RegionalCoordinateRegion
{
    private readonly ReadOnlyCollection<int> triangleOrdinals;

    internal MeshPoint Origin { get; }
    internal IReadOnlyList<int> TriangleOrdinals => triangleOrdinals;

    internal RegionalCoordinateRegion(MeshPoint origin, ReadOnlySpan<int> ordinals)
    {
        if (!double.IsFinite(origin.X) || !double.IsFinite(origin.Y) || !double.IsFinite(origin.Z))
            throw new ArgumentException("REGION_ORIGIN", nameof(origin));
        if (ordinals.IsEmpty || ordinals.Length > MeshSnapshot.DensePrototypeMaxTriangles)
            throw new ArgumentException("REGION_TRIANGLE_COUNT", nameof(ordinals));

        var copy = ordinals.ToArray();
        int previous = -1;
        foreach (int ordinal in copy)
        {
            if (ordinal <= previous)
                throw new ArgumentException("REGION_TRIANGLE_ORDER", nameof(ordinals));
            previous = ordinal;
        }
        Origin = origin;
        triangleOrdinals = Array.AsReadOnly(copy);
    }
}

// Keeps the exact immutable source snapshot. No converted vertices, independent
// geometry proof, GPU matrices, or changed source/content/binding hashes exist here.
internal sealed class RegionalCoordinatePlan
{
    internal const int SchemaVersion = 1;
    private readonly ReadOnlyCollection<RegionalCoordinateRegion> regions;

    internal MeshSnapshot Source { get; }
    internal IReadOnlyList<RegionalCoordinateRegion> Regions => regions;

    internal RegionalCoordinatePlan(MeshSnapshot source, ReadOnlySpan<RegionalCoordinateRegion> partitions)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Unit != MeshLengthUnit.Millimetre ||
            source.Frame != MeshCoordinateFrame.RightHandedZUp ||
            source.Normals.Count != source.Positions.Count ||
            source.FaceIndices.Count != source.TriangleCount)
            throw new ArgumentException("REGION_SOURCE_LAYOUT", nameof(source));
        if (partitions.IsEmpty || partitions.Length > source.TriangleCount)
            throw new ArgumentException("REGION_COUNT", nameof(partitions));

        var copy = partitions.ToArray();
        var assigned = new bool[source.TriangleCount];
        int previousFirst = -1;
        int count = 0;

        foreach (var region in copy)
        {
            if (region is null)
                throw new ArgumentException("REGION_NULL", nameof(partitions));
            int first = region.TriangleOrdinals[0];
            if (first <= previousFirst)
                throw new ArgumentException("REGION_ORDER", nameof(partitions));
            previousFirst = first;

            foreach (int ordinal in region.TriangleOrdinals)
            {
                if ((uint)ordinal >= (uint)source.TriangleCount)
                    throw new ArgumentException("REGION_TRIANGLE_RANGE", nameof(partitions));
                if (assigned[ordinal])
                    throw new ArgumentException("REGION_TRIANGLE_DUPLICATE", nameof(partitions));
                assigned[ordinal] = true;
                count++;
            }
        }
        if (count != source.TriangleCount)
            throw new ArgumentException("REGION_TRIANGLE_COVERAGE", nameof(partitions));

        Source = source;
        regions = Array.AsReadOnly(copy);
    }
}
