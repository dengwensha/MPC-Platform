using System;

namespace MPC.Mesh.Contract;

// Candidate schema 2 declaration for bounded constant-radius prototypes. Never accepted by the legacy MeshSnapshot constructor or v1 transport.
// Effective bound is a producer claim, not an independent measurement.
public sealed class ParametricMeshProvenance
{
    public const int SchemaVersion = 2;
    public const string PrototypeProducerId = "mpc.cylinder.parametric";
    public const string PrototypeProducerVersion = "1";
    public const string SpherePrototypeProducerId = "mpc.sphere.parametric";

    public string ProducerId { get; }
    public string ProducerVersion { get; }
    public MeshNormalPolicy NormalPolicy => MeshNormalPolicy.Smooth;
    public MeshSurfaceDeviationPolicy SurfaceDeviationPolicy => MeshSurfaceDeviationPolicy.BoundedChordal;
    public ParametricMeshProfile RequestedProfile { get; }
    public double MaximumChordalDeviationMillimetres { get; }

    public ParametricMeshProvenance(string producerId,string producerVersion,
        ParametricMeshProfile requestedProfile,double maximumChordalDeviationMillimetres)
        : this(producerId,producerVersion,requestedProfile,maximumChordalDeviationMillimetres,false)
    {
    }

    public static ParametricMeshProvenance CreateSphere(string producerId,string producerVersion,
        ParametricMeshProfile requestedProfile,double maximumChordalDeviationMillimetres)
        => new(producerId,producerVersion,requestedProfile,maximumChordalDeviationMillimetres,true);

    private ParametricMeshProvenance(string producerId,string producerVersion,
        ParametricMeshProfile requestedProfile,double maximumChordalDeviationMillimetres,bool sphere)
    {
        if(!string.Equals(producerId,sphere?SpherePrototypeProducerId:PrototypeProducerId,StringComparison.Ordinal)||
           !string.Equals(producerVersion,PrototypeProducerVersion,StringComparison.Ordinal))
            throw new ArgumentException("MESH_PARAMETRIC_PRODUCER");
        ArgumentNullException.ThrowIfNull(requestedProfile);
        if(!double.IsFinite(maximumChordalDeviationMillimetres)||maximumChordalDeviationMillimetres<=0||
            maximumChordalDeviationMillimetres>requestedProfile.MaximumChordDeviationMillimetres||
            (requestedProfile.MaximumFacetNormalDeviationRadians is null&&
             maximumChordalDeviationMillimetres!=requestedProfile.MaximumChordDeviationMillimetres))
            throw new ArgumentException("MESH_PARAMETRIC_CHORD");
        ProducerId=producerId;
        ProducerVersion=producerVersion;
        RequestedProfile=requestedProfile;
        MaximumChordalDeviationMillimetres=maximumChordalDeviationMillimetres;
    }

    // Profile-only equality gate. Source/request/result/producer binding and
    // independent geometry compliance belong to later qualified integration.
    public void VerifyExpectedProfile(ParametricMeshProfile expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if(!RequestedProfile.Matches(expected))
            throw new ArgumentException("MESH_PROFILE_MISMATCH");
    }
}
