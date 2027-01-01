using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalPartitionAudit;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentRegionalPartitionAuditTests
{
    private const double Q=1.0/1048576;

    private static MeshSnapshot Square(double x=0, bool duplicateVertices=false)
    {
        MeshPoint[] points = duplicateVertices
            ? [new(x,0,0),new(x+1,0,0),new(x+1,1,0),new(x,0,0),new(x+1,1,0),new(x,1,0)]
            : [new(x,0,0),new(x+1,0,0),new(x+1,1,0),new(x,1,0)];
        int[] indices = duplicateVertices ? [0,1,2,3,4,5] : [0,1,2,0,2,3];
        var normals = Enumerable.Repeat(new MeshPoint(0,0,1),points.Length).ToArray();
        return new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            points,indices,normals,[4,7]);
    }

    private static RegionalCoordinatePlan Plan(MeshSnapshot source, MeshPoint first, MeshPoint second) =>
        new(source,[new(first,[0]),new(second,[1])]);

    private static RegionalOracleVertex Local(MeshPoint source, MeshPoint origin) =>
        new(origin,(float)(source.X-origin.X),(float)(source.Y-origin.Y),(float)(source.Z-origin.Z));

    // Synthetic proposal construction for tests, not a production partition producer.
    private static RegionalTriangleCandidate Candidate(RegionalCoordinatePlan plan,int region,int triangle)
    {
        var s=plan.Source;
        var o=plan.Regions[region].Origin;
        int at=3*triangle;
        return new(region,triangle,s.FaceIndices[triangle],
            Local(s.Positions[s.TriangleIndices[at]],o),
            Local(s.Positions[s.TriangleIndices[at+1]],o),
            Local(s.Positions[s.TriangleIndices[at+2]],o));
    }

    [Fact]
    public void SingleRegionAtLargeOffsetPasses()
    {
        var source=Square(900000);
        var plan=new RegionalCoordinatePlan(source,[new(new(900000,0,0),[0,1])]);
        Assert.Null(Audit(source,plan,[Candidate(plan,0,0),Candidate(plan,0,1)]));
    }

    [Fact]
    public void DifferentOriginsCanShareExactReconstructedPoints()
    {
        var source=Square(900000);
        var plan=Plan(source,new(900000,0,0),new(900001,1,0));
        Assert.Null(Audit(source,plan,[Candidate(plan,1,1),Candidate(plan,0,0)]));
    }

    [Fact]
    public void DifferentSourceSnapshotIsRejectedEvenWithEqualGeometry()
    {
        var source=Square();
        var plan=Plan(source,default,default);
        Assert.Equal("REGION_AUDIT_SOURCE",Audit(Square(),plan,[Candidate(plan,0,0),Candidate(plan,1,1)]));
    }

    [Fact]
    public void MissingExtraDuplicateAndOutOfRangeTrianglesFailClosed()
    {
        var source=Square();
        var plan=Plan(source,default,default);
        var a=Candidate(plan,0,0); var b=Candidate(plan,1,1);
        Assert.Equal("REGION_AUDIT_COVERAGE",Audit(source,plan,[a]));
        Assert.Equal("REGION_AUDIT_COVERAGE",Audit(source,plan,[a,b,b]));
        Assert.Equal("REGION_AUDIT_DUPLICATE",Audit(source,plan,[a,a]));
        Assert.Equal("REGION_AUDIT_TRIANGLE_RANGE",Audit(source,plan,[a,b with {TriangleOrdinal=2}]));
    }

    [Fact]
    public void WrongRegionFaceAndOriginAreRejected()
    {
        var source=Square();
        var plan=Plan(source,default,new(1,1,0));
        var a=Candidate(plan,0,0); var b=Candidate(plan,1,1);
        Assert.Equal("REGION_AUDIT_REGION",Audit(source,plan,[a,b with {RegionOrdinal=0}]));
        Assert.Equal("REGION_AUDIT_FACE",Audit(source,plan,[a,b with {FaceOrdinal=4}]));
        Assert.Equal("REGION_AUDIT_ORIGIN",Audit(source,plan,[a,b with {A=b.A with {Origin=default}}]));
    }

    [Fact]
    public void CorrectMetadataCannotAuthorizeChangedGeometry()
    {
        var source=Square();
        var plan=Plan(source,default,default);
        var a=Candidate(plan,0,0); var b=Candidate(plan,1,1);
        Assert.Equal("REGION_AUDIT_POSITION",Audit(source,plan,[a,b with {B=b.B with {X=b.B.X+0.1f}}]));
        Assert.Equal("REGION_AUDIT_POSITION",Audit(source,plan,[a,b with {B=b.B with {X=float.NaN}}]));
    }

    [Fact]
    public void ThinTriangleCollapseRejectedEvenWhenPositionsMeetBudget()
    {
        var source=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,900000),new(1,0,900000),new(0,0,900000+8*Q)],[0,1,2],
            [new(0,-1,0),new(0,-1,0),new(0,-1,0)],[4]);
        var global=new RegionalCoordinatePlan(source,[new(default,[0])]);
        Assert.Equal("REGION_AUDIT_WINDING",Audit(source,global,[Candidate(global,0,0)]));
        var local=new RegionalCoordinatePlan(source,[new(new(0,0,900000),[0])]);
        Assert.Null(Audit(source,local,[Candidate(local,0,0)]));
    }

    [Fact]
    public void ShiftedSharedVertexIndividuallyValidButSeamRejected()
    {
        var source=Square(125+5*Q);
        var plan=Plan(source,default,new(200+Q,0,0));
        var a=Candidate(plan,0,0); var b=Candidate(plan,1,1);
        Assert.True(IndependentRegionalPrecisionOracle.PositionWithinBudget(source.Positions[0],a.A));
        Assert.True(IndependentRegionalPrecisionOracle.PositionWithinBudget(source.Positions[0],b.A));
        Assert.Equal("REGION_AUDIT_SEAM",Audit(source,plan,[a,b]));
    }

    [Fact]
    public void CoincidentButDistinctSourceIndicesAreNotMissedAtFaceBoundary()
    {
        var source=Square(125+5*Q,duplicateVertices:true);
        var plan=Plan(source,default,new(200+Q,0,0));
        Assert.NotEqual(source.TriangleIndices[0],source.TriangleIndices[3]);
        Assert.Equal(source.Positions[source.TriangleIndices[0]],source.Positions[source.TriangleIndices[3]]);
        Assert.Equal("REGION_AUDIT_SEAM",Audit(source,plan,[Candidate(plan,0,0),Candidate(plan,1,1)]));
    }

    [Fact]
    public void ExactlyCoincidentSplitVerticesDoNotRequireWelding()
    {
        var source=Square(900000,duplicateVertices:true);
        var plan=Plan(source,new(900000,0,0),new(900001,1,0));
        Assert.Null(Audit(source,plan,[Candidate(plan,0,0),Candidate(plan,1,1)]));
        Assert.Equal(6,source.Positions.Count);
        Assert.Equal(new[]{4,7},source.FaceIndices.ToArray());
    }
}
