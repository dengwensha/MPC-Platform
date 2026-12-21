using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.Topology;
using Xunit.Abstractions;
using Oracle = MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Actual independently imported STEP -> explicit headless producer -> independent
// radial/normal/plane/trim oracle. No transport, Viewer or product admission.
public sealed class ObliqueCylinderProducerTests
{
    private const string Hash="B36C53660B5BEAFC2BFEF4331984EB602C033066F735E8D9A67B02224287AB05";
    private const double Chord=0.01,ExplicitAngle=Math.PI/360,R=50,H=50;
    private static readonly MeshPoint O=new(11,-7,19);
    private static readonly MeshPoint N=new(2d/3,2d/3,1d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,-2d/3);
    private readonly ITestOutputHelper _output;
    public ObliqueCylinderProducerTests(ITestOutputHelper output)=>_output=output;
    private static StepCanonicalGeometryPreview Import(string relative)
    {
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,relative)));
        Assert.True(result.Succeeded,result.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
    }
    private static StepCanonicalGeometryPreview Reference()
    {
        var g=Import(Path.Combine("TestData","T003_OBLIQUE_R50.step"));
        Assert.Equal(Hash,g.Fingerprint);return g;
    }
    private static MeshPoint Top=>new(O.X+H*N.X,O.Y+H*N.Y,O.Z+H*N.Z);
    private static void Near(double expected,double measured,double reserve)=>Assert.InRange(Math.Abs(expected-measured),0d,reserve);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualOffAxisMeshPassesIndependentSupportingAndTrimOracles(bool explicitAngle)
    {
        var g=Reference();
        double? angleLimit=explicitAngle?ExplicitAngle:null;
        var actual=CanonicalCylinderSolidTessellator.CreateOrientedParametric(
            g.Assembly.Solid,Guid.NewGuid(),new(2,Chord,angleLimit),default);
        var m=actual.Result.Mesh;
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic,m.Unit);
        Assert.Equal(explicitAngle?1448:632,m.TriangleCount);
        Assert.Equal(R,actual.Tolerance.ActualRadiusMillimetres);
        Assert.False(actual.Tolerance.BelowSelectedMachinableRadius);
        Assert.Equal(angleLimit,actual.Tolerance.ExplicitAngularLimitRadians);
        double budget=angleLimit is double limit?Math.Min(Chord,R*(1-Math.Cos(limit))):Chord;
        Near(budget,actual.Tolerance.LocalChordBudgetMillimetres,1e-12);
        Assert.Equal(4,actual.Result.CanonicalFaceIds.Count);
        Assert.Equal(g.SourceFaces.Values.Select(f=>f.Id).OrderBy(x=>x).ToArray(),
            actual.Result.CanonicalFaceIds.OrderBy(x=>x).ToArray());
        string[] sourceByOrdinal=actual.Result.CanonicalFaceIds.Select(id=>
            g.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray();
        // Independent source graph: #76 +U to -U about +N bounds #89
        // (positive V); #40 opposite half bounds #101. #55 bottom, #10 top.
        static int TrimOrdinal(string id)=>id switch
        {"#89"=>0,"#101"=>1,"#55"=>2,"#10"=>3,_=>throw new InvalidDataException("REFERENCE_FACE")};
        var remapped=m.FaceIndices.Select(i=>TrimOrdinal(sourceByOrdinal[i])).ToArray();
        double maxDeviation=0,maxFacet=0,maxNormal=0,maxPlane=0;
        int curved=0,flat=0;
        for(int i=0;i<m.TriangleCount;i++)
        {
            string id=sourceByOrdinal[m.FaceIndices[i]];
            var face=g.SourceFaces[id];
            var ai=m.TriangleIndices[3*i];var bi=m.TriangleIndices[3*i+1];var ci=m.TriangleIndices[3*i+2];
            var a=m.Positions[ai];var b=m.Positions[bi];var c=m.Positions[ci];
            var facet=Oracle.FacetNormal(a,b,c);
            bool forward=face.Orientation==FaceOrientation.Forward;
            if(face.Surface is Cylinder3D cylinder)
            {
                curved++;
                // Reference is the known analytic pose, not producer-estimated radius or axis.
                Near(R,cylinder.Radius,1e-8);
                var d=Oracle.Cylinder(a,b,c,O,N,R);
                maxDeviation=Math.Max(maxDeviation,d.Maximum);
                foreach(int index in new[]{ai,bi,ci})
                {
                    var reference=Oracle.CylinderNormal(m.Positions[index],O,N,forward);
                    CheckNormal(index,reference,facet);
                }
            }
            else
            {
                flat++;
                Assert.IsType<Plane3D>(face.Surface);
                var reference=Oracle.PlaneNormal(N,id=="#10");
                var d=Oracle.Plane(a,b,c,id=="#10"?Top:O,N,id=="#10");
                maxPlane=Math.Max(maxPlane,d.Maximum);
                foreach(int index in new[]{ai,bi,ci})CheckNormal(index,reference,facet);
            }
        }
        void CheckNormal(int index,MeshPoint reference,MeshPoint facet)
        {
            var supplied=Oracle.CompareNormal(m.Normals[index],reference);
            Near(0,supplied.LengthSquaredError,1e-10);
            Near(0,supplied.AngleRadians,1e-8);
            maxNormal=Math.Max(maxNormal,supplied.AngleRadians);
            double theta=Oracle.CompareNormal(facet,reference).AngleRadians;
            Assert.True(theta<Math.PI/2);
            maxFacet=Math.Max(maxFacet,theta);
        }
        Assert.Equal(curved,flat);Assert.True(curved>0);
        Assert.InRange(maxDeviation,0d,budget);
        Assert.InRange(maxPlane,0d,1e-8);
        if(angleLimit is double requested)Assert.InRange(maxFacet,0d,requested);

        // Import has already qualified millimetre geometry. Relabel the
        // untagged producer snapshot for the independent test-only trim audit;
        // no publication, position changes or provenance fabrication.
        var auditMesh=new MeshSnapshot(m.Revision,MeshLengthUnit.Millimetre,m.Frame,
            m.Positions.ToArray(),m.TriangleIndices.ToArray(),m.Normals.ToArray(),remapped);
        var coverage=IndependentTrimCoverage.VerifyAnalyticCylinder(auditMesh,O,N,U,R,H,budget);
        Assert.Equal(4,coverage.Length);
        for(int i=0;i<4;i++)Near(2500*Math.PI,coverage[i].ExpectedArea,1e-6);
        string record=FormattableString.Invariant($"OBLIQUE_PRODUCER_PASS explicit={(explicitAngle?1:0)} triangles={m.TriangleCount} faces={coverage.Length} radial_mm={maxDeviation:R} plane_mm={maxPlane:R} normal_rad={maxNormal:R} facet_rad={maxFacet:R} chord_mm={budget:R}");
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"oblique-producer-{(explicitAngle?1:0)}.txt"),record+Environment.NewLine);
        }
    }

    [Fact]
    public void SelectedMinimumRadiusFlagsButDoesNotChangeActualGeometry()
    {
        var g=Reference();var solid=g.Assembly.Solid;
        var a=CanonicalCylinderSolidTessellator.CreateOrientedParametric(solid,Guid.NewGuid(),new(2,Chord),default);
        var b=CanonicalCylinderSolidTessellator.CreateOrientedParametric(solid,Guid.NewGuid(),new(60,Chord),default);
        Assert.False(a.Tolerance.BelowSelectedMachinableRadius);Assert.True(b.Tolerance.BelowSelectedMachinableRadius);
        Assert.Null(a.Tolerance.ExplicitAngularLimitRadians);Assert.Null(b.Tolerance.ExplicitAngularLimitRadians);
        Assert.Equal(a.Tolerance.LocalChordBudgetMillimetres,b.Tolerance.LocalChordBudgetMillimetres);
        Assert.Equal(a.Result.Mesh.Positions.ToArray(),b.Result.Mesh.Positions.ToArray());
        Assert.Equal(a.Result.Mesh.TriangleIndices.ToArray(),b.Result.Mesh.TriangleIndices.ToArray());
        Assert.Equal(a.Result.Mesh.Normals.ToArray(),b.Result.Mesh.Normals.ToArray());
        Assert.Equal(a.Result.Mesh.FaceIndices.ToArray(),b.Result.Mesh.FaceIndices.ToArray());
    }

    [Fact]
    public void ExplicitOrientedProducerRetainsScopeAndCancellationControls()
    {
        var g=Reference();
        Assert.Throws<ArgumentException>(()=>CanonicalCylinderSolidTessellator.CreateParametric(
            g.Assembly.Solid,Guid.NewGuid(),new(2,Chord),default));
        var prism=Import(Path.Combine("TestData","Step","Golden","T001_PRISM.step"));
        Assert.Equal("CYL_SCOPE",Assert.Throws<ArgumentException>(()=>
            CanonicalCylinderSolidTessellator.CreateOrientedParametric(prism.Assembly.Solid,Guid.NewGuid(),new(2,Chord),default)).Message);
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(()=>CanonicalCylinderSolidTessellator.CreateOrientedParametric(
            g.Assembly.Solid,Guid.NewGuid(),new(2,Chord),cancelled.Token));
    }
}
