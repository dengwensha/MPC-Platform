using System;
using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;

namespace MPC.StepMesh.Probe.Tests;

public sealed class CameraDepthRangeCandidateTests
{
    private static readonly MeshBounds Wide=new(new(-2500,-2500,-4),new(2500,2500,4));

    // Independent reference: enumerate coordinates and project with decimal
    // products before double division, rather than the candidate intervals.
    private static CameraDepthRangeCandidate.Range Verify(MeshBounds b,MeshPoint eye,MeshPoint look)
    {
        Assert.True(CameraDepthRangeCandidate.TryCreate(b,eye,look,out var r));
        double norm=Math.Sqrt(look.X*look.X+look.Y*look.Y+look.Z*look.Z);
        foreach(double x in new[]{b.Minimum.X,b.Maximum.X})
        foreach(double y in new[]{b.Minimum.Y,b.Maximum.Y})
        foreach(double z in new[]{b.Minimum.Z,b.Maximum.Z})
        {
            decimal dot=((decimal)x-(decimal)eye.X)*(decimal)look.X+
                ((decimal)y-(decimal)eye.Y)*(decimal)look.Y+((decimal)z-(decimal)eye.Z)*(decimal)look.Z;
            double depth=(double)dot/norm;
            Assert.True(r.Near<depth&&depth<r.Far);
        }
        Assert.True(0<r.Near&&r.Near<r.MinimumDepth&&r.MaximumDepth<r.Far);
        return r;
    }

    [Fact]
    public void OverviewContainsBothPlanes()
    {
        var r=Verify(Wide,new(0,0,12374),new(0,0,-12374));
        Assert.InRange(r.Near,6184f,6186f);
        Assert.InRange(r.Far,24755f,24757f);
    }

    [Fact]
    public void ZoomFitsWithoutRetainingOverviewNearPlane()
    {
        var r=Verify(Wide,new(0,0,773),new(0,0,-773));
        Assert.InRange(r.Near,384f,385f);
        Assert.InRange(r.Far,1553f,1555f);
    }

    [Fact]
    public void ObliqueViewContainsWholeBox()
        =>Verify(new(new(-2500,-1300,-700),new(2500,1300,700)),new(8000,6000,10000),new(-4,-3,-5));

    [Fact]
    public void PanKeepsDepthWhenOnlyEyeXChanges()
    {
        var a=Verify(Wide,new(0,0,12374),new(0,0,-1));
        var b=Verify(Wide,new(1250,0,12374),new(0,0,-1));
        Assert.Equal(a.Near,b.Near);Assert.Equal(a.Far,b.Far);
    }

    [Fact]
    public void OppositeOrbitUsesOppositeSupport()
        =>Verify(new(new(-2500,-900,-100),new(2500,1300,700)),new(-8000,6000,-10000),new(4,-3,5));

    [Fact]
    public void CommonTranslationPreservesChosenPlanes()
    {
        var a=Verify(Wide,new(0,0,12374),new(0,0,-1));
        const double o=10000.125;
        var b=Verify(new(new(-2500+o,-2500+o,-4+o),new(2500+o,2500+o,4+o)),new(o,o,12374+o),new(0,0,-1));
        Assert.Equal(a.Near,b.Near);Assert.Equal(a.Far,b.Far);
    }

    [Fact]
    public void EyeInsideOrLookingAwayDoesNotChooseUnsafePlanes()
    {
        Assert.False(CameraDepthRangeCandidate.TryCreate(Wide,default,new(0,0,-1),out _));
        Assert.False(CameraDepthRangeCandidate.TryCreate(Wide,new(0,0,12374),new(0,0,1),out _));
        Assert.False(CameraDepthRangeCandidate.TryCreate(Wide,new(0,0,4),new(0,0,-1),out _));
    }

    [Fact]
    public void InvalidOrUnrepresentableInputHasNoCandidate()
    {
        Assert.False(CameraDepthRangeCandidate.TryCreate(Wide,new(0,0,12374),default,out _));
        Assert.False(CameraDepthRangeCandidate.TryCreate(Wide,new(0,0,double.NaN),new(0,0,-1),out _));
        Assert.False(CameraDepthRangeCandidate.TryCreate(new(new(1,0,0),default),new(0,0,10),new(0,0,-1),out _));
        Assert.False(CameraDepthRangeCandidate.TryCreate(Wide,new(0,0,1e300),new(0,0,-1),out _));
    }
}
