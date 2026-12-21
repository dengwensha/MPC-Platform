using System.Buffers.Binary;
using System.Security.Cryptography;
using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;

namespace MPC.StepMesh.Probe.Tests;

public sealed class ParametricProfileContractTests
{
    [Fact]
    public void MissingAngleHasCanonicalEncodingWithoutDefault()
    {
        var p=new ParametricMeshProfile(2,0.125);
        byte[] expected=Convert.FromHexString("4D504350020000000000000000000040000000000000C03F00");
        Assert.Equal(expected,p.EncodeCanonical());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(expected)),p.ProfileSha256);
        var decoded=ParametricMeshProfile.DecodeCanonical(expected);
        Assert.True(p.Matches(decoded));
        Assert.Null(decoded.MaximumFacetNormalDeviationRadians);
        Assert.Equal(p.ProfileSha256,decoded.ProfileSha256);
        // Caller-owned buffer cannot mutate profile identity.
        expected[8]=1;
        Assert.False(expected.SequenceEqual(p.EncodeCanonical()));
    }

    [Fact]
    public void ExplicitAngleHasDistinctCanonicalEncodingAndNoSixDegreeCeiling()
    {
        var p=new ParametricMeshProfile(2,0.125,0.5);
        byte[] expected=Convert.FromHexString("4D504350020000000000000000000040000000000000C03F01000000000000E03F");
        Assert.Equal(expected,p.EncodeCanonical());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(expected)),p.ProfileSha256);
        var decoded=ParametricMeshProfile.DecodeCanonical(expected);
        Assert.True(p.Matches(decoded));
        Assert.Equal(0.5,decoded.MaximumFacetNormalDeviationRadians!.Value);
    }

    [Fact]
    public void EveryProfileFieldAffectsIdentityIncludingAnglePresence()
    {
        var candidates=new ParametricMeshProfile[]{
            new(2,0.01),new(3,0.01),new(2,0.02),new(2,0.01,0.05),
            new(2,0.01,Math.BitIncrement(0.05)),new(Math.BitIncrement(2),0.01)};
        Assert.Equal(candidates.Length,candidates.Select(p=>p.ProfileSha256).Distinct().Count());
        foreach(var p in candidates)
        {
            var copy=ParametricMeshProfile.DecodeCanonical(p.EncodeCanonical());
            Assert.True(p.Matches(copy));
            Assert.Equal(p.ProfileSha256,copy.ProfileSha256);
        }
        Assert.False(candidates[0].Matches(candidates[3]));
        Assert.False(candidates[0].Matches(null));
    }

    [Fact]
    public void InvalidNumbersFailClosed()
    {
        foreach(double invalid in new[]{0d,-0d,-1d,double.NaN,double.PositiveInfinity,double.NegativeInfinity})
        {
            Assert.Throws<ArgumentException>(()=>new ParametricMeshProfile(invalid,0.01));
            Assert.Throws<ArgumentException>(()=>new ParametricMeshProfile(2,invalid));
            Assert.Throws<ArgumentException>(()=>new ParametricMeshProfile(2,0.01,invalid));
        }
        Assert.Throws<ArgumentException>(()=>new ParametricMeshProfile(2,0.01,Math.PI/2));
        Assert.Throws<ArgumentException>(()=>new ParametricMeshProfile(2,0.01,Math.PI));
    }

    [Fact]
    public void MalformedCanonicalBytesCannotBeReinterpreted()
    {
        byte[] bytes=new ParametricMeshProfile(2,0.01).EncodeCanonical();
        void Mutate(int index,byte value)
        {
            var copy=bytes.ToArray();copy[index]=value;
            Assert.Throws<ArgumentException>(()=>ParametricMeshProfile.DecodeCanonical(copy));
        }
        Mutate(0,0);Mutate(4,1);Mutate(4,3);Mutate(24,1);Mutate(24,2);
        Assert.Throws<ArgumentException>(()=>ParametricMeshProfile.DecodeCanonical(bytes[..^1]));
        Assert.Throws<ArgumentException>(()=>ParametricMeshProfile.DecodeCanonical(bytes.Concat(new byte[]{0}).ToArray()));
        var explicitBytes=new ParametricMeshProfile(2,0.01,0.05).EncodeCanonical();
        explicitBytes[24]=0;
        Assert.Throws<ArgumentException>(()=>ParametricMeshProfile.DecodeCanonical(explicitBytes));
        var invalid=bytes.ToArray();
        BinaryPrimitives.WriteInt64LittleEndian(invalid.AsSpan(8),BitConverter.DoubleToInt64Bits(double.NaN));
        Assert.Throws<ArgumentException>(()=>ParametricMeshProfile.DecodeCanonical(invalid));
    }

    [Fact]
    public void ParametricDeclarationRejectsLegacyIdentityAndRelaxedBound()
    {
        var p=new ParametricMeshProfile(2,0.01);
        var declaration=Declare(p,0.01);
        Assert.Equal(2,ParametricMeshProvenance.SchemaVersion);
        Assert.Equal(MeshNormalPolicy.Smooth,declaration.NormalPolicy);
        Assert.Equal(MeshSurfaceDeviationPolicy.BoundedChordal,declaration.SurfaceDeviationPolicy);
        Assert.Null(declaration.RequestedProfile.MaximumFacetNormalDeviationRadians);
        Assert.Throws<ArgumentException>(()=>new ParametricMeshProvenance("mpc.cylinder","1",p,0.01));
        Assert.Throws<ArgumentException>(()=>new ParametricMeshProvenance(ParametricMeshProvenance.PrototypeProducerId,"2",p,0.01));
        foreach(double invalid in new[]{0,-1,double.NaN,double.PositiveInfinity,0.02,0.005})
            Assert.Throws<ArgumentException>(()=>Declare(p,invalid));
        var angle=new ParametricMeshProfile(2,0.01,0.05);
        Assert.Equal(0.002,Declare(angle,0.002).MaximumChordalDeviationMillimetres);
        Assert.Throws<ArgumentException>(()=>Declare(angle,0.02));
    }

    [Fact]
    public void EqualCylinderContentDoesNotAuthorizeWrongProfile()
    {
        var reference=Reference();
        var solid=reference.Assembly.Solid;
        var expected=new ParametricMeshProfile(2,0.01);
        var other=new ParametricMeshProfile(60,0.01);
        var a=CanonicalCylinderSolidTessellator.CreateParametric(solid,Guid.NewGuid(),new ParametricGeometryTolerance(expected),default);
        var b=CanonicalCylinderSolidTessellator.CreateParametric(solid,Guid.NewGuid(),new ParametricGeometryTolerance(other),default);
        Assert.False(a.Tolerance.BelowSelectedMachinableRadius);
        Assert.True(b.Tolerance.BelowSelectedMachinableRadius);
        Assert.Equal(StepMeshContentFingerprint.Compute(a.Result.Mesh),StepMeshContentFingerprint.Compute(b.Result.Mesh));
        Assert.NotEqual(expected.ProfileSha256,other.ProfileSha256);
        var claim=Declare(other,b.Tolerance.LocalChordBudgetMillimetres);
        claim.VerifyExpectedProfile(ParametricMeshProfile.DecodeCanonical(other.EncodeCanonical()));
        var failure=Assert.Throws<ArgumentException>(()=>claim.VerifyExpectedProfile(expected));
        Assert.Equal("MESH_PROFILE_MISMATCH",failure.Message);
        Assert.Throws<ArgumentException>(()=>claim.VerifyExpectedProfile(new(60,0.01,0.05)));
    }

    [Fact]
    public void LegacyPublishedMeshAndHeadlessProfileStaySeparate()
    {
        byte[] bytes=Fixture();
        var legacy=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateCylinderForProbe(bytes).Preview);
        Assert.Equal(1,MeshProvenance.SchemaVersion);
        Assert.Equal(1,MeshSnapshot.FormatVersion);
        Assert.Equal(1,StepMeshContentFingerprint.Version);
        var provenance=Assert.IsType<MeshProvenance>(legacy.Mesh.Provenance);
        Assert.Equal("mpc.cylinder",provenance.ProducerId);
        Assert.Equal(0.01,provenance.MaximumChordalDeviationMillimetres!.Value);
        var p=new ParametricMeshProfile(2,0.01);
        var result=CanonicalCylinderSolidTessellator.CreateParametric(Reference().Assembly.Solid,
            Guid.NewGuid(),new ParametricGeometryTolerance(p),default);
        Assert.Null(result.Result.Mesh.Provenance);
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic,result.Result.Mesh.Unit);
        Assert.Equal(legacy.Mesh.Positions.ToArray(),result.Result.Mesh.Positions.ToArray());
        Assert.Equal(legacy.Mesh.TriangleIndices.ToArray(),result.Result.Mesh.TriangleIndices.ToArray());
    }

    private static ParametricMeshProvenance Declare(ParametricMeshProfile profile,double bound)=>
        new(ParametricMeshProvenance.PrototypeProducerId,ParametricMeshProvenance.PrototypeProducerVersion,profile,bound);

    private static byte[] Fixture()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "TestData","Step","Golden","T003_CYLINDER.step"));
    private static StepCanonicalGeometryPreview Reference()=>Assert.IsType<StepCanonicalGeometryPreview>(
        StepCanonicalGeometryPreviewService.ImportCaptured(Fixture()).Geometry);
}
