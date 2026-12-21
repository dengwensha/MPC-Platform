using System.Diagnostics;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using Xunit.Abstractions;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Exact reviewed T002 only. No Viewer or Worker publication.
public sealed class ParametricSphereTests
{
    private readonly ITestOutputHelper output;
    // Explicit fixture input chosen to exercise refinement within the existing dense cap.
    private const double Angle=1.05*Math.PI/180;
    public ParametricSphereTests(ITestOutputHelper output)=>this.output=output;

    private static StepCanonicalGeometryPreview Reference()
    {
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden","T002_SPHERE.step"));
        var reference=Assert.IsType<StepCanonicalGeometryPreview>(StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry);
        Assert.Equal("AB1155D291C0C0284B76F80077471C44DB33DD3A593034DD036041A0525C0193",reference.Fingerprint);
        return reference;
    }

    [Fact]
    public void AbsentAnglePreservesLegacyAndMinimumRadiusOnlyFlags()
    {
        var solid=Reference().Assembly.Solid;
        var legacy=CanonicalSphereSolidTessellator.Create(solid,Guid.NewGuid(),default);
        var normal=CanonicalSphereSolidTessellator.CreateParametric(solid,Guid.NewGuid(),new(2,0.01),default);
        var flagged=CanonicalSphereSolidTessellator.CreateParametric(solid,Guid.NewGuid(),new(60,0.01),default);
        Assert.Null(normal.Tolerance.ExplicitAngularLimitRadians);
        Assert.Equal(50d,normal.Tolerance.ActualRadiusMillimetres);
        Assert.Equal(0.01,normal.Tolerance.LocalChordBudgetMillimetres);
        Assert.False(normal.Tolerance.BelowSelectedMachinableRadius);
        Assert.True(flagged.Tolerance.BelowSelectedMachinableRadius);
        Assert.Equal(normal.Tolerance.LocalChordBudgetMillimetres,flagged.Tolerance.LocalChordBudgetMillimetres);
        EqualContent(legacy,normal.Result);
        EqualContent(normal.Result,flagged.Result);
    }

    [Fact]
    public void ExplicitAngleRefinesWholeSphereAndIndependentOracleMeasuresActualMesh()
    {
        var reference=Reference();
        var solid=reference.Assembly.Solid;
        var legacy=CanonicalSphereSolidTessellator.Create(solid,Guid.NewGuid(),default);
        var profile=new ParametricGeometryTolerance(2,0.01,Angle);
        // Single warmed producer observation (not a capacity or performance gate).
        _=CanonicalSphereSolidTessellator.CreateParametric(solid,Guid.NewGuid(),profile,default);
        long start=Stopwatch.GetTimestamp(),before=GC.GetAllocatedBytesForCurrentThread();
        var refined=CanonicalSphereSolidTessellator.CreateParametric(solid,Guid.NewGuid(),profile,default);
        long ticks=Stopwatch.GetTimestamp()-start,allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        var mesh=refined.Result.Mesh;
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic,mesh.Unit);
        Assert.Null(mesh.Provenance);
        Assert.True(mesh.TriangleCount>legacy.Mesh.TriangleCount);
        Assert.InRange(mesh.TriangleCount,1,MeshSnapshot.DensePrototypeMaxTriangles);
        Assert.InRange(mesh.Positions.Count,1,MeshSnapshot.DensePrototypeMaxPositions);
        Assert.Equal(reference.SourceFaces.Values.Select(f=>f.Id).OrderBy(x=>x).ToArray(),
            refined.Result.CanonicalFaceIds.OrderBy(x=>x).ToArray());
        Assert.Equal(new[]{0,1},mesh.FaceIndices.Distinct().OrderBy(x=>x).ToArray());
        double radial=0,facetMax=0,normalMax=0;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            var face=reference.SourceFaces.Values.Single(f=>f.Id==refined.Result.CanonicalFaceIds[mesh.FaceIndices[i]]);
            var sphere=Assert.IsType<Sphere3D>(face.Surface);
            var center=new MeshPoint(sphere.Center.X,sphere.Center.Y,sphere.Center.Z);
            int ai=mesh.TriangleIndices[3*i],bi=mesh.TriangleIndices[3*i+1],ci=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ai];var b=mesh.Positions[bi];var c=mesh.Positions[ci];
            var facet=Unit(Cross(Sub(b,a),Sub(c,a)));
            radial=Math.Max(radial,Oracle.Sphere(a,b,c,center,sphere.Radius).Maximum);
            CheckVertex(ai);CheckVertex(bi);CheckVertex(ci);
            void CheckVertex(int index)
            {
                var analytic=Unit(Sub(mesh.Positions[index],center));
                var normal=mesh.Normals[index];
                Assert.True(Dot(facet,analytic)>0);
                Assert.InRange(Math.Abs(Dot(normal,normal)-1),0,1e-10);
                normalMax=Math.Max(normalMax,Between(normal,analytic));
                facetMax=Math.Max(facetMax,Between(facet,analytic));
            }
        }
        Assert.InRange(radial,0,refined.Tolerance.LocalChordBudgetMillimetres);
        Assert.InRange(facetMax,0,Angle);
        Assert.InRange(normalMax,0,1e-6);
        string evidence=FormattableString.Invariant($"PARAMETRIC_SPHERE radius_mm={refined.Tolerance.ActualRadiusMillimetres:R} local_chord_mm={refined.Tolerance.LocalChordBudgetMillimetres:R} measured_chord_mm={radial:R} explicit_angle_rad={Angle:R} measured_angle_rad={facetMax:R} normal_rad={normalMax:R} legacy_positions={legacy.Mesh.Positions.Count} positions={mesh.Positions.Count} legacy_triangles={legacy.Mesh.TriangleCount} triangles={mesh.TriangleCount} elapsed_ticks={ticks} allocated_bytes={allocated} stopwatch_frequency={Stopwatch.Frequency}");
        output.WriteLine(evidence);
        string? directory=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,"T002-parametric-sphere.txt"),evidence+Environment.NewLine);
        }
    }

    [Fact]
    public void CapacityAndCancellationFailClosed()
    {
        var solid=Reference().Assembly.Solid;
        var dense=Assert.Throws<ArgumentException>(()=>CanonicalSphereSolidTessellator.CreateParametric(
            solid,Guid.NewGuid(),new(2,0.01,0.9*Math.PI/180),default));
        Assert.Equal("SPHERE_SOLID_CAP",dense.Message);
        var arc=Assert.Throws<ArgumentException>(()=>CanonicalSphereSolidTessellator.CreateParametric(
            solid,Guid.NewGuid(),new(2,0.01,Math.PI/360),default));
        Assert.Equal("ARC_SEGMENT_CAP",arc.Message);
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(()=>CanonicalSphereSolidTessellator.CreateParametric(
            solid,Guid.NewGuid(),new(2,0.01),cancel.Token));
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
    private static MeshPoint Unit(MeshPoint p){double n=Length(p);Assert.True(n>0&&double.IsFinite(n));return new(p.X/n,p.Y/n,p.Z/n);}
    private static double Between(MeshPoint a,MeshPoint b)=>Math.Atan2(Length(Cross(a,b)),Dot(a,b));
}
