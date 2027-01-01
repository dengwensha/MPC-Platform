using System.Numerics;
using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;

namespace MPC.StepMesh.Probe.Tests;

// CPU arithmetic witnesses using actual S04B buffers. Matrix4x4 is a
// Float32 translation model of the stock shader order, not a GPU capture.
public sealed class CommonCameraCompositionTests
{
    private const double Q=1.0/1048576;
    private const double O=900000;

    private static AdaptiveRegionalPositionCandidate Disconnected()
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
        Assert.Equal(32*Q,c.Plan.Regions[0].Origin.X);
        Assert.Equal(64*Q,c.Plan.Regions[1].Origin.X);
        return c;
    }

    private static RegionalOracleVertex At(AdaptiveRegionalPositionCandidate candidate,int region,int sourceIndex)
    {
        var b=candidate.Buffers[region];
        for(int i=0;i<b.SourceIndices.Count;i++)
            if(b.SourceIndices[i]==sourceIndex)
            {
                var p=b.Positions[i];
                return new(candidate.Plan.Regions[region].Origin,p.X,p.Y,p.Z);
            }
        throw new InvalidOperationException("TEST_SOURCE_INDEX");
    }

    // Approximate the translation-only stage of stock mWorld; compare in
    // a common scene whose origin is the chosen camera anchor.
    private static Vector3 Translate(RegionalOracleVertex p,MeshPoint anchor)
    {
        var m=Matrix4x4.CreateTranslation((float)(p.Origin.X-anchor.X),
            (float)(p.Origin.Y-anchor.Y),(float)(p.Origin.Z-anchor.Z));
        return Vector3.Transform(new Vector3(p.X,p.Y,p.Z),m);
    }

    // Equivalent identity-orientation local-eye subtraction before projection.
    private static Vector3 SubtractLocalEye(RegionalOracleVertex p,MeshPoint eye)=>
        new Vector3(p.X,p.Y,p.Z)-new Vector3((float)(eye.X-p.Origin.X),
            (float)(eye.Y-p.Origin.Y),(float)(eye.Z-p.Origin.Z));

    // Diagnostic only: for these exact binary witnesses, perform the common
    // coordinate composition in double and round once at the end.
    private static Vector3 RoundOnce(RegionalOracleVertex p,MeshPoint anchor)=>
        new((float)((p.Origin.X-anchor.X)+(double)p.X),
            (float)((p.Origin.Y-anchor.Y)+(double)p.Y),
            (float)((p.Origin.Z-anchor.Z)+(double)p.Z));

    [Fact]
    public void StockFloatWorldTranslationCollapsesBothLocallyValidFacets()
    {
        var c=Disconnected();
        for(int r=0;r<2;r++)
        {
            var a=At(c,r,3*r); var b=At(c,r,3*r+1); var d=At(c,r,3*r+2);
            Assert.True(IndependentRegionalPrecisionOracle.PreservesOrientation(
                c.Plan.Source.Positions[3*r],c.Plan.Source.Positions[3*r+1],c.Plan.Source.Positions[3*r+2],a,b,d));
            Assert.Equal(8*Q,(double)b.X-a.X);
            Assert.Equal(Translate(a,default),Translate(b,default));
        }
    }

    [Fact]
    public void CommonCameraRebasePreservesNearFacetButCannotProveBoth()
    {
        var c=Disconnected();
        for(int near=0;near<2;near++)
        {
            int far=1-near;
            MeshPoint anchor=new(near==0?-O:O,0,0);
            var a=Translate(At(c,near,3*near),anchor);
            var b=Translate(At(c,near,3*near+1),anchor);
            Assert.Equal(8*Q,(double)b.X-a.X);
            Assert.Equal(Translate(At(c,far,3*far),anchor),Translate(At(c,far,3*far+1),anchor));
        }
    }

    [Fact]
    public void ExactModelSeamCanBecomeTwoDistinctFloatCommonPositions()
    {
        var c=Connected();
        var a=At(c,0,0); var b=At(c,1,0);
        Assert.True(IndependentRegionalPrecisionOracle.SameReconstructedPoint(a,b));
        var anchor=new MeshPoint(128+41*Q,0,0);
        var pa=Translate(a,anchor); var pb=Translate(b,anchor);
        Assert.Equal(-128-48*Q,(double)pa.X);
        Assert.Equal(-128-32*Q,(double)pb.X);
        Assert.Equal(16*Q,Math.Abs((double)pa.X-pb.X));
        // Separate position budgets still would not prove a common seam.
        Assert.True(Math.Abs(pa.X+anchor.X)<1e-5);
        Assert.True(Math.Abs(pb.X+anchor.X)<1e-5);
        Assert.Equal(pa.Y,pb.Y); Assert.Equal(pa.Z,pb.Z);
    }

    [Fact]
    public void FloatPerRegionLocalEyeAloneDoesNotRepairCommonSeam()
    {
        var c=Connected();
        var a=At(c,0,0); var b=At(c,1,0);
        MeshPoint eye=new(128+41*Q,0,0);
        Assert.Equal(Translate(a,eye),SubtractLocalEye(a,eye));
        Assert.Equal(Translate(b,eye),SubtractLocalEye(b,eye));
        Assert.NotEqual(SubtractLocalEye(a,eye),SubtractLocalEye(b,eye));
    }

    [Fact]
    public void DoubleCompositionWithOneFinalRoundingRepairsThisExactSeamWitness()
    {
        var c=Connected();
        var anchor=new MeshPoint(128+41*Q,0,0);
        foreach(int sourceIndex in new[]{0,1})
        {
            var a=At(c,0,sourceIndex); var b=At(c,1,sourceIndex);
            Assert.True(IndependentRegionalPrecisionOracle.SameReconstructedPoint(a,b));
            var source=c.Plan.Source.Positions[sourceIndex];
            var expected=new Vector3((float)(source.X-anchor.X),(float)(source.Y-anchor.Y),(float)(source.Z-anchor.Z));
            Assert.Equal(expected,RoundOnce(a,anchor));
            Assert.Equal(expected,RoundOnce(b,anchor));
        }
    }

    [Fact]
    public void OneFinalBinary32RoundingStillCannotPreserveFarThinFacet()
    {
        var c=Disconnected();
        MeshPoint anchor=new(-O,0,0);
        var a=At(c,1,3); var b=At(c,1,4);
        Assert.Equal(8*Q,c.Plan.Source.Positions[4].X-c.Plan.Source.Positions[3].X);
        Assert.Equal(RoundOnce(a,anchor),RoundOnce(b,anchor));
        Assert.Equal((float)(2*O),RoundOnce(a,anchor).X);
        // A single representable camera-relative point is not enough to
        // recover both authoritative vertices or the original winding.
    }
}
