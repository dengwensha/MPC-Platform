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
/// Default path: guarded mm/rad single solids and bounded convex planar triangle/quad shells.
/// Separate opt-in headless planar shell experiment; no geometric validity, healing,
/// hard resource limit or product import verdict.
/// Cancellation between stages only; unknown failures propagate.</summary>
public static class StepMeshPreviewService
{
    // Only the verified fixture bytes may enter the nonconvex Viewer route.
    // This is a prototype allowlist, not general shape admission.
    public const string ReviewedPocketSourceFingerprint = "F1A8A662CCC67DE88A5EF9BAE4A01B5B15FFB5D9CCB6A3E4DE1CC677A6E42049";
    public const string ReviewedIslandsSourceFingerprint = "B54769A3969B6FFD9EF582F1C0791C682561300CF79C15F4883095CD2A065CD4";
    public const string ReviewedCylinderSourceFingerprint = "A78EBDD2613C4E9D7897B0FAA60061D0B8212BC685CE4480D9963C267E3D4E65";
    public const string ReviewedSphereSourceFingerprint = "AB1155D291C0C0284B76F80077471C44DB33DD3A593034DD036041A0525C0193";
    /// <summary>Capture from the caller-owned readable stream, starting at its
    /// current position, up to MaxCaptureBytes + one overflow sentinel.
    /// Does not seek, inspect Length, close the stream, or open files.
    /// Synchronous; cancellation is checked between reads, not inside a blocked
    /// read or parser. Call off the UI thread. I/O and resource failures propagate.
    /// The caller must provide an exclusive, stable stream during capture.</summary>
    public static StepMeshPreviewResult CreateFromStream(Stream source,
        CancellationToken cancellationToken = default) =>
        Capture(source, allowReviewedFixtures: false, cancellationToken);

    // Same bounded capture and canonical import. Only exact verified
    // fixture fingerprints enable their audited planar, cylinder or sphere producers.
    public static StepMeshPreviewResult CreateViewerFromStream(Stream source,
        CancellationToken cancellationToken = default) =>
        Capture(source, allowReviewedFixtures: true, cancellationToken);

    private static StepMeshPreviewResult Capture(Stream source, bool allowReviewedFixtures,
        CancellationToken cancellationToken)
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

