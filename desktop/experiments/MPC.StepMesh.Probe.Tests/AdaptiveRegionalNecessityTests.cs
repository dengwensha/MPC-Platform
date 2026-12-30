using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalPartitionAudit;

namespace MPC.StepMesh.Probe.Tests;

// Proof before adaptive producer. All split origins and local buffers below
// are hand-derived analytic witnesses, not a partition algorithm.
public sealed class AdaptiveRegionalNecessityTests
{
    private const double Q=1.0/1048576;
    private const double Offset=900000;

    private static MeshSnapshot Disconnected(double width) =>
        new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(-Offset,0,0),new(-Offset+width,0,0),new(-Offset,1,0),
             new(Offset,0,0),new(Offset+width,0,0),new(Offset,1,0)],
            [0,1,2,3,4,5],Enumerable.Repeat(new MeshPoint(0,0,1),6).ToArray(),[4,7]);

    private static RegionalTriangleCandidate[] ActualSingle(SingleRegionPositionCandidate c)
    {
        var s=c.Plan.Source;
        var o=c.Plan.Regions[0].Origin;
        RegionalOracleVertex At(int index)
        {
            var p=c.Positions[index];
            return new(o,p.X,p.Y,p.Z);
        }
        return Enumerable.Range(0,s.TriangleCount).Select(t=>new RegionalTriangleCandidate(
            0,t,s.FaceIndices[t],At(s.TriangleIndices[3*t]),
            At(s.TriangleIndices[3*t+1]),At(s.TriangleIndices[3*t+2]))).ToArray();
    }

    private static (RegionalCoordinatePlan Plan,RegionalTriangleCandidate[] Rows) DisconnectedWitness(
        MeshSnapshot source,float width)
    {
        MeshPoint a=new(-Offset,0,0),b=new(Offset,0,0);
        var plan=new RegionalCoordinatePlan(source,[new(a,[0]),new(b,[1])]);
        RegionalTriangleCandidate[] rows=
        [
            new(0,0,4,new(a,0,0,0),new(a,width,0,0),new(a,0,1,0)),
            new(1,1,7,new(b,0,0,0),new(b,width,0,0),new(b,0,1,0))
        ];
        return (plan,rows);
    }

    [Fact]
    public void BothDisconnectedThinFacetsNeedRegionsWhenGlobalPrecisionFails()
    {
        var source=Disconnected(32*Q);
        Assert.Equal("REGION_POSITION_PRECISION",
            Assert.Throws<InvalidOperationException>(()=>SingleRegionPositionCandidate.Create(source)).Message);
        var (plan,rows)=DisconnectedWitness(source,(float)(32*Q));
        Assert.Null(Audit(source,plan,rows));
    }

    [Fact]
    public void ComponentBudgetAloneAcceptsCollapsedSingleRegionButSplitProvesWinding()
    {
        var source=Disconnected(8*Q);
        var one=SingleRegionPositionCandidate.Create(source);
        var actual=ActualSingle(one);
        Assert.True(IndependentRegionalPrecisionOracle.PositionWithinBudget(source.Positions[0],actual[0].A));
        Assert.True(IndependentRegionalPrecisionOracle.PositionWithinBudget(source.Positions[1],actual[0].B));
        Assert.Equal(actual[0].A,actual[0].B);
        Assert.Equal("REGION_AUDIT_WINDING",Audit(source,one.Plan,actual));
        var (plan,rows)=DisconnectedWitness(source,(float)(8*Q));
        Assert.Null(Audit(source,plan,rows));
    }

    [Fact]
    public void LargeExactSpanDoesNotRequireSubdivision()
    {
        var source=Disconnected(1);
        var one=SingleRegionPositionCandidate.Create(source);
        Assert.Single(one.Plan.Regions);
        Assert.Null(Audit(source,one.Plan,ActualSingle(one)));
    }

    private static MeshSnapshot Connected() =>
        new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(0,1,0),new(-Offset+32*Q,0,0),new(Offset+64*Q,1,0)],
            [0,1,2,1,0,3],Enumerable.Repeat(new MeshPoint(0,0,1),4).ToArray(),[4,7]);

    private static (RegionalCoordinatePlan Plan,RegionalTriangleCandidate[] Rows) ConnectedWitness(MeshSnapshot source)
    {
        MeshPoint a=new(32*Q,0,0),b=new(64*Q,0,0);
        var plan=new RegionalCoordinatePlan(source,[new(a,[0]),new(b,[1])]);
        RegionalTriangleCandidate[] rows=
        [
            new(0,0,4,new(a,(float)(-32*Q),0,0),new(a,(float)(-32*Q),1,0),new(a,(float)-Offset,0,0)),
            new(1,1,7,new(b,(float)(-64*Q),1,0),new(b,(float)(-64*Q),0,0),new(b,(float)Offset,1,0))
        ];
        return (plan,rows);
    }

    [Fact]
    public void ConnectedSourceMayNeedNonMidpointOriginsWithExactSharedEdge()
    {
        var source=Connected();
        Assert.Equal("REGION_POSITION_PRECISION",
            Assert.Throws<InvalidOperationException>(()=>SingleRegionPositionCandidate.Create(source)).Message);
        var (plan,rows)=ConnectedWitness(source);
        Assert.Null(Audit(source,plan,rows));
        Assert.True(IndependentRegionalPrecisionOracle.SameReconstructedPoint(rows[0].A,rows[1].B));
        Assert.True(IndependentRegionalPrecisionOracle.SameReconstructedPoint(rows[0].B,rows[1].A));
        Assert.NotEqual(plan.Regions[0].Origin,plan.Regions[1].Origin);
    }

    [Fact]
    public void ConnectedSplitMustRejectSubBudgetSeamCrack()
    {
        var source=Connected();
        var (plan,rows)=ConnectedWitness(source);
        Assert.Null(Audit(source,plan,rows));
        var b=rows[1];
        rows[1]=b with { A=b.A with { X=b.A.X+(float)Q } };
        Assert.True(IndependentRegionalPrecisionOracle.PositionWithinBudget(source.Positions[1],rows[1].A));
        Assert.Equal("REGION_AUDIT_SEAM",Audit(source,plan,rows));
    }

    [Fact]
    public void AnIndivisibleTriangleCanHaveNoFeasibleFloatOrigin()
    {
        const double step=Offset+1.0/1024;
        const double budget=1e-5, grid=1.0/32;
        var source=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(step,1,0),new(2*step,0,0)],[0,1,2],
            [new(0,0,-1),new(0,0,-1),new(0,0,-1)],[4]);
        // If each reconstructed X were within budget, pair separations
        // would exceed 900000. At most one of three local floats can lie
        // strictly inside (-450000,450000). The other two have spacing
        // >= 1/32, so their difference is an integer multiple of 1/32.
        // All three source pair differences are farther than 2*budget
        // from that lattice. Origin cancels exactly; contradiction for
        // every finite origin, not merely the midpoint strategy.
        for(int i=0;i<3;i++)
            for(int j=i+1;j<3;j++)
            {
                double d=source.Positions[j].X-source.Positions[i].X;
                Assert.True(d-2*budget>Offset);
                Assert.True(Math.Abs(d-Math.Round(d/grid)*grid)>2*budget);
            }
        Assert.Equal("REGION_POSITION_PRECISION",
            Assert.Throws<InvalidOperationException>(()=>SingleRegionPositionCandidate.Create(source)).Message);
    }
}
