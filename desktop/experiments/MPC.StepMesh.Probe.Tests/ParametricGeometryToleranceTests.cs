using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.Topology.Primitives;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

public sealed class ParametricGeometryToleranceTests
{
    private readonly ITestOutputHelper _output;
    public ParametricGeometryToleranceTests(ITestOutputHelper output)=>_output=output;

    private static Edge HalfCircle(double radius)=>new(new Vertex(radius,0,0),
        new Vertex(-radius,0,0),new Circle3D(new(0,0,0),new(0,0,1),radius));

    [Fact]
    public void NoAngleDeclarationPreservesLegacySamplingWithoutInventingAngularLimit()
    {
        var edge=HalfCircle(50);
        var profile=new ParametricGeometryTolerance(2,0.01);
        Assert.Null(profile.MaximumFacetNormalDeviationRadians);
        var legacy=CanonicalCircularEdgeSampler.SampleHalfCircle(edge,0.01);
        var result=CanonicalCircularEdgeSampler.SampleParametricHalfCircle(edge,profile);
        Assert.Null(result.Tolerance.ExplicitAngularLimitRadians);
        Assert.Null(result.Tolerance.AngularChordBudgetMillimetres);
        Assert.Equal(0.01,result.Tolerance.LocalChordBudgetMillimetres);
        Assert.Equal(79,result.Polyline.Segments);
        Assert.Equal(legacy.Points.ToArray(),result.Polyline.Points.ToArray());
        Assert.Equal(legacy.DeviationBudget,result.Polyline.DeviationBudget);
        Assert.True(result.MeasuredMaximumRadialChordAngleRadians>0);
    }