        return CreateCore(buffer.AsSpan(0, count), useGeneralPlanar: false, cancellationToken, allowReviewedFixtures);
    }

    public static StepMeshPreviewResult Create(ReadOnlySpan<byte> captured,
        CancellationToken cancellationToken = default)
    {
        return CreateCore(captured, useGeneralPlanar: false, cancellationToken);
    }

    /// <summary>Explicit headless experiment for already controlled fixtures.
    /// Not a general geometric validity verdict and not the Viewer path.
    /// Uses the same guarded canonical import and source coverage binding.</summary>
    public static StepMeshPreviewResult CreateGeneralPlanarForProbe(ReadOnlySpan<byte> captured,
        CancellationToken cancellationToken = default) =>
        CreateCore(captured, useGeneralPlanar: true, cancellationToken);

    /// <summary>Headless exact orthogonal experiment. Same canonical import and
    /// topology/face checks followed by an independent geometric grid audit.
    /// Not a Viewer admission route or general B-Rep validity verdict.</summary>
    public static StepMeshPreviewResult CreateOrthogonalForProbe(ReadOnlySpan<byte> captured,
        CancellationToken cancellationToken = default) =>
        CreateCore(captured, useGeneralPlanar: true, cancellationToken, requireOrthogonalAudit: true);

    /// <summary>Explicit headless right-cylinder experiment, not Viewer admission.</summary>
    public static StepMeshPreviewResult CreateCylinderForProbe(ReadOnlySpan<byte> captured,
        CancellationToken cancellationToken = default) =>
        CreateCore(captured, useGeneralPlanar: false, cancellationToken, useCylinder: true);

    /// <summary>Bounded headless sphere experiment. Not a Viewer admission route.</summary>
    public static StepMeshPreviewResult CreateSphereForProbe(ReadOnlySpan<byte> captured,
        CancellationToken cancellationToken = default) =>
        CreateCore(captured, useGeneralPlanar: false, cancellationToken, useSphere: true);

    private static StepMeshPreviewResult CreateCore(ReadOnlySpan<byte> captured,
        bool useGeneralPlanar, CancellationToken cancellationToken, bool allowReviewedFixtures = false,
        bool requireOrthogonalAudit = false, bool useCylinder = false, bool useSphere = false)
    {
        var imported = StepCanonicalGeometryPreviewService.ImportCaptured(captured, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (imported.Geometry is not { } geometry)
            return new StepMeshPreviewResult(imported.DiagnosticCode!);

        bool reviewed = allowReviewedFixtures &&
            (string.Equals(geometry.Fingerprint, ReviewedPocketSourceFingerprint, StringComparison.Ordinal) ||
             string.Equals(geometry.Fingerprint, ReviewedIslandsSourceFingerprint, StringComparison.Ordinal));
        useGeneralPlanar |= reviewed;
        requireOrthogonalAudit |= reviewed;
        useCylinder |= allowReviewedFixtures && string.Equals(geometry.Fingerprint, ReviewedCylinderSourceFingerprint, StringComparison.Ordinal);
        useSphere |= allowReviewedFixtures && string.Equals(geometry.Fingerprint, ReviewedSphereSourceFingerprint, StringComparison.Ordinal);

        SolidMeshResult produced;
        try
        {
            produced = useSphere
                ? CanonicalSphereSolidTessellator.Create(geometry.Assembly.Solid, Guid.NewGuid(), cancellationToken)
                : useCylinder
                ? CanonicalCylinderSolidTessellator.Create(geometry.Assembly.Solid, Guid.NewGuid(), cancellationToken)
                : useGeneralPlanar
                    ? CanonicalPlanarSolidTessellator.Create(geometry.Assembly.Solid, Guid.NewGuid(), cancellationToken)
                    : PlanarSolidTessellator.Create(geometry.Assembly.Solid, Guid.NewGuid());
            if (requireOrthogonalAudit)
                CanonicalPlanarSolidTessellator.VerifyOrthogonal(geometry.Assembly.Solid, produced.Mesh, cancellationToken);
        }
        catch (ArgumentException ex) when (useSphere ? IsKnownSphereRejection(ex) : useCylinder ? IsKnownCylinderRejection(ex) :
            useGeneralPlanar ? IsKnownGeneralPlanarRejection(ex) || (requireOrthogonalAudit && IsKnownOrthogonalRejection(ex))
            : IsKnownTessellationRejection(ex))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new StepMeshPreviewResult(useSphere ? "MESH_UNSUPPORTED_SPHERE_SOLID" :
                useCylinder ? "MESH_UNSUPPORTED_CYLINDER_SOLID" :
                requireOrthogonalAudit ? "MESH_UNSUPPORTED_ORTHOGONAL_SOLID"
                : useGeneralPlanar ? "MESH_UNSUPPORTED_GENERAL_PLANAR_SOLID" : "MESH_UNSUPPORTED_PLANAR_SOLID");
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
        // The chosen and completed route supplies the immutable producer declaration.
        // Planar profiles do not assert zero geometric error. Curved profiles reuse
        // the producer's existing millimetre chord/surface budget, not a new tolerance.
        MeshProvenance provenance = useSphere
            ? new("mpc.sphere", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal,
                CanonicalSphereSolidTessellator.SurfaceTolerance)
            : useCylinder
                ? new("mpc.cylinder", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal,
                    CanonicalCylinderSolidTessellator.ChordTolerance)
                : new(requireOrthogonalAudit ? "mpc.planar.orthogonal" : useGeneralPlanar ? "mpc.planar.contour" : "mpc.planar.legacy",
                    "1", MeshNormalPolicy.Flat, MeshSurfaceDeviationPolicy.PlanarNotApplicable);
        // No coordinate conversion: only bind mm after the actual admission guard.
        var mesh = useSphere
            ? MeshSnapshot.CreateDensePrototype(raw.Revision, MeshLengthUnit.Millimetre, raw.Frame,
                raw.Positions.ToArray(), raw.TriangleIndices.ToArray(), raw.Normals.ToArray(), raw.FaceIndices.ToArray(), provenance)
            : new MeshSnapshot(raw.Revision, MeshLengthUnit.Millimetre, raw.Frame,
                raw.Positions.ToArray(), raw.TriangleIndices.ToArray(), raw.Normals.ToArray(), raw.FaceIndices.ToArray(), provenance);
        cancellationToken.ThrowIfCancellationRequested();
        return new StepMeshPreviewResult(new StepMeshPreview(mesh, geometry, links));
    }

    private static bool IsKnownGeneralPlanarRejection(ArgumentException exception) =>
        exception.GetType() == typeof(ArgumentException) && exception.Message is
            "GENERAL3D_INNER_SHELL" or "GENERAL3D_FACE_COUNT" or "GENERAL3D_OPEN_SHELL" or
            "GENERAL3D_DUPLICATE_FACE" or "GENERAL3D_MESH_CAP" or "GENERAL3D_COINCIDENT_VERTEX" or
            "GENERAL3D_EDGE_INCIDENCE" or "GENERAL3D_DISCONNECTED" or "GENERAL3D_VERTEX_LINK" or
            "GENERAL3D_OUTWARD" or
            "FACE3D_ORIENTATION" or "FACE3D_SURFACE" or "FACE3D_HOLE_CAP" or
            "FACE3D_VERTEX_CAP" or "FACE3D_COORDINATE" or "FACE3D_EDGE_CURVE" or
            "FACE3D_DUPLICATE" or "FACE3D_COPLANAR" or "FACE3D_EDGE_GEOMETRY" or
            "FACE3D_WINDING" or "FACE3D_TRIANGLE" or "FACE3D_COVERAGE" or
            "CONTOUR_BUDGET" or "CONTOUR_COORDINATE" or "CONTOUR_SCALE" or
            "CONTOUR_COLLINEAR_TURN" or "CONTOUR_DUPLICATE" or "CONTOUR_INTERSECTION" or
            "CONTOUR_HOLE_OUTSIDE" or "CONTOUR_HOLE_OVERLAP" or "CONTOUR_AREA" or "CONTOUR_INCOMPLETE" or
            "CONTOUR_INCIDENCE" or "CONTOUR_COVERAGE";

    private static bool IsKnownOrthogonalRejection(ArgumentException exception) =>
        exception.GetType() == typeof(ArgumentException) && exception.Message is
            "ORTHO_FACE_CAP" or "ORTHO_SURFACE" or "ORTHO_AXIS" or "ORTHO_FACE_SCOPE" or
            "ORTHO_VERTEX_CAP" or "ORTHO_BOUNDARY" or "ORTHO_EDGE_AXIS" or "ORTHO_COORDINATE" or
            "ORTHO_GRID_CAP" or "ORTHO_GRID_DIMENSION" or "ORTHO_LEVEL_SEPARATION" or "ORTHO_PATCH_CAP" or
            "ORTHO_COPLANAR_OVERLAP" or "ORTHO_FACE_COVERAGE" or "ORTHO_EMPTY_GRID" or
            "ORTHO_GRID_EDGE_INCIDENCE" or "ORTHO_GRID_VERTEX_LINK" or "ORTHO_GRID_DISCONNECTED" or
            "ORTHO_OUTWARD";

    private static bool IsKnownSphereRejection(ArgumentException exception) =>
        exception.GetType() == typeof(ArgumentException) && exception.Message is
            "SPHERE_SOLID_SCOPE" or "SPHERE_SOLID_CAP" or "SPHERE_SOLID_RADIUS" or "SPHERE_SOLID_WINDING" or
            "SPHERE_SOLID_DEVIATION" or "SPHERE_SOLID_CLOSURE" or "SPHERE_SOLID_MEASURE" or
            "SPHERE_SEAM_SCOPE" or "SPHERE_SEAM_SURFACE" or "SPHERE_SEAM_INCIDENCE" or
            "SPHERE_SEAM_CIRCLE" or "SPHERE_SEAM_EQUATOR" or "SPHERE_SEAM_SAMPLING" or
            "SPHERE_SEAM_RING" or "SPHERE_SEAM_TURN" or "SPHERE_SEAM_POLES" or
            "ARC_TOLERANCE" or "ARC_CURVE" or "ARC_COORDINATE" or "ARC_ENDPOINT" or "ARC_SWEEP" or "ARC_SEGMENT_CAP";

    private static bool IsKnownCylinderRejection(ArgumentException exception) =>
        exception.GetType() == typeof(ArgumentException) && exception.Message is
            "CYL_SCOPE" or "CYL_SURFACE" or "CYL_HEIGHT" or "CYL_AXIS" or "CYL_CAP_NORMAL" or
            "CYL_BOUNDARY" or "CYL_TOPOLOGY" or "CYL_CIRCLE" or "CYL_LINE" or "CYL_SAMPLING" or
            "CYL_RADIUS" or "CYL_WINDING" or "CYL_RING" or "CYL_RING_ALIGNMENT" or "CYL_MESH_CLOSURE" or "CYL_MEASURE" or
            "ARC_TOLERANCE" or "ARC_CURVE" or "ARC_COORDINATE" or "ARC_ENDPOINT" or "ARC_SWEEP" or "ARC_SEGMENT_CAP";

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
