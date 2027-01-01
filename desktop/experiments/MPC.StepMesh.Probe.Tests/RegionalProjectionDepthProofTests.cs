using System.Numerics;
using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalClipOracle;

namespace MPC.StepMesh.Probe.Tests;

// Translation, projection and depth are distinct gates. These are CPU
// mathematical experiments with synthetic float matrices, not Helix/GPU proof.
public sealed class RegionalProjectionDepthProofTests
{
    private const double Q=1.0/1048576;
    private const double O=900000;

    private static (Vector3 High,Vector3 Low) Parts(RegionalCompensatedPoint p)=>
        (new(p.X.High,p.Y.High,p.Z.High),new(p.X.Low,p.Y.Low,p.Z.Low));

    private static AdaptiveRegionalPositionCandidate DiagonalSeparated()
    {
        var s=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(-O,-O,1),new(-O+8*Q,-O,1),new(-O,-O+1,1),
             new(O,O,1),new(O+8*Q,O,1),new(O,O+1,1)],
            [0,1,2,3,4,5],Enumerable.Repeat(new MeshPoint(0,0,1),6).ToArray(),[4,7]);
        var c=AdaptiveRegionalPositionCandidate.Create(s);
        Assert.Equal(2,c.Plan.Regions.Count);
        return c;
    }

    private static RegionalCompensatedPoint At(AdaptiveRegionalPositionCandidate c,int region,int sourceIndex,MeshPoint anchor)
    {
        var b=c.Buffers[region];
        for(int i=0;i<b.SourceIndices.Count;i++)
            if(b.SourceIndices[i]==sourceIndex)
                return RegionalCompensatedCameraCandidate.Prepare(c.Plan.Regions[region].Origin,anchor).Compose(b.Positions[i]);
        throw new InvalidOperationException("TEST_SOURCE_INDEX");
    }

    private static Clip Exact(RegionalCompensatedPoint p,Matrix4x4 m)
    {
        var (h,l)=Parts(p);
        return Evaluate(h,l,m);
    }

    private static Matrix4x4 ObliqueZoom()
    {
        float t=MathF.Sqrt(0.5f),scale=MathF.ScaleB(1,35);
        // Right = (t,-t,0); forward = (t,t,0); vertical = (0,0,1).
        // Synthetic positive-depth perspective with extreme X magnification.
        return new(t*scale,0,t,t, -t*scale,0,t,t, 0,1,0,0, 0,0,-1,0);
    }

    // Limited direct CPU candidate: preserve high and low through each dot.
    // Float products are exact in double, but the double sums are NOT
    // generally exact. The independent oracle exposes cancellation below.
    private static Vector4 SeparateDot(RegionalCompensatedPoint p,Matrix4x4 m)
    {
        var (h,l)=Parts(p);
        float Dot(float a,float b,float c,float d)=>(float)(
            (((double)h.X*a+(double)h.Y*b)+(double)h.Z*c)+
            (((double)l.X*a+(double)l.Y*b)+(double)l.Z*c)+d);
        return new(Dot(m.M11,m.M21,m.M31,m.M41),Dot(m.M12,m.M22,m.M32,m.M42),
            Dot(m.M13,m.M23,m.M33,m.M43),Dot(m.M14,m.M24,m.M34,m.M44));
    }

    [Fact]
    public void ExactClipRoundingHasKnownNormalSubnormalAndOverflowAnswers()
    {
        Assert.Equal(0f,Round(BigInteger.One<<148));
        Assert.Equal(float.Epsilon,Round(BigInteger.One<<149));
        Assert.Equal(2*float.Epsilon,Round(new BigInteger(3)<<148));
        Assert.Equal(-float.Epsilon,Round(-(BigInteger.One<<149)));
        BigInteger one=BigInteger.One<<298;
        Assert.Equal(1f,Round(one+(BigInteger.One<<274)));
        Assert.Equal(MathF.BitIncrement(MathF.BitIncrement(1f)),Round(one+(new BigInteger(3)<<274)));
        Assert.Equal(float.MaxValue,Round(((BigInteger.One<<24)-1)<<402));
        Assert.Equal(float.PositiveInfinity,Round(BigInteger.One<<426));
    }

    [Fact]
    public void ObliquePerspectiveCanMagnifyFarDetailIfLowPartReachesProjection()
    {
        var c=DiagonalSeparated();
        var a=At(c,1,3,default); var b=At(c,1,4,default);
        var m=ObliqueZoom();
        var ea=Exact(a,m); var eb=Exact(b,m);
        Assert.True(ea.W>0&&eb.W>0);
        Assert.Equal(BigInteger.Zero,ea.X);
        Assert.True(eb.X>0);
        var ca=SeparateDot(a,m); var cb=SeparateDot(b,m);
        Assert.Equal(ea.Rounded(),ca);
        Assert.Equal(eb.Rounded(),cb);
        Assert.Equal(0f,ca.X/ca.W);
        // Analytic ratio: common right/forward scale t cancels.
        double expected=Math.ScaleB(1,35)*8*Q/(2*O+8*Q);
        Assert.InRange(Math.Abs(cb.X/cb.W-expected),0,1e-7);
        Assert.InRange(cb.X/cb.W,0.14f,0.15f);
    }

    [Fact]
    public void FlatteningBeforeSameProjectionDestroysMagnifiedGeometry()
    {
        var c=DiagonalSeparated();
        var a=Parts(At(c,1,3,default)); var b=Parts(At(c,1,4,default));
        Assert.Equal(a.High+a.Low,b.High+b.Low);
        var m=ObliqueZoom();
        Assert.Equal(Evaluate(a.High+a.Low,Vector3.Zero,m),Evaluate(b.High+b.Low,Vector3.Zero,m));
    }

    [Fact]
    public void ExactConnectedSeamRemainsEqualThroughCommonProjectiveTransform()
    {
        var s=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(0,1,0),new(-O+32*Q,0,0),new(O+64*Q,1,0)],
            [0,1,2,1,0,3],Enumerable.Repeat(new MeshPoint(0,0,1),4).ToArray(),[4,7]);
        var c=AdaptiveRegionalPositionCandidate.Create(s);
        Assert.Equal(2,c.Plan.Regions.Count);
        var anchor=new MeshPoint(128+41*Q,0,0);
        var m=new Matrix4x4(3,-2,0,0,2,3,0,0,0,0,1,1,0,0,2,4);
        foreach(int sourceIndex in new[]{0,1})
        {
            var a=At(c,0,sourceIndex,anchor); var b=At(c,1,sourceIndex,anchor);
            Assert.Equal(a,b);
            var ea=Exact(a,m); var eb=Exact(b,m);
            Assert.True(ea.W>0);
            Assert.Equal(ea,eb);
            Assert.Equal(ea.Rounded(),SeparateDot(a,m));
            Assert.Equal(eb.Rounded(),SeparateDot(b,m));
        }
    }

    [Fact]
    public void EvenSeparateDoubleDotDoesNotProvideGeneralProjectionProof()
    {
        double scale=Math.ScaleB(1,60);
        var p=RegionalCompensatedCameraCandidate.Prepare(new(scale,1,-scale),default).Compose(default);
        var m=new Matrix4x4(1,0,0,0,1,0,0,0,1,0,0,0,0,0,0,1);
        Assert.Equal(1f,Exact(p,m).Rounded().X);
        Assert.Equal(0f,SeparateDot(p,m).X);
    }

    private static void DepthControl(bool reversed)
    {
        const float near=1,far=2000000;
        float a=reversed?-near/(far-near):far/(far-near);
        float b=reversed?near*far/(far-near):-near*far/(far-near);
        var m=new Matrix4x4(1,0,0,0,0,1,0,0,0,0,a,1,0,0,b,0);
        var candidate=RegionalCompensatedCameraCandidate.Prepare(new(0,0,O),default);
        var p=candidate.Compose(default);
        var q=candidate.Compose(new(0,0,(float)(8*Q)));
        Assert.NotEqual(p,q);
        var ep=Exact(p,m); var eq=Exact(q,m);
        Assert.True(ep.W>0&&eq.W>0);
        int order=(ep.Z*eq.W).CompareTo(eq.Z*ep.W);
        // Exact perspective division ordering; no double rounding of the ratios.
        Assert.Equal(reversed?1:-1,order);
        var rp=ep.Rounded(); var rq=eq.Rounded();
        Assert.Equal(rp.W,rq.W);
        Assert.Equal(rp.Z,rq.Z);
        Assert.Equal(rp.Z/rp.W,rq.Z/rq.W);
        Assert.InRange(rp.Z/rp.W,0f,1f);
    }

    [Fact]
    public void StandardDepthCanCollapseTwoExactlyDistinctSurfaces()=>DepthControl(false);

    [Fact]
    public void ReversedDepthAloneCannotGuaranteeArbitraryDetail()=>DepthControl(true);
}
