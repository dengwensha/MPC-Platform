using MPC.Mesh.Contract;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalPrecisionOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentRegionalPrecisionOracleTests
{
    private const double Q = 1.0/1048576;

    private static RegionalOracleVertex V(MeshPoint origin, float x=0, float y=0, float z=0) =>
        new(origin,x,y,z);

    [Fact]
    public void LocalOriginRetainsDetailAtLargePositiveAndNegativeOffsets()
    {
        foreach (double offset in new[] {900000d,-900000d})
        {
            var source = new MeshPoint(offset+12*Q,0,0);
            Assert.False(PositionWithinBudget(source,V(default,(float)source.X)));
            Assert.True(PositionWithinBudget(source,V(new(offset,0,0),(float)(12*Q))));
        }
    }

    [Fact]
    public void BinaryThresholdCasesAgreeWithIndependentExpectedDecisions()
    {
        foreach (var item in new[] {(255d,true),(257d,false),(300d,false),(512d,false)})
        {
            var source = new MeshPoint(item.Item1+12*Q,0,0);
            Assert.Equal(item.Item2,PositionWithinBudget(source,V(default,(float)source.X)));
            Assert.True(PositionWithinBudget(source,V(new(item.Item1,0,0),(float)(12*Q))));
        }
    }

    [Fact]
    public void PositionBudgetIsComponentWiseAndExactAtExistingBinaryLimit()
    {
        Assert.True(PositionWithinBudget(new(1e-5,0,0),V(default)));
        Assert.False(PositionWithinBudget(new(Math.BitIncrement(1e-5),0,0),V(default)));
        Assert.True(PositionWithinBudget(new(8*Q,8*Q,8*Q),V(default)));
        Assert.False(PositionWithinBudget(new(0,0,12*Q),V(default)));
    }

    [Fact]
    public void ExactModelReconstructionDoesNotHideErrorThroughDoubleRounding()
    {
        var source = new MeshPoint(double.MaxValue,0,0);
        Assert.True(PositionWithinBudget(source,V(source)));
        Assert.False(PositionWithinBudget(source,V(source,1)));
        Assert.False(SameReconstructedPoint(V(source),V(source,1)));
    }

    [Fact]
    public void SameSharedPointCanUseDifferentOrigins()
    {
        Assert.True(SameReconstructedPoint(V(new(125,0,0),0.25f),V(new(126,0,0),-0.75f)));
        Assert.True(SameReconstructedPoint(V(default,-0f),V(default,0f)));
    }

    [Fact]
    public void IndependentlyAdmittedSharedVertexCanStillDisagree()
    {
        var source = new MeshPoint(125+5*Q,0,0);
        var a = V(default,(float)(125+8*Q));
        var b = V(new(200+Q,0,0),-75);
        Assert.True(PositionWithinBudget(source,a));
        Assert.True(PositionWithinBudget(source,b));
        Assert.False(SameReconstructedPoint(a,b));
    }

    [Fact]
    public void ThinFacetDirectCastCanCollapseThoughEveryPositionPasses()
    {
        var a = new MeshPoint(0,0,900000);
        var b = new MeshPoint(1,0,900000);
        var c = new MeshPoint(0,0,900000+8*Q);
        var ra = V(default,0,0,900000);
        var rb = V(default,1,0,900000);
        var rc = V(default,0,0,900000);
        Assert.True(PositionWithinBudget(a,ra));
        Assert.True(PositionWithinBudget(b,rb));
        Assert.True(PositionWithinBudget(c,rc));
        Assert.False(PreservesOrientation(a,b,c,ra,rb,rc));
        var origin = new MeshPoint(0,0,900000);
        Assert.True(PreservesOrientation(a,b,c,V(origin),V(origin,1),V(origin,0,0,(float)(8*Q))));
    }

    [Fact]
    public void ReversedAndDegenerateTrianglesAreRejected()
    {
        MeshPoint a = new(0,0,0), b = new(1,0,0), c = new(0,1,0);
        var u = V(default); var v = V(default,1); var w = V(default,0,1);
        Assert.True(PreservesOrientation(a,b,c,u,v,w));
        Assert.False(PreservesOrientation(a,b,c,u,w,v));
        Assert.False(PreservesOrientation(a,b,c,u,v,v));
        Assert.False(PreservesOrientation(a,b,b,u,v,w));
    }

    [Fact]
    public void SubnormalDyadicDifferencesAreNotSilentlyZero()
    {
        Assert.False(SameReconstructedPoint(V(new(double.Epsilon,0,0)),V(default)));
        Assert.True(PositionWithinBudget(new(double.Epsilon,0,0),V(default)));
        Assert.True(SameReconstructedPoint(V(new((double)float.Epsilon,0,0)),V(default,float.Epsilon)));
    }

    [Fact]
    public void NonfiniteInputsFailClosed()
    {
        var good = V(default);
        foreach (float bad in new[] {float.NaN,float.PositiveInfinity,float.NegativeInfinity})
        {
            var invalid = V(default,bad);
            Assert.False(PositionWithinBudget(default,invalid));
            Assert.False(SameReconstructedPoint(good,invalid));
            Assert.False(PreservesOrientation(default,new(1,0,0),new(0,1,0),good,V(default,1),invalid));
        }
        Assert.False(PositionWithinBudget(new(double.NaN,0,0),good));
        Assert.False(PositionWithinBudget(default,V(new(double.PositiveInfinity,0,0))));
    }
}
