using System.Numerics;
using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using Xunit.Abstractions;
using Audit=global::MPC.StepMesh.Probe.Tests.ActualConeChartNumericalAudit;
using Legacy=IndependentConicalReferenceAudit;

namespace MPC.StepMesh.Probe.Tests;

public sealed class ActualConeChartNumericalAuditTests
{
    private readonly ITestOutputHelper output;
    public ActualConeChartNumericalAuditTests(ITestOutputHelper output)=>this.output=output;
    private static byte[] Manifest()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","VC01-reference-trim.v1.json"));
    private static (byte[] Captured,MeshSnapshot Mesh,string[] Ids,ParametricMeshProfile Profile) Produce(string hash,bool explicitAngle)
    {
        var r=Assert.IsType<ReviewedConicalReferences.Reference>(ReviewedConicalReferences.Find(hash));
        byte[] bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData",r.File));
        var g=StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry??throw new InvalidOperationException("CHART_TEST_IMPORT");
        bool small=hash==Audit.Z5||hash==Audit.O5;
        var profile=new ParametricMeshProfile(.1,small ? 0.005 : 0.025,explicitAngle ? (small ? 8 : 10)*Math.PI/180 : null);
        var made=CanonicalConicalSolidTessellator.Create(g.Assembly.Solid,Guid.NewGuid(),profile,default);
        string[] ids=made.CanonicalFaceIds.Select(id=>g.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray();
        var raw=made.Mesh;
        var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,raw.Positions.ToArray(),
            raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
        return (bytes,mesh,ids,profile);
    }

    [Theory]
    [InlineData(Audit.Z45,false,36,20,18,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,76,40,38,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,24,14,12,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,96,50,48,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshHasBoundedButNonexactNominalCorrespondence(string sha,bool explicitAngle,
        int triangles,int vertices,int side,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,explicitAngle);
        string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal(expectedContent,content);Assert.Equal(triangles,mesh.TriangleCount);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(content,legacy.ContentSha256);
        Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);Assert.Equal(5,legacy.Coverage.Length);
        var e=Audit.Inspect(Manifest(),bytes,sha,mesh,ids,profile,content);
        Assert.Equal(VerificationOutcome.Inconclusive,e.Outcome);
        Assert.Equal("CONE_CORRESPONDENCE_PENDING",e.Code);
        Assert.Equal(vertices,e.Vertices);Assert.Equal(side,e.SideVertices);Assert.Equal(side,e.RingVertices);
        Assert.InRange(e.SideOffNominal,1,side);Assert.InRange(e.RingOffNominal,1,side);
        if(sha==Audit.Z45||sha==Audit.Z5)Assert.Equal(0,e.RoundedVertices);
        else Assert.InRange(e.RoundedVertices,1,vertices);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh)); // no mutation
        string record=FormattableString.Invariant($"VC01_ACTUAL_CHART_AUDIT_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} triangles={triangles} vertices={vertices} side_vertices={side} ring_vertices={e.RingVertices} rounded={e.RoundedVertices} side_off_exact={e.SideOffNominal} plane_off_exact={e.PlaneOffNominal} ring_off_exact={e.RingOffNominal} outside_exact={e.OutsideNominal} arithmetic_bound_mm=1e-12 nominal_bound_mm=1e-10 legacy=PASS new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-actual-chart-{sha}.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void RationalFrameKnownPointAndNonDyadicProjection()
    {
        var frame=new Audit.Frame(true);
        BigInteger q=BigInteger.One<<1074;
        var p=frame.Project(new(13,-8,21));
        Assert.Equal(3,p.Denominator);Assert.Equal(9*q,p.X);Assert.Equal(BigInteger.Zero,p.Y);
        Assert.Equal(BigInteger.Zero,p.H);Assert.False(p.Rounded);
        // unit X translation from apex maps to (2/3,2/3,-1/3).
        var u=frame.Project(new(12,-7,19));
        Assert.Equal(2*q,u.X);Assert.Equal(2*q,u.Y);Assert.Equal(-q,u.H);Assert.True(u.Rounded);
    }

    [Fact]
    public void ExactSideAndBoundedNonexactSideAreDistinguished()
    {
        var frame=new Audit.Frame(false);
        var on=frame.Project(new(1,0,1));
        var near=frame.Project(new(1.00000000001,0,1));
        var far=frame.Project(new(1.01,0,1));
        Assert.True(Audit.SideWithin(on,1,0));
        Assert.False(Audit.SideWithin(near,1,0));Assert.True(Audit.SideWithin(near,1,Audit.NominalCeiling));
        Assert.False(Audit.SideWithin(far,1,Audit.NominalCeiling));
    }

    [Fact]
    public void WrongFrameDirectionRejectsDiagnosticReconciliation()
    {
        var frame=new Audit.Frame(true);
        frame.Direction(new(-1d/3,2d/3,2d/3),2);
        Assert.Equal("CONE_CORRESPONDENCE_DIRECTION",
            Assert.Throws<InvalidDataException>(()=>frame.Direction(new(0,0,1),2)).Message);
    }

    [Fact]
    public void WrongManifestSourceContentAndFaceIdentityRejectBeforeReconciliation()
    {
        var (bytes,mesh,ids,profile)=Produce(Audit.Z45,false);
        byte[] m=Manifest();string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal("CONE_CORRESPONDENCE_MANIFEST",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m.Append((byte)10).ToArray(),bytes,Audit.Z45,mesh,ids,profile,content)).Message);
        Assert.Equal("CONE_CORRESPONDENCE_SOURCE",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m,bytes.Append((byte)10).ToArray(),Audit.Z45,mesh,ids,profile,content)).Message);
        Assert.Equal("CONE_CORRESPONDENCE_CONTENT",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m,bytes,Audit.Z45,mesh,ids,profile,new string('0',64))).Message);
        ids[0]=ids[1];
        Assert.Equal("CONE_CORRESPONDENCE_FACE_MAP",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m,bytes,Audit.Z45,mesh,ids,profile,content)).Message);
    }
}
