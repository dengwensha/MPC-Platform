using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;
using MPC.Viewer.Rendering;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalPartitionAudit;

namespace MPC.StepMesh.Probe.Tests;

public sealed class SingleRegionPositionCandidateTests
{
    private const double Q=1.0/1048576;

    private static MeshSnapshot Triangle(MeshPoint a,MeshPoint b,MeshPoint c,MeshLengthUnit unit=MeshLengthUnit.Millimetre) =>
        new(Guid.NewGuid(),unit,MeshCoordinateFrame.RightHandedZUp,[a,b,c],[0,1,2],
            [new(0,0,1),new(0,0,1),new(0,0,1)],[7]);

    // Adapt actual produced buffers to the untrusted oracle record. No cast or
    // local-coordinate recomputation here; original triangle/face arrays are reused.
    private static RegionalTriangleCandidate[] Records(SingleRegionPositionCandidate result)
    {
        var source=result.Plan.Source;
        var origin=result.Plan.Regions[0].Origin;
        var rows=new RegionalTriangleCandidate[source.TriangleCount];
        RegionalOracleVertex At(int index)
        {
            var local=result.Positions[index];
            return new(origin,local.X,local.Y,local.Z);
        }
        for (int i=0;i<rows.Length;i++)
        {
            int at=3*i;
            rows[i]=new(0,i,source.FaceIndices[i],At(source.TriangleIndices[at]),
                At(source.TriangleIndices[at+1]),At(source.TriangleIndices[at+2]));
        }
        return rows;
    }

    private static SingleRegionPositionCandidate Verify(MeshSnapshot source)
    {
        var before=source.Positions.ToArray();
        var triangles=source.TriangleIndices.ToArray();
        var faces=source.FaceIndices.ToArray();
        var normals=source.Normals.ToArray();
        var result=SingleRegionPositionCandidate.Create(source);
        Assert.Same(source,result.Plan.Source);
        Assert.Single(result.Plan.Regions);
        Assert.Equal(source.Positions.Count,result.Positions.Count);
        Assert.Null(Audit(source,result.Plan,Records(result)));
        Assert.Equal(before,source.Positions.ToArray());
        Assert.Equal(triangles,source.TriangleIndices.ToArray());
        Assert.Equal(faces,source.FaceIndices.ToArray());
        Assert.Equal(normals,source.Normals.ToArray());
        return result;
    }

    [Fact]
    public void LargePositiveAndNegativeOffsetsPreserveThinFacet()
    {
        foreach(double offset in new[]{900000d,-900000d})
        {
            var source=Triangle(new(offset,0,0),new(offset+8*Q,0,0),new(offset,1,0));
            var result=Verify(source);
            Assert.Equal(8*Q,(double)result.Positions[1].X-result.Positions[0].X);
        }
    }

    [Fact]
    public void DeterministicMidpointAndImmutableBuffers()
    {
        var source=Triangle(new(10,20,30),new(12,20,30),new(10,24,30));
        var first=Verify(source);
        var second=Verify(source);
        Assert.Equal(new MeshPoint(11,22,30),first.Plan.Regions[0].Origin);
        Assert.Equal(first.Plan.Regions[0].Origin,second.Plan.Regions[0].Origin);
        Assert.Equal(first.Positions.ToArray(),second.Positions.ToArray());
        Assert.Throws<NotSupportedException>(()=>((IList<RegionalLocalPosition>)first.Positions)[0]=default);
    }

    [Fact]
    public void LargeExactlyRepresentableSpanIsNotRejectedByArbitrarySizeLimit()
    {
        Verify(Triangle(new(-2000,0,0),new(2000,0,0),new(0,1,0)));
    }

    [Fact]
    public void InexactLargeSpanFailsClosedInsteadOfRelaxingBudget()
    {
        var source=Triangle(new(-1000,0,0),new(1000,0,0),new(999+12*Q,1,0));
        Assert.Equal("REGION_POSITION_PRECISION",
            Assert.Throws<InvalidOperationException>(()=>SingleRegionPositionCandidate.Create(source)).Message);
    }

    [Fact]
    public void UnsupportedLayoutFailsBeforeCandidatePublication()
    {
        var source=Triangle(default,new(1,0,0),new(0,1,0),MeshLengthUnit.Metre);
        Assert.Throws<ArgumentException>(()=>SingleRegionPositionCandidate.Create(source));
    }

    private static void VerifyFixture(string name)
    {
        using var stream=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden",name+".step"));
        var result=StepMeshPreviewService.CreateViewerFromStream(stream);
        var preview=Assert.IsType<StepMeshPreview>(result.Preview);
        var source=preview.Mesh;
        var before=StepMeshContentFingerprint.Compute(source);
        Verify(source);
        Assert.Equal(before,StepMeshContentFingerprint.Compute(source));
    }

    [Fact]
    public void ActualPlanarFixturePassesIndependentAudit()=>VerifyFixture("T001_PRISM");

    [Fact]
    public void ActualCylinderFixturePassesIndependentAudit()=>VerifyFixture("T003_CYLINDER");

    [Fact]
    public void ActualSphereFixturePassesIndependentAudit()=>VerifyFixture("T002_SPHERE");

    [Fact]
    public void ActualObliqueConeHeadlessProducerPassesIndependentAudit()
    {
        var path=Path.Combine(AppContext.BaseDirectory,"TestData","RU-QuarterCone-5-Oblique.step");
        var imported=StepCanonicalGeometryPreviewService.ImportCaptured(File.ReadAllBytes(path));
        var g=Assert.IsType<StepCanonicalGeometryPreview>(imported.Geometry);
        var raw=CanonicalConicalSolidTessellator.Create(g.Assembly.Solid,Guid.NewGuid(),new(0.1,0.005,8*Math.PI/180),default).Mesh;
        var source=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,
            raw.Positions.ToArray(),raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
        var before=StepMeshContentFingerprint.Compute(source);
        Verify(source);
        Assert.Equal(before,StepMeshContentFingerprint.Compute(source));
    }

    [Fact]
    public void IndependentAuditDetectsTamperingAfterRealCandidateCreation()
    {
        var source=Triangle(new(900000,0,0),new(900001,0,0),new(900000,1,0));
        var result=Verify(source);
        var rows=Records(result);
        var t=rows[0];
        rows[0]=t with {A=t.A with {X=t.A.X+0.1f}};
        Assert.Equal("REGION_AUDIT_POSITION",Audit(source,result.Plan,rows));
    }
}
