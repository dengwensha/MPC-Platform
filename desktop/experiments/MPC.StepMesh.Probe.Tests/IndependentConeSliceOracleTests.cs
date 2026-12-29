using MPC.Mesh.Contract;
using Xunit.Abstractions;
using static MPC.StepMesh.Probe.Tests.IndependentConeSliceOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentConeSliceOracleTests
{
    private readonly ITestOutputHelper output;
    public IndependentConeSliceOracleTests(ITestOutputHelper output)=>this.output=output;
    private static int[] Fan(int n)=>Enumerable.Range(0,n).SelectMany(i=>new[]{i,(i+1)%n,n}).ToArray();
    private static (ConePoint[] P,int[] I,double B) Mesh(int variant)=>variant switch
    {
        0=>([new(5,0,5),new(4,3,5),new(0,5,5),new(10,0,10),new(8,6,10),new(0,10,10)],
            [0,1,4,0,4,3,1,2,5,1,5,4],1.2),
        // Different ring azimuths AND counts: bottom three, top four.
        1=>([new(5,0,5),new(4,3,5),new(0,5,5),new(0,10,10),new(6,8,10),new(8,6,10),new(10,0,10)],
            [0,1,6,1,5,6,1,4,5,1,2,4,2,3,4],.6),
        2=>([new(5,0,5),new(4,3,5),new(0,5,5),new(0,10,10),new(6,8,10),new(8,6,10),new(10,0,10),new(4.5,6,7.5)],
            Fan(7),.6),
        // Split seam and interior support vertex at same critical height.
        3=>([new(5,0,5),new(4,3,5),new(0,5,5),new(0,10,10),new(6,8,10),new(8,6,10),new(10,0,10),
            new(7.5,0,7.5),new(4.5,6,7.5)],Fan(8),.6),
        // Entire intermediate annular row: two shared horizontal edges.
        4=>([new(5,0,5),new(4,3,5),new(0,5,5),new(7.5,0,7.5),new(6,4.5,7.5),new(0,7.5,7.5),
            new(10,0,10),new(8,6,10),new(0,10,10)],
            [0,1,4,0,4,3,1,2,5,1,5,4,3,4,7,3,7,6,4,5,8,4,8,7],1.2),
        _=>throw new ArgumentOutOfRangeException(nameof(variant))
    };

    private static void Certified(IndependentConeSliceOracle.ConeChartProof e,int v,int t,int b,int arcs,int levels,int horizontal)
    {
        Assert.Equal(VerificationOutcome.Certified,e.Outcome);
        Assert.Equal("CONE_SLICE_CERTIFIED",e.Code);
        Assert.Equal(v,e.Vertices);Assert.Equal(t,e.Triangles);Assert.Equal(b,e.BoundaryEdges);
        Assert.Equal(arcs,e.ArcEdges);Assert.Equal(levels,e.CriticalHeights);Assert.Equal(levels-1,e.OpenSlabs);
        Assert.Equal(2*levels-1,e.SliceChecks);Assert.Equal(horizontal,e.HorizontalInteriorEdges);
    }
    private void Report(string key,string record)
    {
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,key),record+Environment.NewLine);}
    }
    [Theory]
    [InlineData(0,6,4,6,4,2,0)]
    [InlineData(1,7,5,7,5,2,0)]
    [InlineData(2,8,7,7,5,3,0)]
    [InlineData(3,9,8,8,5,3,1)]
    [InlineData(4,9,8,8,4,3,2)]
    public void ValidIndependentSideLayouts(int variant,int v,int t,int b,int arcs,int levels,int horizontal)
    {
        var (p,i,chord)=Mesh(variant);
        var e=Verify(1,5,10,chord,p,i);
        Certified(e,v,t,b,arcs,levels,horizontal);
        if(variant==1)Report("vc01-cone-slice-unpaired.txt",
            "VC01_CONE_SLICE_UNPAIRED_PASS slope=1 vertices=7 triangles=5 boundary_edges=7 arcs=5 critical_heights=2 open_slabs=1 slice_checks=3 horizontal_interior=0 bottom_samples=3 top_samples=4");
        if(variant==3)Report("vc01-cone-slice-critical.txt",
            "VC01_CONE_SLICE_CRITICAL_PASS slope=1 vertices=9 triangles=8 boundary_edges=8 arcs=5 critical_heights=3 open_slabs=2 slice_checks=5 horizontal_interior=1");
    }
    [Fact]
    public void ShallowExactSlopeWithInteriorSupportVertex()
    {
        var (p,i,b)=Mesh(2);
        p=p.Select(x=>new ConePoint(x.X/8,x.Y/8,x.Height)).ToArray();
        var e=Verify(.125,5,10,b/8,p,i);
        Certified(e,8,7,7,5,3,0);
        Report("vc01-cone-slice-shallow.txt",
            "VC01_CONE_SLICE_SHALLOW_PASS slope=0.125 vertices=8 triangles=7 boundary_edges=7 arcs=5 critical_heights=3 open_slabs=2 slice_checks=5 horizontal_interior=0");
    }
    [Fact]
    public void PermutingIndicesAndTrianglesDoesNotChangeProof()
    {
        var (p,i,b)=Mesh(3);
        var permuted=i.Chunk(3).Reverse().SelectMany(t=>new[]{p.Length-1-t[1],p.Length-1-t[2],p.Length-1-t[0]}).ToArray();
        Certified(Verify(1,5,10,b,p.Reverse().ToArray(),permuted),9,8,8,5,3,1);
    }
    [Fact]
    public void TinyExactConeUsesNoArbitraryCoordinateEpsilon()
    {
        var (p,i,b)=Mesh(2);double scale=Math.ScaleB(1,-30);
        p=p.Select(x=>new ConePoint(x.X*scale,x.Y*scale,x.Height*scale)).ToArray();
        Certified(Verify(1,5*scale,10*scale,b*scale,p,i),8,7,7,5,3,0);
    }

    [Theory]
    [InlineData("reversed","CONE_SLICE_JACOBIAN")]
    [InlineData("horizontal","CONE_SLICE_JACOBIAN")]
    [InlineData("duplicate-triangle","")]
    [InlineData("missing-triangle","")]
    [InlineData("duplicate-vertex","CONE_SLICE_VERTEX_IDENTITY")]
    [InlineData("outside-wedge","CONE_SLICE_DOMAIN")]
    [InlineData("outside-height","CONE_SLICE_DOMAIN")]
    [InlineData("axis","CONE_SLICE_DOMAIN")]
    [InlineData("bad-index","CONE_SLICE_INDEX")]
    [InlineData("tight-chord","CONE_SLICE_CHORD")]
    public void InvalidExactSideNeverCertifies(string mutation,string code)
    {
        var (p,i,b)=Mesh(2);
        switch(mutation)
        {
            case "reversed": (i[1],i[2])=(i[2],i[1]);break;
            case "horizontal": i=[0,1,2,..i];break;
            case "duplicate-triangle": i=[..i,..i.Take(3)];break;
            case "missing-triangle": i=i.Skip(3).ToArray();break;
            case "duplicate-vertex": p=[..p,p[0]];break;
            case "outside-wedge": p[0]=new(-5,0,5);break;
            case "outside-height": p[0]=new(4,0,4);break;
            case "axis": p[0]=new(0,0,5);break;
            case "bad-index": i[0]=p.Length;break;
            case "tight-chord": b=.5;break;
            default:throw new ArgumentException(nameof(mutation));
        }
        var e=Verify(1,5,10,b,p,i);
        Assert.Equal(VerificationOutcome.Violation,e.Outcome);
        if(code.Length>0)Assert.Equal(code,e.Code);
    }

    [Fact]
    public void RoundedOffSupportVertexIsInconclusiveNotProductionRejection()
    {
        var (p,i,b)=Mesh(2);p[0]=new(4.999999999,0,5);
        var e=Verify(1,5,10,b,p,i);
        Assert.Equal(VerificationOutcome.Inconclusive,e.Outcome);
        Assert.Equal("CONE_SLICE_SUPPORT_SCOPE",e.Code);
    }
    [Fact]
    public void NonfiniteAndResourceBoundsAreInconclusive()
    {
        var (p,i,b)=Mesh(2);
        var e=Verify(1,5,10,b,p,new int[3*129]);
        Assert.Equal(VerificationOutcome.Inconclusive,e.Outcome);Assert.Equal("CONE_SLICE_RESOURCE_SCOPE",e.Code);
        p[0]=new(double.NaN,0,5);
        e=Verify(1,5,10,b,p,i);
        Assert.Equal(VerificationOutcome.Inconclusive,e.Outcome);Assert.Equal("CONE_SLICE_COORDINATE_SCOPE",e.Code);
    }
}
