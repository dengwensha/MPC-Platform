using System.Numerics;
using S=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using A=global::MPC.StepMesh.Probe.Tests.ActualConeChartNumericalAudit;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentSourceConeEnclosureTests
{
    private readonly ITestOutputHelper output;
    public IndependentSourceConeEnclosureTests(ITestOutputHelper output)=>this.output=output;
    private static byte[] Read(string file)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData",file));

    [Theory]
    [InlineData(A.Z45,"RU-QuarterCone.step",false)]
    [InlineData(A.O45,"RU-QuarterCone-45-Oblique.step",false)]
    [InlineData(A.Z5,"RU-QuarterCone-5-Z.step",true)]
    [InlineData(A.O5,"RU-QuarterCone-5-Oblique.step",true)]
    public void PinnedSourceHasCertifiedParameterEnclosure(string sha,string file,bool small)
    {
        var e=S.Inspect(Read(file),sha);
        BigInteger bound=S.I.Decimal("0.000000000001").Lo;
        foreach(var error in new[]{e.FrameError,e.ApexError,e.HeightError,e.RingError,e.CenterError,e.SlopeError})
            Assert.InRange(error,BigInteger.Zero,bound);
        Assert.True(e.Slope.Inside(S.I.Decimal(small?"0.0874":"0.9999"),S.I.Decimal(small?"0.0876":"1.0001")));
        Assert.True(e.LowerHeight.Lo>0&&e.UpperHeight.Lo>e.LowerHeight.Hi);
        // Keep numerical enclosure distinct from trim/mesh acceptance.
        string record=FormattableString.Invariant($"VC01_SOURCE_ENCLOSURE_PASS source_sha256={sha} q_bits=128 frame={e.FrameError} apex={e.ApexError} height={e.HeightError} rings={e.RingError} centers={e.CenterError} slope={e.SlopeError} bound_scaled={bound} new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-source-enclosure-{sha}.txt"),record+Environment.NewLine);}
    }
    [Fact]
    public void ExactDecimalIsOutwardRoundedIncludingNegative()
    {
        var x=S.I.Decimal("0.1");var y=S.I.Decimal("-1e-1");
        Assert.Equal(BigInteger.One,x.Hi-x.Lo);
        Assert.Equal(-x.Hi,y.Lo);Assert.Equal(-x.Lo,y.Hi);
        Assert.Equal(S.I.N(1).Lo,S.I.Decimal("1.000").Lo);
        Assert.Throws<InvalidDataException>(()=>S.I.Decimal("NaN"));
        Assert.Throws<InvalidDataException>(()=>S.I.Decimal("1e101"));
    }
    [Fact]
    public void SignedArithmeticAndRootEncloseKnownValues()
    {
        var a=S.I.Decimal("-0.1");var b=S.I.Decimal("0.3");
        var p=a*b;var q=a/b;
        Assert.True(p.Lo*100<=-3*S.I.Q&&p.Hi*100>=-3*S.I.Q);
        Assert.True(q.Lo*3<=-S.I.Q&&q.Hi*3>=-S.I.Q);
        var d=S.I.N(2).Sqrt();
        Assert.True(d.Lo*d.Lo<=2*S.I.Q*S.I.Q&&d.Hi*d.Hi>=2*S.I.Q*S.I.Q);
        Assert.Equal(S.I.N(2),S.I.N(4).Sqrt());
        Assert.Throws<InvalidDataException>(()=>{_ = S.I.N(1)/new S.I(-1,1);});
        Assert.Throws<InvalidDataException>(()=>S.I.N(-1).Sqrt());
    }
    [Fact]
    public void TaylorTangentEnclosesIndependentKnownRangeAndRejectsExtrapolation()
    {
        var t=S.Tan(S.I.Decimal("0.5"));
        Assert.True(t.Inside(S.I.Decimal("0.5463024898437904"),S.I.Decimal("0.5463024898437906")));
        Assert.True(t.Hi-t.Lo<1000);
        Assert.Throws<InvalidDataException>(()=>S.Tan(S.I.N(0)));
        Assert.Throws<InvalidDataException>(()=>S.Tan(S.I.N(1)));
    }
    [Fact]
    public void WrongOrMutatedSourceCannotEnterEnclosure()
    {
        var b=Read("RU-QuarterCone.step");
        Assert.Throws<InvalidDataException>(()=>S.Inspect(b,A.O45));
        Assert.Throws<InvalidDataException>(()=>S.Inspect(b.Append((byte)10).ToArray(),A.Z45));
        Assert.Throws<InvalidDataException>(()=>S.Inspect(b,new string('0',64)));
    }
}
