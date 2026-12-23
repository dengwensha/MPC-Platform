using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using Xunit.Abstractions;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Actual canonical STEP -> headless producer -> prior independent oracles.
// Independent analytic reference is fixed before seeing the produced mesh.
public sealed class ConicalProducerTests
{
    private const string Hash="56A5E3EE6C44C83026708346467B284E20B7BB553C1AF28152524381014E95A2";
    private const double Chord=0.025,Alpha=Math.PI/4,ExplicitAngle=Math.PI/18;
    private static readonly MeshPoint Axis=new(0,0,1),Seam=new(1,0,0);
    private static readonly string[] SourceRoles={"#805","#801","#802","#803","#804"};
    private readonly ITestOutputHelper _output;
    public ConicalProducerTests(ITestOutputHelper output)=>_output=output;
    private static StepCanonicalGeometryPreview Import(string relative)
    {
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,relative)));
        Assert.True(result.Succeeded,result.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
    }
    private static StepCanonicalGeometryPreview Reference()
    {
        var g=Import(Path.Combine("TestData","RU-QuarterCone.step"));
        Assert.Equal(Hash,g.Fingerprint);Assert.Equal("#1000",g.Root);return g;
    }
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static void Near(double expected,double actual,double reserve=1e-8)=>Assert.InRange(Math.Abs(expected-actual),0d,reserve);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RealConicalMeshPassesIndependentWholeTriangleNormalAndTrimProofs(bool explicitAngle)
    {
        var g=Reference();double? angle=explicitAngle?ExplicitAngle:null;
        var profile=new ParametricMeshProfile(2,Chord,angle);
        var result=CanonicalConicalSolidTessellator.Create(g.Assembly.Solid,Guid.NewGuid(),profile,default);
        var raw=result.Mesh;
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic,raw.Unit);Assert.Null(raw.Provenance);
        Assert.Equal(5,g.SourceFaces.Count);
        Assert.Equal(SourceRoles,result.CanonicalFaceIds.Select(id=>
            g.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray());
        var independent=Reference();
        Assert.All(independent.SourceFaces.Values,f=>Assert.DoesNotContain(f.Id,result.CanonicalFaceIds));
        Assert.All(SourceRoles,id=>Assert.True(independent.SourceFaces.ContainsKey(id)));
        var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,
            raw.Positions.ToArray(),raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
        var coverage=IndependentConicalTrimOracle.Verify(mesh,default,Axis,Seam,Alpha,1,2,Chord);
        int segments=(mesh.TriangleCount-4)/4;
        Assert.True(segments>0);Assert.Equal(4*segments+4,mesh.TriangleCount);
        Assert.Equal(2*segments,mesh.FaceIndices.Count(x=>x==0));
        Assert.Equal(segments,mesh.FaceIndices.Count(x=>x==1));Assert.Equal(segments,mesh.FaceIndices.Count(x=>x==2));
        Assert.Equal(2,mesh.FaceIndices.Count(x=>x==3));Assert.Equal(2,mesh.FaceIndices.Count(x=>x==4));
        double[] trueAreas={3*Math.PI*Math.Sqrt(2)/4,Math.PI/4,Math.PI,1.5,1.5};
        Assert.Equal(5,coverage.Length);
        for(int i=0;i<5;i++)Near(trueAreas[i],coverage[i].AnalyticArea);

        double lower=double.PositiveInfinity,upper=double.NegativeInfinity,minDot=1;
        MeshPoint[] planeNormals={default,new(0,0,-1),new(0,0,1),new(0,-1,0),new(-1,0,0)};
        MeshPoint[] planeOrigins={default,new(0,0,1),new(0,0,2),default,default};
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int role=mesh.FaceIndices[i],ia=mesh.TriangleIndices[3*i],ib=mesh.TriangleIndices[3*i+1],ic=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ia];var b=mesh.Positions[ib];var c=mesh.Positions[ic];
            if(role==0)
            {
                var d=Oracle.Certify(a,b,c,default,Axis,Alpha,Chord);
                Assert.Equal(Oracle.Outcome.Certified,d.Status);
                lower=Math.Min(lower,d.Lower);upper=Math.Max(upper,d.Upper);
                var n=Oracle.CertifyNormals(a,b,c,mesh.Normals[ia],mesh.Normals[ib],mesh.Normals[ic],default,
                    Axis,Alpha,true,angle);
                Assert.Equal(Oracle.Outcome.Certified,n.Status);
                minDot=Math.Min(minDot,n.MinFacetDot);
            }
            else
            {
                var normal=planeNormals[role];
                foreach(int j in new[]{ia,ib,ic})
                {
                    Near(0,Dot(Sub(mesh.Positions[j],planeOrigins[role]),normal));
                    Assert.Equal(normal,mesh.Normals[j]);
                }
                Near(1,Dot(IndependentGeometricDeviationOracle.FacetNormal(a,b,c),normal));
            }
        }
        Assert.InRange(lower,-Chord,Chord);Assert.InRange(upper,-Chord,Chord);
        Assert.True(minDot>0);if(angle is double limit)Assert.True(minDot>=Math.Cos(limit));
        string record=FormattableString.Invariant($"CONICAL_PRODUCER_PASS explicit={(explicitAngle?1:0)} source_sha256={Hash} profile_sha256={profile.ProfileSha256} content_sha256={StepMeshContentFingerprint.Compute(mesh)} segments={segments} triangles={mesh.TriangleCount} faces=5 lower_mm={lower:R} upper_mm={upper:R} min_facet_dot={minDot:R} chord_mm={Chord:R}");
        string[] records=coverage.Select((x,i)=>FormattableString.Invariant(
            $"CONICAL_PRODUCER_TRIM_PASS role={i} source_face={SourceRoles[i]} chart_mm2={x.ChartArea:R} analytic_mm2={x.AnalyticArea:R} boundary_edges={x.BoundaryEdges}")).Prepend(record).ToArray();
        foreach(string line in records)_output.WriteLine(line);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,$"conical-producer-{(explicitAngle?1:0)}.txt"),records);}
    }

    [Fact]
    public void SelectedMinimumRadiusDoesNotReplaceActualSectionGeometry()
    {
        var solid=Reference().Assembly.Solid;
        var a=CanonicalConicalSolidTessellator.Create(solid,Guid.NewGuid(),new(0.5,Chord),default).Mesh;
        var b=CanonicalConicalSolidTessellator.Create(solid,Guid.NewGuid(),new(3,Chord),default).Mesh;
        Assert.Equal(a.Positions.ToArray(),b.Positions.ToArray());Assert.Equal(a.Normals.ToArray(),b.Normals.ToArray());
        Assert.Equal(a.TriangleIndices.ToArray(),b.TriangleIndices.ToArray());Assert.Equal(a.FaceIndices.ToArray(),b.FaceIndices.ToArray());
    }

    [Fact]
    public void WrongSolidAndExhaustedBudgetAndCancellationReject()
    {
        var prism=Import(Path.Combine("TestData","Step","Golden","T001_PRISM.step"));
        Assert.Equal("CONE_SCOPE",Assert.Throws<ArgumentException>(()=>CanonicalConicalSolidTessellator.Create(
            prism.Assembly.Solid,Guid.NewGuid(),new(2,Chord),default)).Message);
        var solid=Reference().Assembly.Solid;
        Assert.Equal("CONE_SEGMENT_LIMIT",Assert.Throws<ArgumentException>(()=>CanonicalConicalSolidTessellator.Create(
            solid,Guid.NewGuid(),new(2,Chord,1e-8),default)).Message);
        Assert.Equal("CONE_CHORD",Assert.Throws<ArgumentException>(()=>CanonicalConicalSolidTessellator.Create(
            solid,Guid.NewGuid(),new(2,1e-10),default)).Message);
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        Assert.Throws<OperationCanceledException>(()=>CanonicalConicalSolidTessellator.Create(
            solid,Guid.NewGuid(),new(2,Chord),cancel.Token));
    }
}
