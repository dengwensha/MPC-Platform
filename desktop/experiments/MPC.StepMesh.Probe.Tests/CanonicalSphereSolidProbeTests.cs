using System.Security.Cryptography;
using System.Text;
using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;

namespace MPC.StepMesh.Probe.Tests;

public sealed class CanonicalSphereSolidProbeTests
{
    private static byte[] Fixture(string name)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "TestData","Step","Golden",name+".step"));

    [Fact]
    public void T002FullSphereHasExactSharedSeamTwoPolesAndBoundedRadialError()
    {
        var bytes=Fixture("T002_SPHERE");
        var result=StepMeshPreviewService.CreateSphereForProbe(bytes);
        Assert.True(result.Succeeded,result.DiagnosticCode);
        var preview=Assert.IsType<StepMeshPreview>(result.Preview);
        var mesh=preview.Mesh;
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)),preview.SourceSha256);
        Assert.Equal(MeshLengthUnit.Millimetre,mesh.Unit);
        Assert.Equal(new[]{"#34","#44"},preview.Faces.Select(f=>f.SourceFaceId).OrderBy(x=>x).ToArray());
        Assert.Equal(2,preview.Faces.Select(f=>f.CanonicalFaceId).Distinct().Count());
        var canonical=Assert.IsType<StepCanonicalGeometryPreview>(StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry);
        Assert.Equal(canonical.Root,preview.SourceRoot);
        Assert.Equal(49930,mesh.Positions.Count);
        Assert.Equal(99224,mesh.TriangleCount);
        Assert.Equal(49614,mesh.Positions.Distinct().Count());
        Assert.Equal(316,mesh.Positions.Where(p=>Math.Abs(p.Z)<=1e-8).Distinct().Count());
        Assert.Single(mesh.Positions.Where(p=>p==new MeshPoint(0,0,50)));
        Assert.Single(mesh.Positions.Where(p=>p==new MeshPoint(0,0,-50)));
        var directed=new Dictionary<(MeshPoint,MeshPoint),int>();
        var crossFace=new Dictionary<(MeshPoint,MeshPoint),int>();
        int[] count=new int[2],north=new int[2],south=new int[2];
        double area=0,volume=0,worst=0;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int ai=mesh.TriangleIndices[3*i],bi=mesh.TriangleIndices[3*i+1],ci=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ai];var b=mesh.Positions[bi];var c=mesh.Positions[ci];
            int ordinal=mesh.FaceIndices[i];count[ordinal]++;
            var cross=Cross(Sub(b,a),Sub(c,a));
            double length=Math.Sqrt(Dot(cross,cross));
            Assert.True(length>0);
            area+=length/2;volume+=Dot(a,Cross(b,c))/6;
            foreach(int j in new[]{ai,bi,ci})
            {
                var point=mesh.Positions[j];var normal=mesh.Normals[j];
                Assert.InRange(Math.Abs(Math.Sqrt(Dot(point,point))-50),0,1e-8);
                Assert.InRange(Math.Abs(Dot(normal,normal)-1),0,1e-10);
                Assert.InRange(Math.Sqrt(Dot(Sub(normal,Scale(point,1d/50)),Sub(normal,Scale(point,1d/50)))),0,1e-9);
                // Compatibility margin for existing smooth adapter, in double only;
                // actual float conversion/rendering remains a separate gate.
                Assert.True(Dot(cross,normal)/length>=0.9995);
            }
            if(a.Z>1e-8||b.Z>1e-8||c.Z>1e-8)north[ordinal]++;
            if(a.Z< -1e-8||b.Z< -1e-8||c.Z< -1e-8)south[ordinal]++;
            // Independent whole-triangle bound: for barycentric weights,
            // sum(w_i*w_j) <= 1/3, so squared radius >= min vertex radius² - max edge²/3.
            var ab=Sub(a,b);var ac=Sub(a,c);var bc=Sub(b,c);
            double minRadiusSquared=Math.Min(Dot(a,a),Math.Min(Dot(b,b),Dot(c,c)));
            double maxEdgeSquared=Math.Max(Dot(ab,ab),Math.Max(Dot(ac,ac),Dot(bc,bc)));
            worst=Math.Max(worst,50-Math.Sqrt(minRadiusSquared-maxEdgeSquared/3));
            void Use(MeshPoint x,MeshPoint y)
            {
                directed[(x,y)]=directed.GetValueOrDefault((x,y))+1;
                if(Math.Abs(x.Z)<=1e-8&&Math.Abs(y.Z)<=1e-8)crossFace.Add((x,y),ordinal);
            }
            Use(a,b);Use(b,c);Use(c,a);
        }
        Assert.All(count,n=>Assert.Equal(49612,n));
        Assert.Single(north.Where(x=>x==49612));Assert.Single(south.Where(x=>x==49612));
        Assert.Equal(297672,directed.Count);
        Assert.True(directed.All(e=>e.Value==1&&directed.GetValueOrDefault((e.Key.Item2,e.Key.Item1))==1));
        Assert.Equal(632,crossFace.Count);
        Assert.True(crossFace.All(e=>crossFace.TryGetValue((e.Key.Item2,e.Key.Item1),out int opposite)&&opposite!=e.Value));
        Assert.Equal(2,mesh.Positions.Distinct().Count()-directed.Count/2+mesh.TriangleCount);
        Assert.InRange(worst,0,0.01);
        Assert.InRange(Math.Abs(area-31413.339020738),0,1e-5);
        Assert.InRange(Math.Abs(volume-523512.528644801),0,1e-5);
        Assert.InRange(1-area/(10000*Math.PI),0,0.001);
        Assert.InRange(1-volume/(4*Math.PI*125000/3),0,0.001);
        var repeat=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateSphereForProbe(bytes).Preview);
        Assert.Equal(StepMeshContentFingerprint.Compute(mesh),StepMeshContentFingerprint.Compute(repeat.Mesh));
        Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",StepMeshPreviewService.Create(bytes).DiagnosticCode);
    }

    [Fact]
    public void ViewerAdmitsOnlyReviewedSphereBytesAndBindsIdenticalDenseMesh()
    {
        var bytes=Fixture("T002_SPHERE");
        Assert.Equal("AB1155D291C0C0284B76F80077471C44DB33DD3A593034DD036041A0525C0193",Convert.ToHexString(SHA256.HashData(bytes)));
        StepMeshPreviewResult ViaViewer(byte[] b)
        {
            using var stream=new MemoryStream(b);
            return StepMeshPreviewService.CreateViewerFromStream(stream);
        }
        var actual=Assert.IsType<StepMeshPreview>(ViaViewer(bytes).Preview);
        Assert.Equal(StepMeshPreviewService.ReviewedSphereSourceFingerprint,actual.SourceSha256);
        Assert.Equal(49930,actual.Mesh.Positions.Count);
        Assert.Equal(99224,actual.Mesh.TriangleCount);
        Assert.Equal(2,actual.Faces.Count);
        var headless=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateSphereForProbe(bytes).Preview);
        var hash=StepMeshContentFingerprint.Compute(headless.Mesh);
        Assert.Equal(hash,StepMeshContentFingerprint.Compute(actual.Mesh));
        string raw=Encoding.Latin1.GetString(bytes);
        Assert.DoesNotContain('\r',raw);
        var crlf=Encoding.Latin1.GetBytes(raw.Replace("\n","\r\n",StringComparison.Ordinal));
        Assert.Equal("3C9C1DA19858C6640C57EA9EBCC7F9536AD78EC32463063753D671953895CA15",Convert.ToHexString(SHA256.HashData(crlf)));
        var header=Encoding.Latin1.GetBytes(raw.Replace("SwSTEP 2.0","SwSTEP 2.1",StringComparison.Ordinal));
        foreach(var variant in new[]{crlf,header})
        {
            Assert.NotEqual(actual.SourceSha256,Convert.ToHexString(SHA256.HashData(variant)));
            var independent=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateSphereForProbe(variant).Preview);
            Assert.Equal(hash,StepMeshContentFingerprint.Compute(independent.Mesh));
            var rejected=ViaViewer(variant);
            Assert.Null(rejected.Preview);
            Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",rejected.DiagnosticCode);
        }
    }

    [Fact]
    public void SphereRejectsOtherShapesInconsistentSphereAndCancellation()
    {
        Assert.Equal("MESH_UNSUPPORTED_SPHERE_SOLID",StepMeshPreviewService.CreateSphereForProbe(Fixture("T003_CYLINDER")).DiagnosticCode);
        string raw=Encoding.Latin1.GetString(Fixture("T002_SPHERE"));
        const string line="#18 = SPHERICAL_SURFACE ( 'NONE', #75, 50.00000000000000000 ) ;";
        Assert.Contains(line,raw);
        var bad=StepMeshPreviewService.CreateSphereForProbe(Encoding.Latin1.GetBytes(raw.Replace(line,
            line.Replace("50.00000000000000000","49.00000000000000000",StringComparison.Ordinal),StringComparison.Ordinal)));
        Assert.Null(bad.Preview);
        Assert.False(string.IsNullOrEmpty(bad.DiagnosticCode));
        Assert.Equal("GEOMETRY_CAPTURE_SIZE",StepMeshPreviewService.CreateSphereForProbe([]).DiagnosticCode);
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>StepMeshPreviewService.CreateSphereForProbe(Fixture("T002_SPHERE"),cts.Token));
    }

    [Fact]
    public void ExplicitDenseCapacityDoesNotWidenLegacyConstructorOrSkipValidation()
    {
        var revision=Guid.NewGuid();
        var positions=new MeshPoint[MeshSnapshot.MaxPositions+1];
        positions[1]=new(1,0,0);positions[2]=new(0,1,0);
        int[] ix=[0,1,2];
        Assert.StartsWith("MESH_POSITION_COUNT",Assert.Throws<ArgumentException>(()=>
            new MeshSnapshot(revision,MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,positions,ix)).Message);
        var dense=MeshSnapshot.CreateDensePrototype(revision,MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp,positions,ix,[],[]);
        Assert.Equal(4097,dense.Positions.Count);
        Assert.StartsWith("MESH_POSITION_COUNT",Assert.Throws<ArgumentException>(()=>
            MeshSnapshot.CreateDensePrototype(revision,MeshLengthUnit.Millimetre,
                MeshCoordinateFrame.RightHandedZUp,new MeshPoint[MeshSnapshot.DensePrototypeMaxPositions+1],ix,[],[])).Message);
        Assert.StartsWith("MESH_INDEX_COUNT",Assert.Throws<ArgumentException>(()=>
            MeshSnapshot.CreateDensePrototype(revision,MeshLengthUnit.Millimetre,
                MeshCoordinateFrame.RightHandedZUp,positions,new int[3*(MeshSnapshot.DensePrototypeMaxTriangles+1)],[],[])).Message);
        Assert.StartsWith("MESH_DUPLICATE_INDEX",Assert.Throws<ArgumentException>(()=>
            MeshSnapshot.CreateDensePrototype(revision,MeshLengthUnit.Millimetre,
                MeshCoordinateFrame.RightHandedZUp,positions,[0,0,2],[],[])).Message);
    }

    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint a,double s)=>new(a.X*s,a.Y*s,a.Z*s);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
