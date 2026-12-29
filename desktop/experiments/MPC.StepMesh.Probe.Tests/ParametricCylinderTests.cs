using System.Diagnostics;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using Xunit.Abstractions;
using Oracle = MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Full, qualified canonical T003 only. Raw prototype mesh is not published
// transport provenance or Viewer admission.
public sealed class ParametricCylinderTests
{
    private readonly ITestOutputHelper _output;
    private const double Angle = Math.PI/360; // Explicit test input: 0.5 degrees.
    public ParametricCylinderTests(ITestOutputHelper output) => _output=output;

    private static StepCanonicalGeometryPreview Reference()
    {
        byte[] bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "TestData","Step","Golden","T003_CYLINDER.step"));
        var reference=Assert.IsType<StepCanonicalGeometryPreview>(
            StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry);
        Assert.Equal("A78EBDD2613C4E9D7897B0FAA60061D0B8212BC685CE4480D9963C267E3D4E65",reference.Fingerprint);
        return reference;
    }

    [Fact]
    public void NoExplicitAnglePreservesLegacyMeshExactly()
    {
        var solid=Reference().Assembly.Solid;
        var legacy=CanonicalCylinderSolidTessellator.Create(solid,Guid.NewGuid(),default);
        var actual=CanonicalCylinderSolidTessellator.CreateParametric(solid,Guid.NewGuid(),new(2,0.01),default);
        Assert.Null(actual.Tolerance.ExplicitAngularLimitRadians);
        Assert.Equal(0.01,actual.Tolerance.LocalChordBudgetMillimetres);
        Assert.Equal(632,legacy.Mesh.TriangleCount);
        EqualContent(legacy,actual.Result);
    }

    [Fact]
    public void SelectedMinimumFlagsButDoesNotModifyCylinder()
    {
        var solid=Reference().Assembly.Solid;
        var normal=CanonicalCylinderSolidTessellator.CreateParametric(solid,Guid.NewGuid(),new(2,0.01,Angle),default);
        var flagged=CanonicalCylinderSolidTessellator.CreateParametric(solid,Guid.NewGuid(),new(60,0.01,Angle),default);
        Assert.Equal(50d,normal.Tolerance.ActualRadiusMillimetres);
        Assert.False(normal.Tolerance.BelowSelectedMachinableRadius);
        Assert.True(flagged.Tolerance.BelowSelectedMachinableRadius);
        Assert.Equal(normal.Tolerance.LocalChordBudgetMillimetres,flagged.Tolerance.LocalChordBudgetMillimetres);
        EqualContent(normal.Result,flagged.Result);
    }

    [Fact]
    public void ExplicitProfileRefinesWholeCylinderAndMeasuresActualMesh()
    {
        var reference=Reference();
        var solid=reference.Assembly.Solid;
        var profile=new ParametricGeometryTolerance(2,0.01,Angle);
        // Warm both code paths before measuring; report median of three
        // synchronous producer-only observations, no timing gate.
        var legacy=CanonicalCylinderSolidTessellator.Create(solid,Guid.NewGuid(),default);
        var actual=CanonicalCylinderSolidTessellator.CreateParametric(solid,Guid.NewGuid(),profile,default);
        var baseline=Measure(()=>CanonicalCylinderSolidTessellator.Create(solid,Guid.NewGuid(),default));
        var refined=Measure(()=>CanonicalCylinderSolidTessellator.CreateParametric(solid,Guid.NewGuid(),profile,default));
        var mesh=actual.Result.Mesh;
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic,mesh.Unit);
        Assert.True(mesh.TriangleCount>legacy.Mesh.TriangleCount);
        Assert.Equal(1448,mesh.TriangleCount);
        Assert.Equal(4,actual.Result.CanonicalFaceIds.Count);
        Assert.Equal(reference.SourceFaces.Values.Select(f=>f.Id).OrderBy(x=>x).ToArray(),
            actual.Result.CanonicalFaceIds.OrderBy(x=>x).ToArray());
        double max=0,maxAngle=0;
        int curved=0,flat=0;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int ordinal=mesh.FaceIndices[i];
            var face=reference.SourceFaces.Values.Single(f=>f.Id==actual.Result.CanonicalFaceIds[ordinal]);
            var a=mesh.Positions[mesh.TriangleIndices[3*i]];
            var b=mesh.Positions[mesh.TriangleIndices[3*i+1]];
            var c=mesh.Positions[mesh.TriangleIndices[3*i+2]];
            var facet=Unit(Cross(Sub(b,a),Sub(c,a)));
            if(face.Surface is Cylinder3D cylinder)
            {
                curved++;
                var origin=new MeshPoint(cylinder.AxisOrigin.X,cylinder.AxisOrigin.Y,cylinder.AxisOrigin.Z);
                var d=Oracle.ZCylinder(a,b,c,origin,cylinder.Radius);
                max=Math.Max(max,d.Maximum);
                foreach(var p in new[]{a,b,c})
                {
                    var analytic=Unit(new(p.X-origin.X,p.Y-origin.Y,0));
                    Assert.True(Dot(facet,analytic)>0);
                    maxAngle=Math.Max(maxAngle,Math.Atan2(Length(Cross(facet,analytic)),Dot(facet,analytic)));
                }
            }
            else
            {
                flat++;
                var plane=Assert.IsType<Plane3D>(face.Surface);
                foreach(var p in new[]{a,b,c})
                    Assert.Equal(plane.Origin.Z,p.Z);
            }
        }
        Assert.Equal(724,curved);
        Assert.Equal(724,flat);
        Assert.InRange(max,0,actual.Tolerance.LocalChordBudgetMillimetres);
        Assert.InRange(maxAngle,0,Angle);
        string evidence=FormattableString.Invariant(
            $"PARAMETRIC_CYLINDER radius_mm={actual.Tolerance.ActualRadiusMillimetres:R} local_chord_mm={actual.Tolerance.LocalChordBudgetMillimetres:R} measured_chord_mm={max:R} explicit_angle_rad={Angle:R} measured_angle_rad={maxAngle:R} legacy_positions={legacy.Mesh.Positions.Count} positions={mesh.Positions.Count} legacy_triangles={legacy.Mesh.TriangleCount} triangles={mesh.TriangleCount} legacy_median_ticks={baseline.Ticks} median_ticks={refined.Ticks} legacy_median_allocated_bytes={baseline.Bytes} median_allocated_bytes={refined.Bytes} stopwatch_frequency={Stopwatch.Frequency}");
        _output.WriteLine(evidence);
        string? directory=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,"T003-parametric-cylinder.txt"),evidence+Environment.NewLine);
        }
    }

    [Fact]
    public void InsufficientCapacityAndCancellationPublishNoResult()
    {
        var solid=Reference().Assembly.Solid;
        var ex=Assert.Throws<ArgumentException>(()=>CanonicalCylinderSolidTessellator.CreateParametric(
            solid,Guid.NewGuid(),new(2,0.01,Math.PI/1800),default));
        Assert.Equal("ARC_SEGMENT_CAP",ex.Message);
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>CanonicalCylinderSolidTessellator.CreateParametric(
            solid,Guid.NewGuid(),new(2,0.01),cts.Token));
    }

    private static (long Ticks,long Bytes) Measure(Action run)
    {
        var ticks=new long[3];var bytes=new long[3];
        for(int i=0;i<3;i++)
        {
            long b=GC.GetAllocatedBytesForCurrentThread(),t=Stopwatch.GetTimestamp();
            run();
            ticks[i]=Stopwatch.GetTimestamp()-t;
            bytes[i]=GC.GetAllocatedBytesForCurrentThread()-b;
        }
        Array.Sort(ticks);Array.Sort(bytes);
        return(ticks[1],bytes[1]);
    }

    private static void EqualContent(SolidMeshResult a,SolidMeshResult b)
    {
        Assert.Equal(a.CanonicalFaceIds.ToArray(),b.CanonicalFaceIds.ToArray());
        Assert.Equal(a.Mesh.Positions.ToArray(),b.Mesh.Positions.ToArray());
        Assert.Equal(a.Mesh.Normals.ToArray(),b.Mesh.Normals.ToArray());
        Assert.Equal(a.Mesh.TriangleIndices.ToArray(),b.Mesh.TriangleIndices.ToArray());
        Assert.Equal(a.Mesh.FaceIndices.ToArray(),b.Mesh.FaceIndices.ToArray());
    }

    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static MeshPoint Unit(MeshPoint p)
    {
        var length=Length(p);Assert.True(length>0&&double.IsFinite(length));
        return new(p.X/length,p.Y/length,p.Z/length);
    }
}
