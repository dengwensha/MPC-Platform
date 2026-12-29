using System.Collections.ObjectModel;
using System.Security.Cryptography;
using MPC.Connectors.Results;
using MPC.Connectors.Step.Parsing;
using MPC.Connectors.Step.Readers;
using MPC.Connectors.Step.Semantics;
using MPC.Connectors.Step.Validation;
using MPC.Mapping;
using MPC.Mapping.Step;
using MPC.Topology.Primitives;

namespace MPC.Application.Step;

// Bounded internal candidate. Not a public product API, general Part 21
// conformance guarantee, or B6 eligibility decision. No graphics dependencies.
// Operation-owned source bytes and newly assembled geometry; no retained raw
// inventory or global cache. Resource failures are never demoted to input errors.
internal sealed record GuardedCanonicalGeometry(string Fingerprint, string Root,
    CanonicalTopologyAssemblyResult Assembly, IReadOnlyDictionary<string, Face> SourceFaces);

internal static class GuardedCanonicalGeometryService
{
    internal const int MaxCaptureBytes = 1_048_576;

    internal static GuardedCanonicalGeometry ImportCaptured(ReadOnlySpan<byte> captured, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Prototype-only source bound, not a parser memory or production capacity budget.
        if (captured.Length is 0 or > MaxCaptureBytes)
            throw new InvalidDataException("GEOMETRY_CAPTURE_SIZE");
        byte[] owned = captured.ToArray();
        try { return ImportOwned(owned, cancellationToken); }
        catch (StepSemanticValueException) { throw new InvalidDataException("GEOMETRY_SEMANTIC_VALUE"); }
        catch (FormatException) { throw new InvalidDataException("GEOMETRY_MALFORMED_PARAMETERS"); }
    }

    private static GuardedCanonicalGeometry ImportOwned(byte[] owned, CancellationToken cancellationToken)
    {
        string fingerprint = Convert.ToHexString(SHA256.HashData(owned));
        using var stream = new MemoryStream(owned, writable: false);
        var data = new StepDataEntityReader(new StepDataInventoryValidator()).ReadCaptured(stream);
        if (data.Status != CadConnectorResultStatus.Succeeded || data.Value is not { } inventory)
            throw new InvalidDataException("GEOMETRY_INVENTORY");
        cancellationToken.ThrowIfCancellationRequested();
        using var headerStream = new MemoryStream(owned, writable: false);
        var header = new StepHeaderReader().ReadCaptured(headerStream);
        if (header.Status != CadConnectorResultStatus.Succeeded || header.Value is not { } headerValue)
            throw new InvalidDataException("GEOMETRY_HEADER");

        cancellationToken.ThrowIfCancellationRequested();
        var reader = new StepSemanticEntityReader(new StepParameterParser(),
            StepSemanticHandlerCatalog.Create(new SwStepSignedToroidalCompatibilityPolicy(headerValue)));
        var entities = inventory.Entities.Select(record => reader.Read(record)).OfType<StepSemanticEntity>().ToArray();
        var roots = entities.OfType<StepManifoldSolidBrepEntity>().ToArray();
        if (roots.Length != 1 || roots[0].SourceEntityId is not { } rootId)
            throw new InvalidDataException("GEOMETRY_ROOT");

        // The actual internal guard, on the same inventory and root.
        // No mapping occurs before admission.
        cancellationToken.ThrowIfCancellationRequested();
        ImportUnitPrecheck.EnsureCompatible(inventory, rootId);
        cancellationToken.ThrowIfCancellationRequested();
        var operation = StepCanonicalMappingOperation.Create(new StepSemanticEntityResolver(entities));
        var mapped = operation.Map(roots[0]);
        if (mapped.Status != MappingStatus.Succeeded || mapped.Value is not { } solid)
            throw new InvalidDataException("GEOMETRY_MAPPING");
        if (!solid.OuterShell.IsClosed || solid.InnerShells.Count != 0)
            throw new InvalidDataException("GEOMETRY_SHELL_SCOPE");
        cancellationToken.ThrowIfCancellationRequested();
        var assembled = new CanonicalTopologyAssembler().Assemble(solid);

        var sourceFaces = new Dictionary<string, Face>(StringComparer.Ordinal);
        var mappedFaces = new HashSet<Face>(ReferenceEqualityComparer.Instance);
        foreach (var entity in entities.OfType<StepAdvancedFaceEntity>())
        {
            if (entity.SourceEntityId is not { } id ||
                !operation.FaceIdentities.TryGetFace(id, out Face? face) || face is null)
                throw new InvalidDataException("GEOMETRY_FACE_LINK");
            if (!sourceFaces.TryAdd(id, face) || !mappedFaces.Add(face))
                throw new InvalidDataException("GEOMETRY_FACE_DUPLICATE");
        }
        if (!mappedFaces.SetEquals(assembled.Topology.Faces) ||
            !mappedFaces.SetEquals(solid.OuterShell.Faces))
            throw new InvalidDataException("GEOMETRY_FACE_COVERAGE");
        cancellationToken.ThrowIfCancellationRequested();
        return new GuardedCanonicalGeometry(fingerprint, rootId, assembled,
            new ReadOnlyDictionary<string, Face>(sourceFaces));
    }
}
