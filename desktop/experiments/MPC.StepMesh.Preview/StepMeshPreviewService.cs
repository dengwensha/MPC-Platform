using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;

namespace MPC.StepMesh.Preview;

public sealed record StepMeshFaceLink(int Ordinal, Guid CanonicalFaceId, string SourceFaceId);

public sealed class StepMeshPreview
{
    public MeshSnapshot Mesh { get; }
    public string SourceSha256 { get; }
    public string SourceRoot { get; }
    public IReadOnlyList<StepMeshFaceLink> Faces { get; }

    internal StepMeshPreview(MeshSnapshot mesh, StepCanonicalGeometryPreview geometry,
        StepMeshFaceLink[] faces)
    {
        Mesh = mesh;
        SourceSha256 = geometry.Fingerprint;
        SourceRoot = geometry.Root;
        Faces = Array.AsReadOnly(faces);
    }
}

public sealed class StepMeshPreviewResult
{
    public bool Succeeded => Preview is not null;
    public StepMeshPreview? Preview { get; }
    public string? DiagnosticCode { get; }

    internal StepMeshPreviewResult(StepMeshPreview preview) => Preview = preview;
    internal StepMeshPreviewResult(string diagnosticCode) => DiagnosticCode = diagnosticCode;
}

/// <summary>Isolated prototype producer, no filesystem, graphics or test dependency.
/// Only guarded mm/rad single solids and bounded convex planar triangle/quad shells.
/// No general tessellation, healing, hard resource limit or product import verdict.
/// Cancellation between stages only; unknown failures propagate.</summary>
public static class StepMeshPreviewService
{
    /// <summary>Capture from the caller-owned readable stream, starting at its
    /// current position, up to MaxCaptureBytes + one overflow sentinel.
    /// Does not seek, inspect Length, close the stream, or open files.
    /// Synchronous; cancellation is checked between reads, not inside a blocked
    /// read or parser. Call off the UI thread. I/O and resource failures propagate.
    /// The caller must provide an exclusive, stable stream during capture.</summary>
    public static StepMeshPreviewResult CreateFromStream(Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (!source.CanRead)
            throw new ArgumentException("MESH_CAPTURE_UNREADABLE", nameof(source));

        const int limit = StepCanonicalGeometryPreviewService.MaxCaptureBytes;
        var buffer = new byte[limit + 1];
        int count = 0;
        while (count < buffer.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = source.Read(buffer, count, Math.Min(8192, buffer.Length - count));
            cancellationToken.ThrowIfCancellationRequested();
            if (read == 0)
                break;
            count += read;
        }
        if (count > limit)
            return new StepMeshPreviewResult("GEOMETRY_CAPTURE_SIZE");

        return Create(buffer.AsSpan(0, count), cancellationToken);
    }

    public static StepMeshPreviewResult Create(ReadOnlySpan<byte> captured,
        CancellationToken cancellationToken = default)
    {
        var imported = StepCanonicalGeometryPreviewService.ImportCaptured(captured, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (imported.Geometry is not { } geometry)
            return new StepMeshPreviewResult(imported.DiagnosticCode!);

        SolidMeshResult produced;
        try
        {
            produced = PlanarSolidTessellator.Create(geometry.Assembly.Solid, Guid.NewGuid());
        }
        catch (ArgumentException ex) when (IsKnownTessellationRejection(ex))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new StepMeshPreviewResult("MESH_UNSUPPORTED_PLANAR_SOLID");
        }
        cancellationToken.ThrowIfCancellationRequested();

        // Guarded canonical service has already established exact face coverage.
        // Recheck the binding at the producer boundary; invariant failures propagate.
        var sourceById = geometry.SourceFaces.ToDictionary(pair => pair.Value.Id, pair => pair.Key);
        if (sourceById.Count != produced.CanonicalFaceIds.Count ||
            produced.CanonicalFaceIds.Distinct().Count() != sourceById.Count)
            throw new InvalidOperationException("MESH_FACE_COVERAGE");
        var links = produced.CanonicalFaceIds.Select((id, ordinal) =>
            new StepMeshFaceLink(ordinal, id, sourceById[id])).ToArray();

        var raw = produced.Mesh;
        if (raw.Unit != MeshLengthUnit.UnitlessSynthetic)
            throw new InvalidOperationException("MESH_UNEXPECTED_UNIT");
        // No coordinate conversion: only bind mm after the actual admission guard.
        var mesh = new MeshSnapshot(raw.Revision, MeshLengthUnit.Millimetre, raw.Frame,
            raw.Positions.ToArray(), raw.TriangleIndices.ToArray(),
            raw.Normals.ToArray(), raw.FaceIndices.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        return new StepMeshPreviewResult(new StepMeshPreview(mesh, geometry, links));
    }

    private static bool IsKnownTessellationRejection(ArgumentException exception) =>
        exception.GetType() == typeof(ArgumentException) && exception.Message is
            "PLANAR_ORIENTATION" or "PLANAR_SURFACE" or "PLANAR_HOLES" or
            "PLANAR_EDGE_COUNT" or "PLANAR_EDGE_CURVE" or "PLANAR_COORDINATE" or
            "PLANAR_DUPLICATE" or "PLANAR_COPLANAR" or "PLANAR_EDGE_GEOMETRY" or
            "PLANAR_CONVEX_OR_WINDING" or "PLANAR_TRIANGLE" or
            "SOLID_INNER_SHELL" or "SOLID_FACE_COUNT" or "SOLID_DUPLICATE_FACE" or
            "SOLID_OPEN_SHELL" or "SOLID_MESH_CAP" or "SOLID_EDGE_INCIDENCE" or
            "SOLID_DISCONNECTED" or "SOLID_COINCIDENT_VERTEX" or "SOLID_OUTWARD" or
            "SOLID_NONCONVEX";
}
