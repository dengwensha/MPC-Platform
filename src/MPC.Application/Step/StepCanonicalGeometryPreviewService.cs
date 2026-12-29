using MPC.Mapping;
using MPC.Topology.Primitives;

namespace MPC.Application.Step;

/// <summary>Candidate preview payload, issued only after the guarded import.
/// Canonical objects are for the geometry producer, not the graphics adapter.</summary>
public sealed class StepCanonicalGeometryPreview
{
    public string Fingerprint { get; }
    public string Root { get; }
    public CanonicalTopologyAssemblyResult Assembly { get; }
    public IReadOnlyDictionary<string, Face> SourceFaces { get; }

    internal StepCanonicalGeometryPreview(GuardedCanonicalGeometry geometry)
    {
        Fingerprint = geometry.Fingerprint;
        Root = geometry.Root;
        Assembly = geometry.Assembly;
        SourceFaces = geometry.SourceFaces;
    }
}

/// <summary>Exactly one of Geometry or DiagnosticCode is present.
/// This is a bounded prototype consumer contract, not a product import verdict.</summary>
public sealed class StepCanonicalGeometryPreviewResult
{
    public bool Succeeded => Geometry is not null;
    public StepCanonicalGeometryPreview? Geometry { get; }
    public string? DiagnosticCode { get; }

    internal StepCanonicalGeometryPreviewResult(StepCanonicalGeometryPreview geometry)
    {
        Geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
    }

    internal StepCanonicalGeometryPreviewResult(string diagnosticCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(diagnosticCode);
        DiagnosticCode = diagnosticCode;
    }
}

/// <summary>Prototype-only, synchronous CAD-independent boundary for a geometry
/// producer. Caller must keep input stable during copying; no filesystem access,
/// graphics references, background execution, timeout, or process memory guarantee.
/// Cancellation is cooperative between processing stages, not inside the parser.
/// Unexpected and resource failures propagate; they never become usable geometry.</summary>
public static class StepCanonicalGeometryPreviewService
{
    public const int MaxCaptureBytes = GuardedCanonicalGeometryService.MaxCaptureBytes;

    public static StepCanonicalGeometryPreviewResult ImportCaptured(
        ReadOnlySpan<byte> captured, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var geometry = GuardedCanonicalGeometryService.ImportCaptured(captured, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return new StepCanonicalGeometryPreviewResult(new StepCanonicalGeometryPreview(geometry));
        }
        catch (InvalidDataException ex) when (RejectionCode(ex) is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new StepCanonicalGeometryPreviewResult(RejectionCode(ex)!);
        }
    }

    private static string? RejectionCode(InvalidDataException exception)
    {
        // Never transmit raw exception messages or source data through the public result.
        if (exception.Message.StartsWith("STEP unit/context precheck: ", StringComparison.Ordinal))
            return "GEOMETRY_UNIT_CONTEXT";
        return exception.Message switch
        {
            "GEOMETRY_CAPTURE_SIZE" or "GEOMETRY_INVENTORY" or "GEOMETRY_HEADER" or
            "GEOMETRY_ROOT" or "GEOMETRY_MAPPING" or "GEOMETRY_SHELL_SCOPE" or
            "GEOMETRY_FACE_LINK" or "GEOMETRY_FACE_DUPLICATE" or "GEOMETRY_FACE_COVERAGE" or
            "GEOMETRY_SEMANTIC_VALUE" or "GEOMETRY_MALFORMED_PARAMETERS" => exception.Message,
            _ => null
        };
    }
}
