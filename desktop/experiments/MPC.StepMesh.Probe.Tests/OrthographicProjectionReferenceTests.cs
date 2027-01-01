using System;
using System.Numerics;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalClipOracle;

namespace MPC.StepMesh.Probe.Tests;

// Test-only H02A reference. Decimal is exact for the bounded terminating
// rational fixtures below (including the 3/5,4/5 basis); not a general
// rational arithmetic or GPU error bound. Independent of all Viewer types.
public sealed class OrthographicProjectionReferenceTests
{
    private readonly record struct V(decimal X, decimal Y, decimal Z)
    {
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,decimal b)=>new(a.X*b,a.Y*b,a.Z*b);
        internal decimal Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
    }

    private readonly record struct View(V Eye,V Right,V Up,V Forward,decimal Width,decimal Height,
        decimal OrthoWidth,decimal Focal,decimal Near,decimal Far)
    {
        internal void Validate()
        {
            if(Width<=0||Height<=0||OrthoWidth<=0||Focal<=0||Near<=0||Far<=Near||
                Right.Dot(Right)!=1||Up.Dot(Up)!=1||Forward.Dot(Forward)!=1||
                Right.Dot(Up)!=0||Right.Dot(Forward)!=0||Up.Dot(Forward)!=0)
                throw new ArgumentException("REFERENCE_INVALID_VIEW");
        }

        internal V Project(V p,bool perspective=false)
        {
            Validate();
            var q=p-Eye;
            decimal d=q.Dot(Forward);
            if(d<=0) throw new ArgumentException("REFERENCE_NONPOSITIVE_DEPTH");
            decimal s=perspective?Focal/d:Width/OrthoWidth;
            return new(Width/2+s*q.Dot(Right),Height/2-s*q.Dot(Up),d);
        }

        internal View Pan(decimal x,decimal y)=>this with { Eye=Eye+Right*x+Up*y };
        internal bool Fits(V p)
        {
            var q=Project(p);
            return q.X>=0&&q.X<=Width&&q.Y>=0&&q.Y<=Height&&q.Z>Near&&q.Z<Far;
        }
        internal decimal Depth(decimal d)
        {
            Validate();
            return (d-Near)/(Far-Near);
        }
    }

    private static readonly View Base=new(new(0,0,10),new(1,0,0),new(0,1,0),new(0,0,-1),
        800,400,20,400,1,21);
    private static readonly V P=new(-2,-1,0), Q=new(2,1,-10);
    private static readonly V PanDelta=new(-40,80,0);

    private static bool IsOrthoPan(View before,View after,V p,V q,decimal horizontal,decimal vertical)
    {
        if(before.Right!=after.Right||before.Up!=after.Up||before.Forward!=after.Forward||
            before.OrthoWidth!=after.OrthoWidth||before.Width!=after.Width||before.Height!=after.Height||
            after.Eye!=before.Eye+before.Right*horizontal+before.Up*vertical) return false;
        decimal s=before.Width/before.OrthoWidth;
        var expected=new V(-s*horizontal,s*vertical,0);
        return after.Project(p)-before.Project(p)==expected&&after.Project(q)-before.Project(q)==expected;
    }

    [Fact]
    public void OrthographicPanHasOneDepthIndependentDisplacement()
    {
        var after=Base.Pan(1,2);
        Assert.Equal(new V(320,240,10),Base.Project(P));
        Assert.Equal(new V(480,160,20),Base.Project(Q));
        Assert.Equal(PanDelta,after.Project(P)-Base.Project(P));
        Assert.Equal(PanDelta,after.Project(Q)-Base.Project(Q));
        Assert.True(IsOrthoPan(Base,after,P,Q,1,2));
    }

    [Fact]
    public void MatchedPerspectiveIsDeliberatelyNotAnOrthographicPan()
    {
        var after=Base.Pan(1,2);
        Assert.Equal(Base.Project(P),Base.Project(P,true));
        var near=after.Project(P,true)-Base.Project(P,true);
        var far=after.Project(Q,true)-Base.Project(Q,true);
        Assert.Equal(PanDelta,near);
        Assert.Equal(new V(-20,40,0),far);
        Assert.NotEqual(near,far);
    }

    [Fact]
    public void EdgeVectorAndReversalAndSplitPanAreExact()
    {
        var after=Base.Pan(1,2);
        Assert.Equal(new V(160,-80,10),Base.Project(Q)-Base.Project(P));
        Assert.Equal(Base.Project(Q)-Base.Project(P),after.Project(Q)-after.Project(P));
        Assert.Equal(Base,after.Pan(-1,-2));
        Assert.Equal(after,Base.Pan(0.25m,0.5m).Pan(0.75m,1.5m));
    }

    [Fact]
    public void ObliqueRationalBasisRetainsThePanDisplacement()
    {
        var v=Base with { Right=new(0.6m,0.8m,0),Up=new(0,0,1),Forward=new(-0.8m,0.6m,0) };
        var after=v.Pan(1,2);
        // Both points lie at positive depth in this oblique frame.
        var q=new V(-3,0,-10);
        Assert.Equal(PanDelta,after.Project(P)-v.Project(P));
        Assert.Equal(PanDelta,after.Project(q)-v.Project(q));
        Assert.True(IsOrthoPan(v,after,P,q,1,2));
    }

    [Fact]
    public void CommonOriginCancelsButMeshOnlyShiftDoesNot()
    {
        var o=new V(10000,-10000,10000);
        var world=Base with { Eye=Base.Eye+o };
        Assert.Equal(Base.Project(P),world.Project(P+o));
        Assert.Equal(Base.Project(Q),world.Project(Q+o));
        Assert.Throws<ArgumentException>(()=>Base.Project(P+o));
        var wrong=new V(10000,-10000,0);
        Assert.NotEqual(Base.Project(P),Base.Project(P+wrong));
    }

    [Fact]
    public void RotationAndWidthMutationAreRejectedAsPurePan()
    {
        var after=Base.Pan(1,2);
        var rotated=after with { Right=new(0,1,0),Up=new(-1,0,0) };
        var zoomed=after with { OrthoWidth=10 };
        Assert.False(IsOrthoPan(Base,rotated,P,Q,1,2));
        Assert.False(IsOrthoPan(Base,zoomed,P,Q,1,2));
        Assert.NotEqual(PanDelta,rotated.Project(P)-Base.Project(P));
        Assert.NotEqual(PanDelta,zoomed.Project(P)-Base.Project(P));
    }

    [Fact]
    public void WrongVerticalSignAndDepthMotionCannotSatisfyReference()
    {
        var after=Base.Pan(1,2);
        Assert.Equal(PanDelta,after.Project(P)-Base.Project(P));
        Assert.NotEqual(new V(-40,-80,0),after.Project(P)-Base.Project(P));
        var moved=after with { Eye=after.Eye+new V(0,0,1) };
        Assert.False(IsOrthoPan(Base,moved,P,Q,1,2));
        Assert.NotEqual(PanDelta,moved.Project(P)-Base.Project(P));
    }

    [Fact]
    public void AspectFitKeepsAllCornersAndRejectsTooNarrowWidth()
    {
        var wide=Base with { OrthoWidth=16 };
        var tall=Base with { Width=400,Height=800,OrthoWidth=6 };
        Assert.Equal(16m,2*Math.Max(3m,(wide.Width/wide.Height)*4m));
        Assert.Equal(6m,2*Math.Max(3m,(tall.Width/tall.Height)*4m));
        // Check all corners using cross-multiplied extents, so the tall
        // viewport's repeating decimal scale cannot round a boundary.
        static bool ExtentsFit(View v,decimal x,decimal y)=>
            2*Math.Abs(x)<=v.OrthoWidth&&2*Math.Abs(y)*v.Width<=v.OrthoWidth*v.Height;
        foreach(int x in new[]{-3,3})
        foreach(int y in new[]{-4,4})
        {
            Assert.True(ExtentsFit(wide,x,y));
            Assert.True(ExtentsFit(tall,x,y));
            Assert.True(wide.Fits(new V(x,y,0)));
            Assert.False((wide with { OrthoWidth=8 }).Fits(new V(x,y,0)));
            Assert.False(ExtentsFit(tall with { OrthoWidth=4 },x,y));
            Assert.False(ExtentsFit(wide with { OrthoWidth=6 },x,y));
        }
    }

    [Fact]
    public void DepthOrderingIsIndependentOfPanAndBadPlanesRejectCorners()
    {
        Assert.Equal(0.45m,Base.Depth(Base.Project(P).Z));
        Assert.Equal(0.95m,Base.Depth(Base.Project(Q).Z));
        Assert.Equal(Base.Project(P).Z,Base.Pan(1,2).Project(P).Z);
        Assert.True(Base.Fits(P)&&Base.Fits(Q));
        Assert.False((Base with { Near=10 }).Fits(P));
        Assert.False((Base with { Far=19 }).Fits(Q));
    }

    [Fact]
    public void InvalidReferenceInputsAreRejected()
    {
        foreach(var bad in new[]{Base with { Width=0 },Base with { Height=0 },Base with { OrthoWidth=0 },
            Base with { OrthoWidth=-1 },Base with { Near=0 },Base with { Far=1 },
            Base with { Forward=Base.Up },Base with { Right=new(0,0,0) }})
            Assert.Throws<ArgumentException>(()=>bad.Project(P));
        Assert.Throws<ArgumentException>(()=>Base.Project(Base.Eye));
        var m=Matrix4x4.Identity;
        Assert.Throws<ArgumentException>(()=>Evaluate(new Vector3(float.NaN,0,0),Vector3.Zero,m));
        Assert.Throws<ArgumentException>(()=>Evaluate(new Vector3(float.PositiveInfinity,0,0),Vector3.Zero,m));
    }

    // Synthetic positive-forward clip matrix, width=16, aspect=2,
    // near=2, far=18; these coefficients are exact binary fractions.
    private static Matrix4x4 OrthoClip()=>new(
        0.125f,0,0,0, 0,0.25f,0,0, 0,0,0.0625f,0, 0,0,-0.125f,1);

    [Fact]
    public void DyadicClipHasConstantWAndKnownScreenAndDepthValues()
    {
        var m=OrthoClip();
        var a=Evaluate(new Vector3(2,1,10),Vector3.Zero,m);
        var b=Evaluate(new Vector3(2,1,14),Vector3.Zero,m);
        Assert.Equal(new Vector4(0.25f,0.25f,0.5f,1),a.Rounded());
        Assert.Equal(new Vector4(0.25f,0.25f,0.75f,1),b.Rounded());
        var moved=Evaluate(new Vector3(1,-1,10),Vector3.Zero,m);
        Assert.Equal(new Vector4(0.125f,-0.25f,0.5f,1),moved.Rounded());
        Assert.Equal(a.W,b.W);
        Assert.Equal(a.W,moved.W);
        Assert.True(a.Z<b.Z);
    }

    [Fact]
    public void OrthographicDepthCanStillCollapseDistinctExactSurfaces()
    {
        var m=OrthoClip();
        var a=Evaluate(new Vector3(0,0,10),Vector3.Zero,m);
        var b=Evaluate(new Vector3(0,0,10),new Vector3(0,0,MathF.ScaleB(1,-24)),m);
        Assert.True(a.Z<b.Z);
        Assert.Equal(a.W,b.W);
        Assert.Equal(a.Rounded(),b.Rounded());
    }
}
