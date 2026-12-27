using System.Numerics;
using Xunit.Abstractions;
using A=global::MPC.StepMesh.Probe.Tests.ActualConeChartNumericalAudit;
using S=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using M=global::MPC.StepMesh.Probe.Tests.IndependentSourceMeshCorrespondence;
using R=global::MPC.StepMesh.Probe.Tests.IndependentRawTrimSupport;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentRawTrimSupportTests
{
    private readonly ITestOutputHelper output;
    public IndependentRawTrimSupportTests(ITestOutputHelper output)=>this.output=output;
    private static byte[] Read(string file)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData",file));
    private static S.V V(int x,int y,int z)=>new(S.I.N(x),S.I.N(y),S.I.N(z));

    [Theory]
    [InlineData(A.Z45,"RU-QuarterCone.step")]
    [InlineData(A.O45,"RU-QuarterCone-45-Oblique.step")]
    [InlineData(A.Z5,"RU-QuarterCone-5-Z.step")]
    [InlineData(A.O5,"RU-QuarterCone-5-Oblique.step")]
    public void ActualRawSupportsAreBoundedButNotExactlyCoincident(string sha,string file)
    {
        var e=R.Inspect(Read(file),sha);
        Assert.Equal(4,e.Planes);Assert.Equal(7,e.Lines);Assert.Equal(2,e.Arcs);
        foreach(var x in new[]{e.PlaneDistance,e.LineDistance,e.LineCorner,e.ArcDistance,e.ArcCorner,e.ArcPhase,e.RadiusGapUpper})
            Assert.InRange(x,BigInteger.Zero,M.Bound);
        foreach(var x in new[]{e.PlaneDirection,e.LineDirection})
            Assert.InRange(x,BigInteger.Zero,R.DirectionBound);
        Assert.True(e.RadiusGapLower>0&&e.RadiusGapUpper>=e.RadiusGapLower);
        string record=FormattableString.Invariant($"VC01_RAW_TRIM_SUPPORT_PASS source_sha256={sha} q_bits=128 planes={e.Planes} lines={e.Lines} arcs={e.Arcs} plane_distance={e.PlaneDistance} plane_direction={e.PlaneDirection} line_distance={e.LineDistance} line_corner={e.LineCorner} line_direction={e.LineDirection} arc_distance={e.ArcDistance} arc_corner={e.ArcCorner} arc_phase={e.ArcPhase} upper_radius_gap_lo={e.RadiusGapLower} upper_radius_gap_hi={e.RadiusGapUpper} exact_raw_trim=NONCOINCIDENT new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-raw-trim-support-{sha}.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void RawPlaneAffineExtremaBoundIncludesSmallOffset()
    {
        var p=new[]{V(0,0,0),V(1,0,0),V(1,1,0),V(0,1,0)};
        var e=R.Plane(p,V(0,0,0),V(0,0,1),V(0,0,1));
        Assert.Equal(BigInteger.Zero,e.Distance);Assert.Equal(BigInteger.Zero,e.Direction);
        var origin=new S.V(S.I.N(0),S.I.N(0),S.I.Decimal("0.000000000001"));
        Assert.InRange(R.Plane(p,origin,V(0,0,1),V(0,0,1)).Distance,BigInteger.One,M.Bound);
    }
    [Fact]
    public void RawPlaneRejectsReversedNormalAndExcessiveOffset()
    {
        var p=new[]{V(0,0,0),V(1,0,0),V(1,1,0)};
        Assert.Equal("RAW_PLANE_ORIENTATION",Assert.Throws<InvalidDataException>(()=>
            R.Plane(p,V(0,0,0),V(0,0,-1),V(0,0,1))).Message);
        Assert.Equal("RAW_PLANE_DISTANCE",Assert.Throws<InvalidDataException>(()=>
            R.Plane(p,V(0,0,1),V(0,0,1),V(0,0,1))).Message);
    }
    [Fact]
    public void RawLinePairsProjectedEndpointsAndRejectsReversedTrim()
    {
        var a=V(0,0,0);var b=V(1,0,0);var d=V(1,0,0);
        var e=R.Line(a,b,a,b,a,d);
        Assert.Equal(BigInteger.Zero,e.Distance);Assert.Equal(BigInteger.Zero,e.RawCorner);
        Assert.Equal("RAW_LINE_DIRECTION",Assert.Throws<InvalidDataException>(()=>R.Line(b,a,a,b,a,d)).Message);
    }
    [Fact]
    public void RawLineRejectsLargeResidualDespiteCorrectDirection()
    {
        var a=V(0,0,0);var b=V(1,0,0);
        Assert.Equal("RAW_LINE_DISTANCE",Assert.Throws<InvalidDataException>(()=>
            R.Line(V(0,1,0),V(1,1,0),a,b,a,V(1,0,0))).Message);
    }
    [Fact]
    public void RawArcCorrespondenceRejectsWrongDomainOrRadius()
    {
        var a=V(1,0,0);var b=V(0,1,0);var o=V(0,0,0);var r=S.I.N(1);
        var e=R.Arc(a,b,o,r,o,r);
        Assert.Equal(BigInteger.Zero,e.Distance);Assert.Equal(BigInteger.Zero,e.RawCorner);
        Assert.Equal("RAW_ARC_DIRECTION",Assert.Throws<InvalidDataException>(()=>R.Arc(b,a,o,r,o,r)).Message);
        Assert.Equal("RAW_ARC_DISTANCE",Assert.Throws<InvalidDataException>(()=>R.Arc(a,b,o,S.I.N(2),o,r)).Message);
    }
    [Fact]
    public void NoncoincidenceRequiresStrictlySeparatedInterval()
    {
        Assert.Equal(BigInteger.Zero,R.AbsLower(new S.I(-1,1)));
        Assert.Equal(BigInteger.Zero,R.AbsLower(new S.I(0,2)));
        Assert.Equal(new BigInteger(2),R.AbsLower(new S.I(2,3)));
        Assert.Equal(new BigInteger(2),R.AbsLower(new S.I(-3,-2)));
        Assert.Throws<InvalidDataException>(()=>R.Inspect(Read("RU-QuarterCone.step"),A.O45));
    }
}
