using System;

namespace MPC.Mesh.Contract;

// Declared producer policy, not a certificate of geometric accuracy.
public enum MeshNormalPolicy
{
    Flat = 1,
    Smooth = 2
}

public enum MeshSurfaceDeviationPolicy
{
    PlanarNotApplicable = 1,
    BoundedChordal = 2
}

// Separate from ordered mesh content identity and source-byte identity.
// Immutable, backend-neutral metadata. A producer must independently verify its declarations.
public sealed class MeshProvenance
{
    public const int SchemaVersion = 1;

    public string ProducerId { get; }
    public string ProducerVersion { get; }
    public MeshNormalPolicy NormalPolicy { get; }
    public MeshSurfaceDeviationPolicy SurfaceDeviationPolicy { get; }
    public double? MaximumChordalDeviationMillimetres { get; }

    public MeshProvenance(string producerId, string producerVersion,
        MeshNormalPolicy normalPolicy, MeshSurfaceDeviationPolicy surfaceDeviationPolicy,
        double? maximumChordalDeviationMillimetres = null)
    {
        if (!IsIdentifier(producerId))
            throw new ArgumentException("MESH_PROVENANCE_PRODUCER", nameof(producerId));
        if (!IsIdentifier(producerVersion))
            throw new ArgumentException("MESH_PROVENANCE_VERSION", nameof(producerVersion));
        if (!Enum.IsDefined(normalPolicy))
            throw new ArgumentException("MESH_PROVENANCE_NORMAL_POLICY", nameof(normalPolicy));
        if (!Enum.IsDefined(surfaceDeviationPolicy))
            throw new ArgumentException("MESH_PROVENANCE_DEVIATION_POLICY", nameof(surfaceDeviationPolicy));

        bool valid = surfaceDeviationPolicy == MeshSurfaceDeviationPolicy.PlanarNotApplicable
            ? maximumChordalDeviationMillimetres is null
            : maximumChordalDeviationMillimetres is double value && double.IsFinite(value) && value > 0;
        if (!valid)
            throw new ArgumentException("MESH_PROVENANCE_DEVIATION", nameof(maximumChordalDeviationMillimetres));

        ProducerId = producerId;
        ProducerVersion = producerVersion;
        NormalPolicy = normalPolicy;
        SurfaceDeviationPolicy = surfaceDeviationPolicy;
        MaximumChordalDeviationMillimetres = maximumChordalDeviationMillimetres;
    }

    // Stable bounded identifiers; no whitespace, paths, control characters or arbitrary metadata.
    private static bool IsIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 64)
            return false;
        foreach (char c in value)
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_'))
                return false;
        return true;
    }
}
