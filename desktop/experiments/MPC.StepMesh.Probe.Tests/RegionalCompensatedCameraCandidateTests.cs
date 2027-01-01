using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;

namespace MPC.StepMesh.Probe.Tests;

public sealed class RegionalCompensatedCameraCandidateTests
{
    private const double Q=1.0/1048576;
    private const double O=900000;

    private static AdaptiveRegionalPositionCandidate Separated()
    {
        var s=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(-O,0,0),new(-O+8*Q,0,0),new(-O,1,0),new(O,0,0),new(O+8*Q,0,0),new(O,1,0)],
            [0,1,2,3,4,5],Enumerable.Repeat(new MeshPoint(0,0,1),6).ToArray(),[4,7]);
        var c=AdaptiveRegionalPositionCandidate.Create(s);
        Assert.Equal(2,c.Plan.Regions.Count);
        return c;
    }

    private static AdaptiveRegionalPositionCandidate Connected()
    {
        var s=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(0,1,0),new(-O+32*Q,0,0),new(O+64*Q,1,0)],
            [0,1,2,1,0,3],Enumerable.Repeat(new MeshPoint(0,0,1),4).ToArray(),[4,7]);
        var c=AdaptiveRegionalPositionCandidate.Create(s);
        Assert.Equal(2,c.Plan.Regions.Count);
        return c;
    }

    private static RegionalCompensatedPoint Verify(MeshPoint origin,MeshPoint anchor,RegionalLocalPosition local)
    {
        var candidate=RegionalCompensatedCameraCandidate.Prepare(origin,anchor);
        var p=candidate.Compose(local);
        Assert.True(IndependentRegionalPrecisionOracle.CameraExpansionMatches(
            new(origin,local.X,local.Y,local.Z),anchor,
            new(p.X.High,p.Y.High,p.Z.High),new(p.X.Low,p.Y.Low,p.Z.Low)));
        return p;
    }

    private static RegionalCompensatedPoint At(AdaptiveRegionalPositionCandidate c,int region,int sourceIndex,MeshPoint anchor)
    {
        var b=c.Buffers[region];
        for(int i=0;i<b.SourceIndices.Count;i++)
            if(b.SourceIndices[i]==sourceIndex)
                return Verify(c.Plan.Regions[region].Origin,anchor,b.Positions[i]);
        throw new InvalidOperationException("TEST_SOURCE_INDEX");
    }

    [Fact]
    public void TwoFloatsPreserveSeparatedThinRegionsAtWorldAnchor()
    {
        var c=Separated();
        for(int r=0;r<2;r++)
        {
            var a=At(c,r,3*r,default); var b=At(c,r,3*r+1,default);
            Assert.Equal(a.X.High,b.X.High);
            Assert.Equal(8*Q,(double)b.X.Low-a.X.Low);
            Assert.NotEqual(a,b);
        }
    }

    [Fact]
    public void MovingAnchorNearEitherRegionPreservesBothExactExpansions()
    {
        var c=Separated();
        foreach(double anchorX in new[]{-O,O})
            for(int r=0;r<2;r++)
            {
                var anchor=new MeshPoint(anchorX,0,0);
                var a=At(c,r,3*r,anchor); var b=At(c,r,3*r+1,anchor);
                Assert.Equal(8*Q,((double)b.X.High-a.X.High)+((double)b.X.Low-a.X.Low));
            }
    }

    [Fact]
    public void BothCopiesOfExactSharedEdgeProduceIdenticalCanonicalPairs()
    {
        var c=Connected();
        var anchor=new MeshPoint(128+41*Q,0,0);
        foreach(int sourceIndex in new[]{0,1})
        {
            var a=At(c,0,sourceIndex,anchor);
            var b=At(c,1,sourceIndex,anchor);
            Assert.Equal(a,b);
            Assert.Equal(-128-48*Q,(double)a.X.High);
            Assert.Equal(7*Q,(double)a.X.Low);
        }
    }

    [Fact]
    public void PrematureFloatFlatteningLosesFarDetailEvenWithExactPair()
    {
        var c=Separated();
        MeshPoint anchor=new(-O,0,0);
        var a=At(c,1,3,anchor); var b=At(c,1,4,anchor);
        Assert.NotEqual(a,b);
        Assert.Equal(a.X.High+a.X.Low,b.X.High+b.X.Low);
        Assert.Equal(8*Q,(double)b.X.Low-a.X.Low);
    }

    [Fact]
    public void TranslationThatNeedsMoreThanTwoFloatsIsRejected()
    {
        var o=new MeshPoint(1+Math.ScaleB(1,-25)+Math.ScaleB(1,-52),0,0);
        Assert.Equal("REGION_CAMERA_EXPANSION_UNREPRESENTABLE",
            Assert.Throws<InvalidOperationException>(()=>RegionalCompensatedCameraCandidate.Prepare(o,default)).Message);
    }

    [Fact]
    public void UnrepresentableThreeTermFloatCompositionIsRejected()
    {
        var c=RegionalCompensatedCameraCandidate.Prepare(new(1+Math.ScaleB(1,-30),0,0),default);
        Assert.Equal("REGION_CAMERA_EXPANSION_UNREPRESENTABLE",
            Assert.Throws<InvalidOperationException>(()=>c.Compose(new((float)Math.ScaleB(1,-60),0,0))).Message);
    }

    [Fact]
    public void NonfiniteOrOverflowInputsFailClosed()
    {
        foreach(var o in new[]{new MeshPoint(double.NaN,0,0),new MeshPoint(double.MaxValue,0,0)})
            Assert.Equal("REGION_CAMERA_EXPANSION_UNREPRESENTABLE",
                Assert.Throws<InvalidOperationException>(()=>RegionalCompensatedCameraCandidate.Prepare(o,new(-double.MaxValue,0,0))).Message);
        var c=RegionalCompensatedCameraCandidate.Prepare(default,default);
        Assert.Throws<InvalidOperationException>(()=>c.Compose(new(float.PositiveInfinity,0,0)));
    }

    [Fact]
    public void InitialBinary64SubtractionResidualIsNotDiscarded()
    {
        var anchor=new MeshPoint(Math.ScaleB(1,-100),0,0);
        var p=Verify(new(1,0,0),anchor,default);
        Assert.Equal(1f,p.X.High);
        Assert.Equal((float)-anchor.X,p.X.Low);
        Assert.False(IndependentRegionalPrecisionOracle.CameraExpansionMatches(
            new(new(1,0,0),0,0,0),anchor,new(1,0,0),default));
    }

    [Fact]
    public void MixedSignCancellationAndRepeatedCompositionAreExact()
    {
        var o=new MeshPoint(O+4*Q,-O-4*Q,31*Q);
        var anchor=new MeshPoint(O,-O,32*Q);
        var local=new RegionalLocalPosition((float)(-4*Q),(float)(4*Q),(float)Q);
        var actual=Verify(o,anchor,local);
        Assert.Equal(default(RegionalCompensatedPoint),actual);
        Assert.Equal(actual,Verify(o,anchor,local));
        Assert.Equal(new RegionalFloatPair(0,0),actual.X);
    }
}
