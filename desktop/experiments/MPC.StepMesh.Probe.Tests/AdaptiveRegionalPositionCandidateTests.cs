using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalPartitionAudit;

namespace MPC.StepMesh.Probe.Tests;

public sealed class AdaptiveRegionalPositionCandidateTests
{
    private const double Q=1.0/1048576;
    private const double O=900000;

    private static MeshSnapshot Disconnected(double width)=>
        new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(-O,0,0),new(-O+width,0,0),new(-O,1,0),new(O,0,0),new(O+width,0,0),new(O,1,0)],
            [0,1,2,3,4,5],Enumerable.Repeat(new MeshPoint(0,0,1),6).ToArray(),[4,7]);

    private static MeshSnapshot Connected(bool duplicate=false)
    {
        MeshPoint[] points=duplicate
            ? [new(0,0,0),new(0,1,0),new(-O+32*Q,0,0),new(0,1,0),new(0,0,0),new(O+64*Q,1,0)]
            : [new(0,0,0),new(0,1,0),new(-O+32*Q,0,0),new(O+64*Q,1,0)];
        int[] indices=duplicate?[0,1,2,3,4,5]:[0,1,2,1,0,3];
        return new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            points,indices,Enumerable.Repeat(new MeshPoint(0,0,1),points.Length).ToArray(),[4,7]);
    }

    private static RegionalTriangleCandidate[] Records(AdaptiveRegionalPositionCandidate candidate)
    {
        var source=candidate.Plan.Source;
        var rows=new List<RegionalTriangleCandidate>();
        Assert.Equal(candidate.Plan.Regions.Count,candidate.Buffers.Count);
        for(int region=0;region<candidate.Buffers.Count;region++)
        {
            var r=candidate.Plan.Regions[region]; var b=candidate.Buffers[region];
            Assert.Equal(b.SourceIndices.Count,b.Positions.Count);
            Assert.Equal(3*r.TriangleOrdinals.Count,b.TriangleIndices.Count);
            for(int i=0;i<r.TriangleOrdinals.Count;i++)
            {
                int t=r.TriangleOrdinals[i];
                RegionalOracleVertex At(int corner)
                {
                    int local=b.TriangleIndices[3*i+corner];
                    Assert.Equal(source.TriangleIndices[3*t+corner],b.SourceIndices[local]);
                    var p=b.Positions[local];
                    return new(r.Origin,p.X,p.Y,p.Z);
                }
                rows.Add(new(region,t,source.FaceIndices[t],At(0),At(1),At(2)));
            }
        }
        return rows.ToArray();
    }

    private static AdaptiveRegionalPositionCandidate Verify(MeshSnapshot source,int regions)
    {
        var points=source.Positions.ToArray(); var ids=source.TriangleIndices.ToArray();
        var normals=source.Normals.ToArray(); var faces=source.FaceIndices.ToArray();
        var result=AdaptiveRegionalPositionCandidate.Create(source);
        Assert.Same(source,result.Plan.Source);
        Assert.Equal(regions,result.Plan.Regions.Count);
        Assert.Null(Audit(source,result.Plan,Records(result)));
        Assert.Equal(points,source.Positions.ToArray()); Assert.Equal(ids,source.TriangleIndices.ToArray());
        Assert.Equal(normals,source.Normals.ToArray()); Assert.Equal(faces,source.FaceIndices.ToArray());
        return result;
    }

    [Fact]
    public void GlobalPrecisionFailureSplitsWithoutLosingTriangles()=>Verify(Disconnected(32*Q),2);

    [Fact]
    public void GlobalWindingCollapseSplitsEvenWhenComponentBudgetPassed()=>Verify(Disconnected(8*Q),2);

    [Fact]
    public void LargeRepresentableSingleRegionDoesNotSplit()=>Verify(Disconnected(1),1);

    [Fact]
    public void ConnectedSplitHasExactSharedEdgeAndAlternativeOrigins()
    {
        var result=Verify(Connected(),2);
        Assert.Equal(32*Q,result.Plan.Regions[0].Origin.X);
        Assert.Equal(64*Q,result.Plan.Regions[1].Origin.X);
    }

    [Fact]
    public void CoincidentDistinctIndicesAtConnectedFaceBoundaryArePreserved()=>Verify(Connected(true),2);

    [Fact]
    public void IndivisibleTriangleFailsClosed()
    {
        const double step=O+1.0/1024;
        var source=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(step,1,0),new(2*step,0,0)],[0,1,2],
            [new(0,0,-1),new(0,0,-1),new(0,0,-1)],[4]);
        Assert.Equal("REGION_ADAPTIVE_UNREPRESENTABLE",Assert.Throws<InvalidOperationException>(
            ()=>AdaptiveRegionalPositionCandidate.Create(source)).Message);
    }

    [Fact]
    public void RepeatedProductionIsDeterministicAndReadOnly()
    {
        var source=Connected();
        var a=Verify(source,2); var b=Verify(source,2);
        Assert.Equal(Records(a),Records(b));
        for(int i=0;i<a.Buffers.Count;i++)
        {
            Assert.Equal(a.Plan.Regions[i].Origin,b.Plan.Regions[i].Origin);
            Assert.Equal(a.Plan.Regions[i].TriangleOrdinals.ToArray(),b.Plan.Regions[i].TriangleOrdinals.ToArray());
            Assert.Throws<NotSupportedException>(()=>((IList<RegionalLocalPosition>)a.Buffers[i].Positions)[0]=default);
            Assert.Throws<NotSupportedException>(()=>((IList<int>)a.Buffers[i].SourceIndices)[0]=99);
            Assert.Throws<NotSupportedException>(()=>((IList<int>)a.Buffers[i].TriangleIndices)[0]=99);
        }
    }

    [Fact]
    public void IndependentlyValidLeavesWithInexactSharedEdgeFailClosed()
    {
        // Left midpoint fits its position budget but reconstructs shared Y
        // with a 2.5q offset; the right residual-aligned leaf is exact there.
        var source=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(0,1,0),new(-O+16*Q,250+5*Q,0),new(O+48*Q,1,0)],
            [0,1,2,1,0,3],Enumerable.Repeat(new MeshPoint(0,0,1),4).ToArray(),[4,7]);
        Assert.Equal("REGION_ADAPTIVE_SEAM",Assert.Throws<InvalidOperationException>(
            ()=>AdaptiveRegionalPositionCandidate.Create(source)).Message);
    }

    [Fact]
    public void InexactSmallSourcePassesWithoutUnnecessaryPartition()
    {
        var source=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0.1,0.2,0),new(1.1,0.2,0),new(0.3,1.3,0)],[0,1,2],
            Enumerable.Repeat(new MeshPoint(0,0,1),3).ToArray(),[4]);
        Verify(source,1);
    }

    [Fact]
    public void SourceLayoutIsCheckedBeforeProduction()
    {
        var source=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.UnitlessSynthetic,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(1,0,0),new(0,1,0)],[0,1,2]);
        Assert.Equal("source",Assert.Throws<ArgumentException>(()=>AdaptiveRegionalPositionCandidate.Create(source)).ParamName);
    }
}
