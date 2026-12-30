using System;
using System.Numerics;
using HelixToolkit;
using HelixToolkit.SharpDX;
using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;

namespace MPC.Renderer.Probe;

// Prototype mesh conversion only: accepts neutral snapshots, never fixture evidence.
// No tessellation, rescaling or healing. The regional candidate route is not active Viewer admission.
internal static class NeutralMeshAdapter
{
    internal static MeshGeometry3D Convert(MeshSnapshot snapshot, out double maxError)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Unit == MeshLengthUnit.Millimetre && snapshot.Normals.Count == snapshot.Positions.Count)
        {
            var provenance = snapshot.Provenance ??
                throw new InvalidOperationException("STEP_ADAPTER_PROVENANCE_REQUIRED");
            return ConvertMillimetre(snapshot, provenance.NormalPolicy, provenance.SurfaceDeviationPolicy, out maxError);
        }
        maxError = 0;
        return ConvertSynthetic(snapshot);
    }

    // Schema 2 is a separate, explicit declaration. Caller owns request/source binding
    // and independent geometry audit. Never relabel v2 as v1 or accept mixed metadata.
    internal static MeshGeometry3D ConvertParametric(MeshSnapshot snapshot, ParametricMeshProvenance declaration,
        out double maxError)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(declaration);
        if (snapshot.Provenance is not null)
            throw new InvalidOperationException("STEP_ADAPTER_PROVENANCE_CONFLICT");
        if (snapshot.Unit != MeshLengthUnit.Millimetre || snapshot.Normals.Count != snapshot.Positions.Count)
            throw new InvalidOperationException("MESH_ADAPTER_UNSUPPORTED_INPUT");
        return ConvertMillimetre(snapshot, declaration.NormalPolicy, declaration.SurfaceDeviationPolicy, out maxError,
            declaration.RequestedProfile.MaximumFacetNormalDeviationRadians);
    }

    // Only for independently audited operation-4 cone publication. An absent
    // angular budget is not an implicit smoothness threshold. Retain positive
    // winding and strict planar checks, plus original/rounded explicit angles.
    internal static MeshGeometry3D ConvertAuditedCone(MeshSnapshot snapshot, ParametricMeshProfile profile,
        out double maxError)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(profile);
        if (snapshot.Provenance is not null)
            throw new InvalidOperationException("STEP_ADAPTER_PROVENANCE_CONFLICT");
        if (snapshot.Unit != MeshLengthUnit.Millimetre || snapshot.Normals.Count != snapshot.Positions.Count)
            throw new InvalidOperationException("MESH_ADAPTER_UNSUPPORTED_INPUT");
        return ConvertMillimetre(snapshot, MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal,
            out maxError, profile.MaximumFacetNormalDeviationRadians, auditedCone: true);
    }

    // Qualification-only route consumes the exact immutable CPU candidate.
    // Never adds the model origin back to Float32 positions. The existing
    // policy gates run on the original source and actual local render buffers.
    internal static MeshGeometry3D ConvertRegionalCandidate(SingleRegionPositionCandidate candidate,
        ParametricMeshProvenance? declaration = null, ParametricMeshProfile? auditedConeProfile = null)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var source = candidate.Plan.Source;
        if (declaration is not null && auditedConeProfile is not null ||
            source.Provenance is not null && (declaration is not null || auditedConeProfile is not null))
            throw new InvalidOperationException("STEP_ADAPTER_PROVENANCE_CONFLICT");
        if (auditedConeProfile is not null)
            return ConvertMillimetre(source, MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal,
                out _, auditedConeProfile.MaximumFacetNormalDeviationRadians, auditedCone: true, regional: candidate);
        if (declaration is not null)
            return ConvertMillimetre(source, declaration.NormalPolicy, declaration.SurfaceDeviationPolicy,
                out _, declaration.RequestedProfile.MaximumFacetNormalDeviationRadians, regional: candidate);
        var provenance = source.Provenance ??
            throw new InvalidOperationException("STEP_ADAPTER_PROVENANCE_REQUIRED");
        return ConvertMillimetre(source, provenance.NormalPolicy, provenance.SurfaceDeviationPolicy,
            out _, regional: candidate);
    }

    private static MeshGeometry3D ConvertSynthetic(MeshSnapshot snapshot)
    {
        if (snapshot.Unit != MeshLengthUnit.UnitlessSynthetic || snapshot.Normals.Count != 0)
            throw new InvalidOperationException("MESH_ADAPTER_UNSUPPORTED_INPUT");

        // Preserve source triangle order and outward winding. Duplicate positions
        // at triangle boundaries to retain flat normals, without mutating the snapshot.
        int count = snapshot.TriangleIndices.Count;
        var positions = new Vector3Collection(count);
        var indices = new IntCollection(count);
        var normals = new Vector3Collection(count);
        for (int i = 0; i < count; i += 3)
        {
            Vector3 a = ConvertPoint(snapshot.Positions[snapshot.TriangleIndices[i]]);
            Vector3 b = ConvertPoint(snapshot.Positions[snapshot.TriangleIndices[i + 1]]);
            Vector3 c = ConvertPoint(snapshot.Positions[snapshot.TriangleIndices[i + 2]]);
            Vector3 cross = Vector3.Cross(b - a, c - a);
            float length = cross.Length();
            if (!float.IsFinite(length) || length == 0)
                throw new InvalidOperationException("MESH_ADAPTER_INVALID_NORMAL");

            Vector3 normal = cross / length;
            positions.Add(a);
            positions.Add(b);
            positions.Add(c);
            for (int j = 0; j < 3; j++)
            {
                indices.Add(i + j);
                normals.Add(normal);
            }
        }

        return new MeshGeometry3D
        {
            Positions = positions,
            Indices = indices,
            Normals = normals
        };
    }

    // Millimetre meshes: preserve indices and supplied flat or smooth vertex normals.
    private static MeshGeometry3D ConvertMillimetre(MeshSnapshot snapshot, MeshNormalPolicy normalPolicy,
        MeshSurfaceDeviationPolicy deviationPolicy, out double maxError, double? explicitAngle = null, bool auditedCone = false,
        SingleRegionPositionCandidate? regional = null)
    {
        // This prototype accepts curved smooth profiles only when explicitly declared.
        // Planar-only profiles cannot opt into a relaxed winding threshold.
        if (normalPolicy == MeshNormalPolicy.Smooth &&
            deviationPolicy != MeshSurfaceDeviationPolicy.BoundedChordal)
            throw new InvalidOperationException("STEP_ADAPTER_NORMAL_POLICY");
        var positions = new Vector3Collection(snapshot.Positions.Count);
        var normals = new Vector3Collection(snapshot.Normals.Count);
        var indices = new IntCollection(snapshot.TriangleIndices.Count);
        double error = 0;
        if (regional is null)
        {
            foreach (var p in snapshot.Positions)
                positions.Add(new Vector3(BoundedSingle(p.X, ref error), BoundedSingle(p.Y, ref error),
                    BoundedSingle(p.Z, ref error)));
        }
        else
        {
            if (!ReferenceEquals(regional.Plan.Source, snapshot) || regional.Positions.Count != snapshot.Positions.Count)
                throw new InvalidOperationException("REGION_ADAPTER_SOURCE");
            // S03A already checked the source-relative error; qualification
            // independently audits these actual buffers. The legacy error output
            // is not used on this route (local floats are not world positions).
            foreach (var p in regional.Positions)
                positions.Add(new Vector3(p.X, p.Y, p.Z));
        }
        foreach (var n in snapshot.Normals)
        {
            // Normal components are dimensionless; never add them to the mm error.
            var normal = new Vector3((float)n.X, (float)n.Y, (float)n.Z);
            if (!float.IsFinite(normal.LengthSquared()) ||
                Math.Abs(normal.LengthSquared() - 1f) > 1e-6f)
                throw new InvalidOperationException("STEP_ADAPTER_INVALID_NORMAL");
            normals.Add(normal);
        }
        foreach (int i in snapshot.TriangleIndices)
            indices.Add(i);
        for (int i = 0; i < indices.Count; i += 3)
        {
            int a = indices[i], b = indices[i+1], c = indices[i+2];
            var cross = Vector3.Cross(positions[b]-positions[a], positions[c]-positions[a]);
            float length = cross.Length();
            if (!float.IsFinite(length) || length == 0)
                throw new InvalidOperationException("STEP_ADAPTER_FLOAT_WINDING");

            // A flat declaration requires identical source normals, before float rounding.
            // On smooth profiles, even the flat rendered facets (e.g. cylinder caps)
            // retain the strict threshold. No normal recomputation or implicit relaxation.
            bool declaredFlat = normalPolicy == MeshNormalPolicy.Flat;
            if (declaredFlat && (snapshot.Normals[a] != snapshot.Normals[b] ||
                snapshot.Normals[a] != snapshot.Normals[c]))
                throw new InvalidOperationException("STEP_ADAPTER_NORMAL_POLICY");
            var geometric = cross / length;
            bool renderedFlat = normals[a] == normals[b] && normals[a] == normals[c];
            // Legacy and angle-absent v2 retain the existing conservative admission gate.
            // An explicit v2 angle may govern only non-flat facets; caps keep the old
            // strict dot check AND must satisfy the explicit limit.
            if ((!auditedCone && explicitAngle is null) || declaredFlat || renderedFlat)
            {
                float minDot = declaredFlat || renderedFlat ? 0.999999f : 0.9995f;
                if (!(Vector3.Dot(geometric, normals[a]) >= minDot) ||
                    !(Vector3.Dot(geometric, normals[b]) >= minDot) ||
                    !(Vector3.Dot(geometric, normals[c]) >= minDot))
                    throw new InvalidOperationException("STEP_ADAPTER_FLOAT_WINDING");
            }
            if (auditedCone)
            {
                // The source audit has already measured actual cone normals.
                // Float conversion must not reverse any source/rounded winding.
                var sourceCross = FacetCross(snapshot.Positions[a], snapshot.Positions[b], snapshot.Positions[c]);
                var renderCross = FacetCross(ToPoint(positions[a]), ToPoint(positions[b]), ToPoint(positions[c]));
                for (int k = i; k < i + 3; k++)
                {
                    int index = indices[k];
                    if (!PositiveDot(sourceCross, snapshot.Normals[index]) ||
                        !PositiveDot(renderCross, ToPoint(normals[index])))
                        throw new InvalidOperationException("STEP_ADAPTER_FLOAT_WINDING");
                }
            }
            if (explicitAngle is double limit)
            {
                // Check original and rounded buffers: conversion may neither hide a
                // source violation nor create a new one. No angle slack or recomputation.
                var sourceCross = FacetCross(snapshot.Positions[a], snapshot.Positions[b], snapshot.Positions[c]);
                var renderCross = FacetCross(ToPoint(positions[a]), ToPoint(positions[b]), ToPoint(positions[c]));
                for (int k = i; k < i + 3; k++)
                {
                    int index = indices[k];
                    if (!WithinAngle(sourceCross, snapshot.Normals[index], limit) ||
                        !WithinAngle(renderCross, ToPoint(normals[index]), limit))
                        throw new InvalidOperationException("STEP_ADAPTER_FLOAT_WINDING");
                }
            }
        }
        maxError = error;
        return new MeshGeometry3D { Positions = positions, Indices = indices, Normals = normals };
    }

    private static MeshPoint ToPoint(Vector3 point) => new(point.X, point.Y, point.Z);
    private static MeshPoint Subtract(MeshPoint a, MeshPoint b) => new(a.X-b.X, a.Y-b.Y, a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y, a.Z*b.X-a.X*b.Z, a.X*b.Y-a.Y*b.X);
    private static MeshPoint FacetCross(MeshPoint a, MeshPoint b, MeshPoint c) =>
        Cross(Subtract(b,a), Subtract(c,a));

    // atan2 is well conditioned at small angles and checks orientation without
    // relying on a float dot product rounding to 1. Both vectors need not be unit.
    private static bool PositiveDot(MeshPoint facet, MeshPoint normal)
    {
        double dot = facet.X*normal.X + facet.Y*normal.Y + facet.Z*normal.Z;
        return double.IsFinite(dot) && dot > 0;
    }

    private static bool WithinAngle(MeshPoint facet, MeshPoint normal, double limit)
    {
        double dot = facet.X*normal.X + facet.Y*normal.Y + facet.Z*normal.Z;
        if (!double.IsFinite(dot) || dot <= 0) return false;
        var cross = Cross(facet, normal);
        double magnitude = Math.Sqrt(cross.X*cross.X + cross.Y*cross.Y + cross.Z*cross.Z);
        return double.IsFinite(magnitude) && Math.Atan2(magnitude, dot) <= limit;
    }

    private static float BoundedSingle(double value, ref double maxError)
    {
        float converted = (float)value;
        double error = Math.Abs((double)converted - value);
        if (!float.IsFinite(converted) || error > 1e-5)
            throw new InvalidOperationException("STEP_ADAPTER_PRECISION");
        maxError = Math.Max(maxError, error);
        return converted;
    }

    private static Vector3 ConvertPoint(MeshPoint p) =>
        new(ExactSingle(p.X), ExactSingle(p.Y), ExactSingle(p.Z));

    private static float ExactSingle(double value)
    {
        float converted = (float)value;
        if (!float.IsFinite(converted) || (double)converted != value)
            throw new InvalidOperationException("MESH_ADAPTER_PRECISION");
        return converted;
    }
}
