using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Preview;
using MPC.Topology;
using Xunit.Abstractions;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Test-only rigid transformations of reviewed T003. Never add these hashes
// to admission or derive the expected pose from the produced mesh.
public sealed class OrientedCylinderMultiPoseTests
{
    private const double R=50,H=50,Chord=0.01,Angle=Math.PI/360,Reserve=1e-8;
    private static readonly MeshPoint N=new(-1d/3,2d/3,2d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,2d/3);
    private static readonly MeshPoint V=new(2d/3,2d/3,-1d/3);
    private static readonly string[] SourceIds={"#89","#101","#55","#10"};
    private readonly ITestOutputHelper _output;
    public OrientedCylinderMultiPoseTests(ITestOutputHelper output)=>_output=output;
    private static MeshPoint Scale(MeshPoint p,double k)=>new(p.X*k,p.Y*k,p.Z*k);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint p)=>Math.Sqrt(p.X*p.X+p.Y*p.Y+p.Z*p.Z);
    private static MeshPoint Place(MeshPoint o,double x,double y,double z)=>new(
        o.X+x*U.X+y*V.X+z*N.X,o.Y+x*U.Y+y*V.Y+z*N.Y,o.Z+x*U.Z+y*V.Z+z*N.Z);
    private static void Near(double expected,double actual,double limit=Reserve)=>
        Assert.InRange(Math.Abs(expected-actual),0d,limit);
    private static byte[] Transform(MeshPoint origin)
    {
        byte[] source=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden","T003_CYLINDER.step"));
        Assert.Equal(StepMeshPreviewService.ReviewedCylinderSourceFingerprint,Convert.ToHexString(SHA256.HashData(source)));
        string raw=Encoding.Latin1.GetString(source);
        var pattern=new Regex(@"#(\d+)\s*=\s*(CARTESIAN_POINT|DIRECTION)\s*\(\s*'NONE'\s*,\s*\(\s*([^,]+),\s*([^,]+),\s*([^)]+)\)\s*\)\s*;");
        int points=0,directions=0,root=0;
        string transformed=pattern.Replace(raw,m=>
        {
            string id=m.Groups[1].Value,kind=m.Groups[2].Value;
            if(id is "125" or "103" or "46"){root++;return m.Value;}
            bool point=kind=="CARTESIAN_POINT";
            if(point)points++;else directions++;
            double Number(int index)=>double.Parse(m.Groups[index].Value,CultureInfo.InvariantCulture);
            var p=Place(point?origin:default,Number(3),Number(4),Number(5));
            return FormattableString.Invariant($"#{id} = {kind} ( 'NONE', ( {p.X:0.0000000000000000E+0}, {p.Y:0.0000000000000000E+0}, {p.Z:0.0000000000000000E+0} ) ) ;");
        });
        Assert.Equal(14,points);Assert.Equal(18,directions);Assert.Equal(3,root);
        return Encoding.Latin1.GetBytes(transformed);
    }
    private static StepCanonicalGeometryPreview Import(byte[] bytes)
    {
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(result.Succeeded,result.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
    }

    [Theory]
    [InlineData(0,false)]
    [InlineData(0,true)]
    [InlineData(1,false)]
    [InlineData(1,true)]
    public void AdditionalAnalyticPosePassesIndependentOracles(int pose,bool explicitAngle)
    {
        var origin=pose==0?new MeshPoint(17,-23,31):new MeshPoint(900000,-900000,900000);
        var top=Place(origin,0,0,H);
        var bytes=Transform(origin);
        string hash=Convert.ToHexString(SHA256.HashData(bytes));
        Assert.Null(ReviewedCylinderReferences.Find(hash));
        var source=Import(bytes);var reference=Import(bytes);
        Assert.Equal(hash,reference.Fingerprint);Assert.Equal("#98",reference.Root);
        Assert.Equal(4,reference.Assembly.Topology.Faces.Count);
        Assert.Equal(6,reference.Assembly.Topology.Edges.Count);
        Assert.Equal(4,reference.Assembly.Topology.Vertices.Count);
        Assert.Equal(SourceIds.OrderBy(x=>x,StringComparer.Ordinal),reference.SourceFaces.Keys.OrderBy(x=>x,StringComparer.Ordinal));
        for(int i=0;i<4;i++)
        {
            var face=reference.SourceFaces[SourceIds[i]];
            Assert.Empty(face.InnerLoopUses);
            if(i<2)
            {
                var c=Assert.IsType<Cylinder3D>(face.Surface);
                var n=new MeshPoint(c.AxisDirection.X,c.AxisDirection.Y,c.AxisDirection.Z);
                var o=new MeshPoint(c.AxisOrigin.X,c.AxisOrigin.Y,c.AxisOrigin.Z);
                Near(0,Length(Cross(n,N)),1e-10);
                Near(0,Length(Cross(Sub(o,origin),N)));
                Near(R,c.Radius);
                Assert.Equal(FaceOrientation.Forward,face.Orientation);
                Assert.Equal(4,face.OuterLoopUse.Loop.EdgeUses.Count);
            }
            else
            {
                var p=Assert.IsType<Plane3D>(face.Surface);
                var o=new MeshPoint(p.Origin.X,p.Origin.Y,p.Origin.Z);
                var capNormal=Oracle.PlaneNormal(new(p.Normal.X,p.Normal.Y,p.Normal.Z),face.Orientation==FaceOrientation.Forward);
                Near(0,Length(Sub(o,i==3?top:origin)));
                Near(0,Oracle.CompareNormal(capNormal,Scale(N,i==3?1:-1)).AngleRadians,1e-10);
                Assert.Equal(2,face.OuterLoopUse.Loop.EdgeUses.Count);
            }
        }
        double? angle=explicitAngle?Angle:null;
        double budget=explicitAngle?Math.Min(Chord,R*(1-Math.Cos(Angle))):Chord;
        var built=CanonicalCylinderSolidTessellator.CreateOrientedParametric(source.Assembly.Solid,
            Guid.NewGuid(),new(2,Chord,angle),default);
        var mesh=built.Result.Mesh;
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic,mesh.Unit);
        Assert.Equal(explicitAngle?1448:632,mesh.TriangleCount);
        Assert.Equal(angle,built.Tolerance.ExplicitAngularLimitRadians);
        Assert.False(built.Tolerance.BelowSelectedMachinableRadius);
        Near(R,built.Tolerance.ActualRadiusMillimetres);
        Near(budget,built.Tolerance.LocalChordBudgetMillimetres,1e-12);
        Assert.Equal(4,built.Result.CanonicalFaceIds.Count);
        Assert.All(reference.SourceFaces.Values,f=>Assert.DoesNotContain(f.Id,built.Result.CanonicalFaceIds));
        var ids=built.Result.CanonicalFaceIds.Select(id=>source.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray();
        Assert.Equal(4,ids.Distinct().Count());
        var mapped=mesh.FaceIndices.Select(i=>Array.IndexOf(SourceIds,ids[i])).ToArray();
        Assert.All(mapped,i=>Assert.InRange(i,0,3));
        Assert.Equal(mesh.Positions.Count,mesh.Normals.Count);
        double radial=0,plane=0,normal=0,facetAngle=0;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int role=mapped[i],ai=mesh.TriangleIndices[3*i],bi=mesh.TriangleIndices[3*i+1],ci=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ai];var b=mesh.Positions[bi];var c=mesh.Positions[ci];
            var facet=Oracle.FacetNormal(a,b,c);
            if(role<2)radial=Math.Max(radial,Oracle.Cylinder(a,b,c,origin,N,R).Maximum);
            else plane=Math.Max(plane,Oracle.Plane(a,b,c,role==3?top:origin,N,role==3).Maximum);
            foreach(int ix in new[]{ai,bi,ci})
            {
                var n=role<2?Oracle.CylinderNormal(mesh.Positions[ix],origin,N,true):Scale(N,role==3?1:-1);
                var supplied=Oracle.CompareNormal(mesh.Normals[ix],n);
                Near(0,supplied.LengthSquaredError,1e-10);
                normal=Math.Max(normal,supplied.AngleRadians);
                facetAngle=Math.Max(facetAngle,Oracle.CompareNormal(facet,n).AngleRadians);
            }
        }
        Assert.InRange(radial,0,budget);
        Near(R*(1-Math.Cos(Math.PI/(explicitAngle?362:158))),radial);
        Near(0,plane);Near(0,normal);
        Assert.True(facetAngle<Math.PI/2);
        if(explicitAngle)Assert.InRange(facetAngle,0,Angle);
        var trimMesh=new MeshSnapshot(mesh.Revision,MeshLengthUnit.Millimetre,mesh.Frame,
            mesh.Positions.ToArray(),mesh.TriangleIndices.ToArray(),mesh.Normals.ToArray(),mapped);
        var coverage=IndependentTrimCoverage.VerifyAnalyticCylinder(trimMesh,origin,N,U,R,H,budget);
        Assert.Equal(4,coverage.Length);
        Assert.All(coverage,c=>Near(2500*Math.PI,c.ExpectedArea,1e-6));
        string record=FormattableString.Invariant($"ORIENTED_MULTIPOSE_PASS pose={pose} explicit={(explicitAngle?1:0)} triangles={mesh.TriangleCount} source_sha256={hash} radial_mm={radial:R} plane_mm={plane:R} normal_rad={normal:R} facet_rad={facetAngle:R} chord_mm={budget:R}");
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,$"oriented-multipose-{pose}-{(explicitAngle?1:0)}.txt"),record+Environment.NewLine);
        }
    }
}
