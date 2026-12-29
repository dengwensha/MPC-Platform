using MPC.Mesh.Contract;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

// Executable design candidate only. The adapter and all wire contracts are unchanged.
// The input dot must be computed independently from normalized vectors.
internal static class BoundedAngularNormalPolicyCandidate
{
    internal const double UpperBoundRadians = Math.PI / 30; // proposed 6 degrees
    private const double LegacySmoothMinDot = 0.9995f;
    private const double FlatMinDot = 0.999999f;

    internal static bool Accept(MeshNormalPolicy normal, MeshSurfaceDeviationPolicy deviation,
        double? declaredRadians, bool sourceNormalsEqual, bool renderedFlat, double dot)
    {
        if (!Enum.IsDefined(normal) || !Enum.IsDefined(deviation) ||
            !double.IsFinite(dot) || dot < -1 || dot > 1)
            return false;

        if (normal == MeshNormalPolicy.Flat)
            return declaredRadians is null && sourceNormalsEqual && dot >= FlatMinDot;

        if (deviation != MeshSurfaceDeviationPolicy.BoundedChordal)
            return false;

        if (declaredRadians is double angle &&
            (!double.IsFinite(angle) || angle <= 0 || angle > UpperBoundRadians))
            return false;

        // Smooth profiles can contain planar caps. Preserve strict flat comparison.
        if (renderedFlat)
            return dot >= FlatMinDot;

        // Absence of an angular declaration does not enable new acceptance.
        double minDot = declaredRadians is double radians ? Math.Cos(radians) : LegacySmoothMinDot;
        return dot >= minDot;
    }
}

public sealed class BoundedAngularNormalPolicyCandidateTests
{
    private readonly ITestOutputHelper _output;
    public BoundedAngularNormalPolicyCandidateTests(ITestOutputHelper output) => _output=output;

    private static double Rad(double degrees) => degrees*Math.PI/180;

    private static bool Smooth(double? declaredRadians, double dot, bool renderedFlat=false) =>
        BoundedAngularNormalPolicyCandidate.Accept(MeshNormalPolicy.Smooth,
            MeshSurfaceDeviationPolicy.BoundedChordal,declaredRadians,false,renderedFlat,dot);

    [Fact]
    public void R2AnalyticChordAcceptedWithBoundedExplicitDeclaration() => CheckRadius(2,5.8,0.995);

    [Fact]
    public void R5AnalyticChordAcceptedWithBoundedExplicitDeclaration() => CheckRadius(5,3.7,0.998);

    private void CheckRadius(int radius,double declarationDegrees,double expectedDot)
    {
        // Chord sagitta s=0.01 mm. Exact dot between radial and chord normal
        // is (R-s)/R, independent of the candidate comparison implementation.
        const double sagitta=0.01;
        double dot=(radius-sagitta)/radius;
        double measured=Math.Acos(dot);
        double declared=Rad(declarationDegrees);
        Assert.Equal(expectedDot,dot,12);
        Assert.False(Smooth(null,dot));
        Assert.True(Smooth(declared,dot));
        Assert.False(Smooth(Rad(1),dot));
        Assert.True(measured<declared && declared<BoundedAngularNormalPolicyCandidate.UpperBoundRadians);
        string evidence=FormattableString.Invariant(
            $"ANGULAR_POLICY_CANDIDATE radius_mm={radius} sagitta_mm={sagitta:R} dot={dot:R} measured_rad={measured:R} declared_rad={declared:R} cap_rad={BoundedAngularNormalPolicyCandidate.UpperBoundRadians:R} legacy=REJECT candidate=ACCEPT");
        _output.WriteLine(evidence);
        string? directory=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,$"R{radius}-angular-candidate.txt"),evidence+Environment.NewLine);
        }
    }

    [Fact]
    public void UpperBoundIsInclusiveAndOverDeclarationFailsEvenWithPerfectDot()
    {
        double cap=BoundedAngularNormalPolicyCandidate.UpperBoundRadians;
        Assert.True(Smooth(cap,Math.Cos(cap)));
        Assert.False(Smooth(Math.BitIncrement(cap),1));
        Assert.False(Smooth(Rad(7),1));
    }

    [Fact]
    public void AngleBeyondDeclarationAndReversedWindingAreRejected()
    {
        Assert.True(Smooth(Rad(4),Math.Cos(Rad(4))));
        Assert.False(Smooth(Rad(4),Math.Cos(Rad(4.01))));
        Assert.False(Smooth(Rad(6),-1));
        Assert.False(Smooth(Rad(6),0));
    }

    [Fact]
    public void FlatAndSmoothCapRetainStrictExistingRule()
    {
        bool Flat(double? angle,bool equal,double dot) =>
            BoundedAngularNormalPolicyCandidate.Accept(MeshNormalPolicy.Flat,
                MeshSurfaceDeviationPolicy.PlanarNotApplicable,angle,equal,true,dot);
        Assert.True(Flat(null,true,1));
        Assert.False(Flat(Rad(6),true,1));
        Assert.False(Flat(null,false,1));
        Assert.False(Flat(null,true,0.9999));
        Assert.True(Smooth(Rad(6),1,renderedFlat:true));
        Assert.False(Smooth(Rad(6),0.9999,renderedFlat:true));
    }

    [Fact]
    public void MissingDeclarationPreservesLegacyAdmissionAndPlanarCannotOptIn()
    {
        Assert.True(Smooth(null,0.9999));
        Assert.False(Smooth(null,0.998));
        Assert.False(BoundedAngularNormalPolicyCandidate.Accept(MeshNormalPolicy.Smooth,
            MeshSurfaceDeviationPolicy.PlanarNotApplicable,Rad(6),false,false,1));
    }

    [Fact]
    public void InvalidDeclarationsAndInvalidDotsFailClosed()
    {
        foreach (double angle in new[] {0d,-1d,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
            Assert.False(Smooth(angle,1));
        foreach (double dot in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity,1.0001,-1.0001})
            Assert.False(Smooth(Rad(6),dot));
        Assert.False(BoundedAngularNormalPolicyCandidate.Accept((MeshNormalPolicy)99,
            MeshSurfaceDeviationPolicy.BoundedChordal,Rad(6),false,false,1));
        Assert.False(BoundedAngularNormalPolicyCandidate.Accept(MeshNormalPolicy.Smooth,
            (MeshSurfaceDeviationPolicy)99,Rad(6),false,false,1));
    }
}