    [Fact]
    public void ExplicitSmallAngleRefinesCircularSectionsWithoutDiscardingSmallRadii()
    {
        // 0.5 degrees is an explicitly chosen test input, never a default.
        double angle=0.5*Math.PI/180;
        var profile=new ParametricGeometryTolerance(2,0.01,angle);
        var records=new List<string>();
        foreach(double radius in new[]{0.5,1,2,5})
        {
            var edge=HalfCircle(radius);
            var legacy=CanonicalCircularEdgeSampler.SampleHalfCircle(edge,0.01);
            var result=CanonicalCircularEdgeSampler.SampleParametricHalfCircle(edge,profile);
            var plan=result.Tolerance;
            var polyline=result.Polyline;
            Assert.Equal(radius,plan.ActualRadiusMillimetres);
            Assert.Equal(radius<2,plan.BelowSelectedMachinableRadius);
            Assert.Equal(angle,plan.ExplicitAngularLimitRadians!.Value);
            Assert.Equal(radius*(1-Math.Cos(angle)),plan.LocalChordBudgetMillimetres,12);
            Assert.Equal(plan.LocalChordBudgetMillimetres,plan.AngularChordBudgetMillimetres!.Value);
            Assert.True(polyline.Segments>legacy.Segments);
            Assert.InRange(polyline.Segments,2,CanonicalCircularEdgeSampler.MaxSegments);
            Assert.Equal(new MeshPoint(radius,0,0),polyline.Points[0]);
            Assert.Equal(new MeshPoint(-radius,0,0),polyline.Points[^1]);
            Assert.Equal(polyline.Points.Reverse().ToArray(),
                polyline.ForUse(new EdgeUse(edge,EdgeUseDirection.Reversed)));
            double maxSagitta=0,maxAngle=0;
            for(int i=1;i<polyline.Points.Count;i++)
            {
                var a=polyline.Points[i-1];var b=polyline.Points[i];
                double mx=(a.X+b.X)/2,my=(a.Y+b.Y)/2;
                double sagitta=radius-Math.Sqrt(mx*mx+my*my);
                double sweep=Math.Atan2(a.X*b.Y-a.Y*b.X,a.X*b.X+a.Y*b.Y);
                // Analytic centered-circle endpoint half-turn; independent of
                // the sampler's actual chord-normal angle implementation.
                Assert.True(sweep>0);
                maxSagitta=Math.Max(maxSagitta,sagitta);
                maxAngle=Math.Max(maxAngle,sweep/2);
            }
            Assert.InRange(maxSagitta,0,plan.LocalChordBudgetMillimetres);
            Assert.InRange(polyline.DeviationBudget,maxSagitta,plan.LocalChordBudgetMillimetres);
            Assert.InRange(maxAngle,0,angle);
            Assert.InRange(result.MeasuredMaximumRadialChordAngleRadians,0,angle);
            Assert.Equal(maxAngle,result.MeasuredMaximumRadialChordAngleRadians,12);
            records.Add(FormattableString.Invariant(
                $"PARAMETRIC_CIRCLE radius_mm={radius:R} below_selected_min={(radius<2?1:0)} local_chord_mm={plan.LocalChordBudgetMillimetres:R} measured_chord_mm={maxSagitta:R} angular_limit_rad={angle:R} measured_angle_rad={maxAngle:R} legacy_segments={legacy.Segments} segments={polyline.Segments}"));
        }
        foreach(string record in records)_output.WriteLine(record);
        string? directory=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllLines(Path.Combine(directory,"parametric-circular-sections.txt"),records);
        }
    }

    [Fact]
    public void LinearRequirementRemainsControllingWhenTighterThanAngularRequirement()
    {
        var plan=new ParametricGeometryTolerance(1,0.0001,0.2).PlanCircularSection(5);
        Assert.Equal(0.0001,plan.LocalChordBudgetMillimetres);
        Assert.True(plan.AngularChordBudgetMillimetres!.Value>plan.LocalChordBudgetMillimetres);
        Assert.False(plan.BelowSelectedMachinableRadius);
    }

    [Fact]
    public void SelectedMinimumRadiusOnlyFlagsActualRadiusAndDoesNotChangeBudget()
    {
        var first=new ParametricGeometryTolerance(0.5,0.01,0.02).PlanCircularSection(1);
        var second=new ParametricGeometryTolerance(2,0.01,0.02).PlanCircularSection(1);
        Assert.False(first.BelowSelectedMachinableRadius);
        Assert.True(second.BelowSelectedMachinableRadius);
        Assert.Equal(first.ActualRadiusMillimetres,second.ActualRadiusMillimetres);
        Assert.Equal(first.LocalChordBudgetMillimetres,second.LocalChordBudgetMillimetres);
        Assert.False(new ParametricGeometryTolerance(1,0.01).PlanCircularSection(1).BelowSelectedMachinableRadius);
    }

    [Fact]
    public void CapacityConflictDoesNotRelaxRequestedTolerance()
    {
        var edge=HalfCircle(0.5);
        var profile=new ParametricGeometryTolerance(2,0.01,0.1*Math.PI/180);
        Assert.Equal("ARC_SEGMENT_CAP",Assert.Throws<ArgumentException>(()=>
            CanonicalCircularEdgeSampler.SampleParametricHalfCircle(edge,profile)).Message);
        Assert.Equal(0.1*Math.PI/180,profile.MaximumFacetNormalDeviationRadians!.Value);
    }

    [Fact]
    public void InvalidAndUnderflowingInputsFailClosed()
    {
        foreach(double bad in new[]{0d,-1d,double.NaN,double.PositiveInfinity})
        {
            Assert.Equal("TOLERANCE_MIN_RADIUS",Assert.Throws<ArgumentException>(()=>
                new ParametricGeometryTolerance(bad,0.01)).Message);
            Assert.Equal("TOLERANCE_CHORD",Assert.Throws<ArgumentException>(()=>
                new ParametricGeometryTolerance(1,bad)).Message);
            Assert.Equal("TOLERANCE_ANGLE",Assert.Throws<ArgumentException>(()=>
                new ParametricGeometryTolerance(1,0.01,bad)).Message);
            Assert.Equal("TOLERANCE_ACTUAL_RADIUS",Assert.Throws<ArgumentException>(()=>
                new ParametricGeometryTolerance(1,0.01).PlanCircularSection(bad)).Message);
        }
        Assert.Equal("TOLERANCE_ANGLE",Assert.Throws<ArgumentException>(()=>
            new ParametricGeometryTolerance(1,0.01,Math.PI/2)).Message);
        Assert.Equal("TOLERANCE_LOCAL_BUDGET",Assert.Throws<ArgumentException>(()=>
            new ParametricGeometryTolerance(1,0.01,double.Epsilon).PlanCircularSection(1)).Message);
    }

    [Fact]
    public void ExplicitSamplingHonorsCancellation()
    {
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>CanonicalCircularEdgeSampler.SampleParametricHalfCircle(
            HalfCircle(1),new ParametricGeometryTolerance(2,0.01,0.01),cts.Token));
    }
}
