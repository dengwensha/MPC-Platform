using System.Security.Cryptography;
using System.Text;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;

namespace MPC.StepMesh.Probe.Tests;

public sealed class CanonicalCylinderSolidProbeTests
{
    private static byte[] Fixture(string name)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "TestData","Step","Golden",name+".step"));

    [Fact]
    public void T003FullCylinderIsClosedOutwardBoundedAndSourceLinked()
    {
        var bytes=Fixture("T003_CYLINDER");
        var result=StepMeshPreviewService.CreateCylinderForProbe(bytes);
        Assert.True(result.Succeeded,result.DiagnosticCode);
        var preview=Assert.IsType<StepMeshPreview>(result.Preview);
        var mesh=preview.Mesh;
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)),preview.SourceSha256);
        Assert.Equal(MeshLengthUnit.Millimetre,mesh.Unit);
        Assert.Equal(4,preview.Faces.Count);
        Assert.Equal(638,mesh.Positions.Count);
        Assert.Equal(632,mesh.TriangleCount);
        Assert.Equal(318,mesh.Positions.Distinct().Count());
        var canonical=Assert.IsType<StepCanonicalGeometryPreview>(StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry);
        Assert.Equal(canonical.Root,preview.SourceRoot);
        Assert.Equal(new[]{"#10","#101","#55","#89"},preview.Faces.Select(f=>f.SourceFaceId).OrderBy(x=>x).ToArray());
        Assert.Equal(4,preview.Faces.Select(f=>f.CanonicalFaceId).Distinct().Count());
        var edges=new Dictionary<(MeshPoint,MeshPoint),int>();
        void Use(MeshPoint a,MeshPoint b)=>edges[(a,b)]=edges.GetValueOrDefault((a,b))+1;
        double area=0,volume=0;
        var perFace=new int[4];
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int ai=mesh.TriangleIndices[3*i],bi=mesh.TriangleIndices[3*i+1],ci=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ai];var b=mesh.Positions[bi];var c=mesh.Positions[ci];
            var cross=Cross(Sub(b,a),Sub(c,a));
            area+=Math.Sqrt(Dot(cross,cross))/2;
            volume+=Dot(a,Cross(b,c))/6;
            int ordinal=mesh.FaceIndices[i];perFace[ordinal]++;
            var face=canonical.SourceFaces[preview.Faces[ordinal].SourceFaceId];
            bool side=face.Surface is Cylinder3D;
            foreach(int j in new[]{ai,bi,ci})
            {
                var p=mesh.Positions[j];var normal=mesh.Normals[j];
                Assert.InRange(Math.Abs(Dot(normal,normal)-1),0,1e-10);
                Assert.True(Dot(cross,normal)>0);
                if(side)
                {
                    Assert.InRange(Math.Abs(Math.Sqrt(p.X*p.X+p.Y*p.Y)-50),0,1e-8);
                    Assert.InRange(Math.Abs(normal.X-p.X/50)+Math.Abs(normal.Y-p.Y/50)+Math.Abs(normal.Z),0,1e-8);
                    Assert.InRange(p.Z,0,50);
                }
                else
                {
                    bool upper=preview.Faces[ordinal].SourceFaceId=="#10";
                    Assert.Equal(upper?50d:0d,p.Z);
                    Assert.Equal(new MeshPoint(0,0,upper?1:-1),normal);
                }
            }
            if(side)
            {
                double x=(a.X+b.X+c.X)/3,y=(a.Y+b.Y+c.Y)/3;
                Assert.InRange(50-Math.Sqrt(x*x+y*y),0,0.01);
            }
            Use(a,b);Use(b,c);Use(c,a);
        }
        Assert.All(perFace,n=>Assert.Equal(158,n));
        Assert.Equal(1896,edges.Count);
        Assert.All(edges,e=>
        {
            Assert.Equal(1,e.Value);
            Assert.Equal(1,edges.GetValueOrDefault((e.Key.Item2,e.Key.Item1)));
        });
        Assert.Equal(2,mesh.Positions.Distinct().Count()-edges.Count/2+mesh.TriangleCount);
        // Independent fixture polygon oracle and error against exact circle.
        double disk=158*2500*Math.Sin(2*Math.PI/158)/2;
        double polygonArea=2*disk+158*100*Math.Sin(Math.PI/158)*50;
        Assert.InRange(Math.Abs(area-polygonArea),0,1e-6);
        Assert.InRange(Math.Abs(volume-disk*50),0,1e-6);
        double exactArea=10000*Math.PI,exactVolume=125000*Math.PI;
        Assert.InRange((exactArea-area)/exactArea,0,0.001);
        Assert.InRange((exactVolume-volume)/exactVolume,0,0.001);
        var repeat=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateCylinderForProbe(bytes).Preview);
        Assert.Equal(StepMeshContentFingerprint.Compute(mesh),StepMeshContentFingerprint.Compute(repeat.Mesh));
        Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",StepMeshPreviewService.Create(bytes).DiagnosticCode);
    }

    [Fact]
    public void CylinderScopeRejectsOtherShapesInconsistentRadiusAndCancellation()
    {
        var prism=StepMeshPreviewService.CreateCylinderForProbe(Fixture("T001_PRISM"));
        Assert.Null(prism.Preview);
        Assert.Equal("MESH_UNSUPPORTED_CYLINDER_SOLID",prism.DiagnosticCode);
        string raw=Encoding.Latin1.GetString(Fixture("T003_CYLINDER"));
        const string original="#43 = CYLINDRICAL_SURFACE ( 'NONE', #39, 50.00000000000000000 ) ;";
        Assert.Contains(original,raw);
        var bad=StepMeshPreviewService.CreateCylinderForProbe(Encoding.Latin1.GetBytes(
            raw.Replace(original,original.Replace("50.00000000000000000","49.00000000000000000",StringComparison.Ordinal),
                StringComparison.Ordinal)));
        Assert.Null(bad.Preview);
        Assert.False(string.IsNullOrEmpty(bad.DiagnosticCode));
        Assert.Equal("GEOMETRY_CAPTURE_SIZE",StepMeshPreviewService.CreateCylinderForProbe([]).DiagnosticCode);
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>StepMeshPreviewService.CreateCylinderForProbe(
            Fixture("T003_CYLINDER"),cts.Token));
    }
    [Fact]
    public void ViewerAdmitsExactT003ButRejectsUnpinnedVariantsAndUnpinnedSphere()
    {
        var bytes=Fixture("T003_CYLINDER");
        Assert.Equal("A78EBDD2613C4E9D7897B0FAA60061D0B8212BC685CE4480D9963C267E3D4E65",Convert.ToHexString(SHA256.HashData(bytes)));
        StepMeshPreviewResult ViaViewer(byte[] b)
        {
            using var stream=new MemoryStream(b);
            return StepMeshPreviewService.CreateViewerFromStream(stream);
        }
        var actual=Assert.IsType<StepMeshPreview>(ViaViewer(bytes).Preview);
        Assert.Equal(StepMeshPreviewService.ReviewedCylinderSourceFingerprint,actual.SourceSha256);
        Assert.Equal(632,actual.Mesh.TriangleCount);
        Assert.Equal(4,actual.Faces.Count);
        var headless=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateCylinderForProbe(bytes).Preview);
        var hash=StepMeshContentFingerprint.Compute(headless.Mesh);
        Assert.Equal(hash,StepMeshContentFingerprint.Compute(actual.Mesh));
        string raw=Encoding.Latin1.GetString(bytes);
        Assert.DoesNotContain('\r',raw);
        var crlf=Encoding.Latin1.GetBytes(raw.Replace("\n","\r\n",StringComparison.Ordinal));
        Assert.Equal("FE93E3382D5A735B650746E289A2736497464642BC77ACA0DB08C7EE5CE0E240",Convert.ToHexString(SHA256.HashData(crlf)));
        var header=Encoding.Latin1.GetBytes(raw.Replace("SwSTEP 2.0","SwSTEP 2.1",StringComparison.Ordinal));
        foreach(var variant in new[]{crlf,header})
        {
            Assert.NotEqual(actual.SourceSha256,Convert.ToHexString(SHA256.HashData(variant)));
            var checkedVariant=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateCylinderForProbe(variant).Preview);
            Assert.Equal(hash,StepMeshContentFingerprint.Compute(checkedVariant.Mesh));
            var rejected=ViaViewer(variant);
            Assert.Null(rejected.Preview);
            Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",rejected.DiagnosticCode);
        }
        var sphere=Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Fixture("T002_SPHERE"))
            .Replace("\n","\r\n",StringComparison.Ordinal));
        Assert.True(StepCanonicalGeometryPreviewService.ImportCaptured(sphere).Succeeded);
        Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",ViaViewer(sphere).DiagnosticCode);
    }

    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
