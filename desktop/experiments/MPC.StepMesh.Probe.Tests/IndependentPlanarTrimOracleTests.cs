using MPC.Mesh.Contract;
using Xunit.Abstractions;
using static MPC.StepMesh.Probe.Tests.IndependentPlanarTrimOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentPlanarTrimOracleTests
{
    private readonly ITestOutputHelper output;
    public IndependentPlanarTrimOracleTests(ITestOutputHelper output)=>this.output=output;
    private static Point[] Corners()=>[new(0,0),new(4,0),new(3,2),new(0,2)];
    private static int[] Fan(int boundary)=>Enumerable.Range(0,boundary)
        .SelectMany(i=>new[]{i,(i+1)%boundary,boundary}).ToArray();
    private static (Point[] P,int[] I) Trap(int variant)=>variant switch
    {
        0=>(Corners(),[0,1,2,0,2,3]),
        1=>(Corners(),[0,1,3,1,2,3]),
        2=>([new(0,0),new(4,0),new(3,2),new(0,2),new(1,1)],Fan(4)),
        3=>([new(0,0),new(2,0),new(4,0),new(3,2),new(0,2),new(1,1)],Fan(5)),
        _=>throw new ArgumentOutOfRangeException(nameof(variant))
    };
    private static (Point[] P,int[] I) Cap(int variant)=>variant switch
    {
        0=>([new(0,0),new(5,0),new(4,3),new(3,4),new(0,5)],[0,1,2,0,2,3,0,3,4]),
        1=>([new(0,0),new(5,0),new(4,3),new(3,4),new(0,5),new(1,1)],Fan(5)),
        2=>([new(0,0),new(2,0),new(5,0),new(4,3),new(3,4),new(0,5),new(0,2),new(1,1)],Fan(7)),
        _=>throw new ArgumentOutOfRangeException(nameof(variant))
    };
    private static void Certified(IndependentPlanarTrimOracle.Evidence e,double polygonArea,int v,int t,int b,int arcs)
    {
        Assert.Equal(VerificationOutcome.Certified,e.Outcome);
        Assert.Equal("PLANAR_CERTIFIED",e.Code);
        Assert.Equal(v,e.Vertices);Assert.Equal(t,e.Triangles);Assert.Equal(b,e.BoundaryEdges);Assert.Equal(arcs,e.ArcEdges);
        Assert.Equal(Exact(polygonArea)<<1075,e.PolygonAreaNumerator);
    }
    private void Report(string key,string line)
    {
        output.WriteLine(line);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,key),line+Environment.NewLine);}
    }

    [Theory]
    [InlineData(0,4,2,4)]
    [InlineData(1,4,2,4)]
    [InlineData(2,5,4,4)]
    [InlineData(3,6,5,5)]
    public void SameTrapezoidDifferentLayouts(int variant,int v,int t,int b)
    {
        var (p,i)=Trap(variant);
        var e=VerifyConvexQuad(Corners(),p,i);
        Certified(e,7,v,t,b,0);
        Assert.False(e.AnalyticAreaTimesPi);Assert.Equal(e.PolygonAreaNumerator,e.AnalyticAreaNumerator);
        if(variant==3) Report("vc01-planar-trapezoid.txt",
            "VC01_PLANAR_TRAPEZOID_PASS area_mm2=7 vertices=6 triangles=5 boundary_edges=5 interior=1 exact=1");
    }

    [Fact]
    public void ExactTranslationAndIndexPermutationDoNotChangeCoverage()
    {
        var (p,i)=Trap(3);
        Point Move(Point a)=>new(a.X+900000,a.Y-900000);
        var reversed=p.Reverse().Select(Move).ToArray();
        var permuted=i.Chunk(3).Reverse().SelectMany(tri=>new[]{p.Length-1-tri[1],p.Length-1-tri[2],p.Length-1-tri[0]}).ToArray();
        var e=VerifyConvexQuad(Corners().Select(Move).ToArray(),reversed,permuted);
        Certified(e,7,6,5,5,0);
    }

    [Fact]
    public void ThinExactChartIsNotRejectedByAnArbitraryEpsilon()
    {
        double h=Math.ScaleB(1,-40);
        Point[] q=[new(0,0),new(4,0),new(3,h),new(0,h)];
        Certified(VerifyConvexQuad(q,q,[0,1,2,0,2,3]),3.5*h,4,2,4,0);
    }

    [Theory]
    [InlineData(0,5,3,5)]
    [InlineData(1,6,5,5)]
    [InlineData(2,8,7,7)]
    public void QuarterDiskWithAndWithoutInteriorVertices(int variant,int v,int t,int b)
    {
        var (p,i)=Cap(variant);
        var e=VerifyQuarterDisk(5,.3,p,i);
        // Shoelace: 5*3 + (4*4-3*3) + 3*5 = 37.
        // True quarter-disk area is 6.25*pi. Both represented exactly.
        Certified(e,18.5,v,t,b,3);
        Assert.True(e.AnalyticAreaTimesPi);Assert.Equal(Exact(6.25)<<1075,e.AnalyticAreaNumerator);
        if(variant==2) Report("vc01-planar-quarter.txt",
            "VC01_PLANAR_QUARTER_PASS radius_mm=5 chord_budget_mm=0.3 polygon_area_mm2=18.5 analytic_pi_coefficient_mm2=6.25 vertices=8 triangles=7 boundary_edges=7 arcs=3 interior=1 exact=1");
    }

    [Theory]
    [InlineData("reversed")]
    [InlineData("missing")]
    [InlineData("equal-area-overlap")]
    [InlineData("duplicate-coordinate")]
    [InlineData("bad-index")]
    [InlineData("disconnected")]
    [InlineData("wrong-reference")]
    [InlineData("arc-endpoint")]
    [InlineData("arc-budget")]
    public void InvalidCoverageNeverCertifies(string variant)
    {
        var (p,i)=Trap(0);
        var q=Corners();
        IndependentPlanarTrimOracle.Evidence e;
        switch(variant)
        {
            case "reversed": i=[0,2,1,0,2,3];e=VerifyConvexQuad(q,p,i);Assert.Equal("PLANAR_ORIENTATION",e.Code);break;
            case "missing": i=[0,1,2];e=VerifyConvexQuad(q,p,i);break;
            // Both triangles positive; 0-1-2 area 4, 1-2-3 area 3;
            // same total 7 as valid trapezoid but overlap and uncovered area.
            case "equal-area-overlap": i=[0,1,2,1,2,3];e=VerifyConvexQuad(q,p,i);break;
            case "duplicate-coordinate": p=[..p,p[0]];e=VerifyConvexQuad(q,p,i);Assert.Equal("PLANAR_VERTEX_IDENTITY",e.Code);break;
            case "bad-index": i=[0,1,9,0,2,3];e=VerifyConvexQuad(q,p,i);Assert.Equal("PLANAR_INDEX",e.Code);break;
            case "disconnected":
                p=[new(0,0),new(1,0),new(0,1),new(3,0),new(4,0),new(3,1)];
                e=VerifyConvexQuad(q,p,[0,1,2,3,4,5]);break;
            case "wrong-reference": q[1]=new(5,0);e=VerifyConvexQuad(q,p,i);break;
            case "arc-endpoint":
                (p,i)=Cap(0);p[2]=new(4,2.9);e=VerifyQuarterDisk(5,.3,p,i);
                Assert.Equal("PLANAR_ARC_ENDPOINT",e.Code);break;
            case "arc-budget": (p,i)=Cap(0);e=VerifyQuarterDisk(5,.25,p,i);
                Assert.Equal("PLANAR_ARC_CHORD",e.Code);break;
            default:throw new ArgumentException(nameof(variant));
        }
        Assert.Equal(VerificationOutcome.Violation,e.Outcome);
    }

    [Fact]
    public void ResourceLimitIsInconclusiveNotAFalseViolation()
    {
        var q=Corners();
        var e=VerifyConvexQuad(q,q,new int[3*257]);
        Assert.Equal(VerificationOutcome.Inconclusive,e.Outcome);
        Assert.Equal("PLANAR_RESOURCE_SCOPE",e.Code);
    }

    [Fact]
    public void NonfiniteChartIsInconclusive()
    {
        var q=Corners();var p=Corners();p[0]=new(double.NaN,0);
        var e=VerifyConvexQuad(q,p,[0,1,2,0,2,3]);
        Assert.Equal(VerificationOutcome.Inconclusive,e.Outcome);
        Assert.Equal("PLANAR_COORDINATE_SCOPE",e.Code);
    }
}
