using System.Security.Cryptography;
using System.Text;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.StepMesh.Probe.Tests;

public sealed class CanonicalPlanarSolidProbeTests
{
    private static byte[] Fixture(string name)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "TestData","Step","Golden",name+".step"));

    [Fact]
    public void T101GuardedSourceProducesCompleteClosedMeshWithPocket()
    {
        byte[] bytes=Fixture("T101_BASIC_POCKET");
        var preview=Produce(bytes);
        var mesh=preview.Mesh;
        Assert.Equal(11,preview.Faces.Count);
        Assert.Equal(48,mesh.Positions.Count);
        Assert.Equal(28,mesh.TriangleCount);
        Assert.Equal(new MeshPoint(-50,-20,-40),mesh.Bounds.Minimum);
        Assert.Equal(new MeshPoint(50,0,40),mesh.Bounds.Maximum);
        Verify(bytes,preview,25200,136000);
        var pocket=Assert.Single(preview.Faces.Where(f=>f.SourceFaceId=="#53"));
        int[] indices=Enumerable.Range(0,mesh.TriangleCount)
            .Where(i=>mesh.FaceIndices[i]==pocket.Ordinal)
            .SelectMany(i=>mesh.TriangleIndices.Skip(i*3).Take(3)).ToArray();
        Assert.Equal(24,indices.Length);
        // Check the actual assembled face, independently clip against the hole.
        var offsets=indices.Distinct().OrderBy(x=>x).ToArray();
        Assert.Equal(8,offsets.Length);
        var p=offsets.Select(i=>new ContourPoint(mesh.Positions[i].X,mesh.Positions[i].Z)).ToArray();
        var local=indices.Select(i=>Array.IndexOf(offsets,i)).ToArray();
        for(int i=0;i<local.Length;i+=3)(local[i+1],local[i+2])=(local[i+2],local[i+1]);
        BoundedContourTriangulatorTests.AssertGeometry(p.Take(4).ToArray(),p.Skip(4).ToArray(),local,5600,
            [new(-50,-40),new(50,-40),new(50,40),new(-50,40)],
            [new(-30,-20),new(30,-20),new(30,20),new(-30,20)]);
        var repeat=Produce(bytes);
        Assert.Equal(preview.Faces.Select(f=>f.SourceFaceId),repeat.Faces.Select(f=>f.SourceFaceId));
        Assert.Equal(StepMeshContentFingerprint.Compute(mesh),StepMeshContentFingerprint.Compute(repeat.Mesh));
        // Existing interactive path still has its original bounded behavior.
        Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",StepMeshPreviewService.Create(bytes).DiagnosticCode);
    }

    [Fact]
    public void T001GeneralProbeMatchesGeometricOracleAndLegacyRemainsUnchanged()
    {
        byte[] bytes=Fixture("T001_PRISM");
        var old=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.Create(bytes).Preview);
        var general=Produce(bytes);
        Assert.Equal(12,old.Mesh.TriangleCount);
        Assert.Equal(12,general.Mesh.TriangleCount);
        Assert.Equal(24,general.Mesh.Positions.Count);
        Verify(bytes,general,23200,160000);
        Assert.Equal(old.Mesh.Bounds,general.Mesh.Bounds);
        Assert.Equal(StepMeshContentFingerprint.Compute(old.Mesh),
            StepMeshContentFingerprint.Compute(Assert.IsType<StepMeshPreview>(StepMeshPreviewService.Create(bytes).Preview).Mesh));
    }

    [Fact]
    public void GeneralProbeRejectsCurvedInconsistentEmptyAndCancelledInputs()
    {
        var cylinder=StepMeshPreviewService.CreateGeneralPlanarForProbe(Fixture("T003_CYLINDER"));
        Assert.False(cylinder.Succeeded);
        Assert.Null(cylinder.Preview);
        Assert.Equal("MESH_UNSUPPORTED_GENERAL_PLANAR_SOLID",cylinder.DiagnosticCode);
        var empty=StepMeshPreviewService.CreateGeneralPlanarForProbe([]);
        Assert.Null(empty.Preview);
        Assert.Equal("GEOMETRY_CAPTURE_SIZE",empty.DiagnosticCode);
        string source=Encoding.Latin1.GetString(Fixture("T101_BASIC_POCKET"));
        const string original="#53 = ADVANCED_FACE ( 'NONE', ( #185, #129 ), #55, .F. ) ;";
        Assert.Contains(original,source);
        var bad=StepMeshPreviewService.CreateGeneralPlanarForProbe(Encoding.Latin1.GetBytes(
            source.Replace(original,original.Replace(".F.",".T.",StringComparison.Ordinal),StringComparison.Ordinal)));
        Assert.False(bad.Succeeded);
        Assert.Null(bad.Preview);
        Assert.False(string.IsNullOrEmpty(bad.DiagnosticCode));
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>StepMeshPreviewService.CreateGeneralPlanarForProbe(
            Fixture("T101_BASIC_POCKET"),cts.Token));
    }

    [Fact]
    public void ViewerRouteAllowsOnlyReviewedPocketBytesAndRetainsLegacyControls()
    {
        var reviewed=Fixture("T101_BASIC_POCKET");
        Assert.Equal("F1A8A662CCC67DE88A5EF9BAE4A01B5B15FFB5D9CCB6A3E4DE1CC677A6E42049",
            Convert.ToHexString(SHA256.HashData(reviewed)));
        StepMeshPreviewResult ViaViewer(byte[] b)
        {
            using var stream=new MemoryStream(b);
            return StepMeshPreviewService.CreateViewerFromStream(stream);
        }
        var actual=Assert.IsType<StepMeshPreview>(ViaViewer(reviewed).Preview);
        Assert.Equal(28,actual.Mesh.TriangleCount);
        Assert.Equal(StepMeshPreviewService.ReviewedPocketSourceFingerprint,actual.SourceSha256);
        Assert.Equal(StepMeshContentFingerprint.Compute(Produce(reviewed).Mesh),
            StepMeshContentFingerprint.Compute(actual.Mesh));
        string raw=Encoding.Latin1.GetString(reviewed);
        Assert.DoesNotContain('\r',raw);
        var crlf=Encoding.Latin1.GetBytes(raw.Replace("\n","\r\n",StringComparison.Ordinal));
        var changed=Encoding.Latin1.GetBytes(raw.Replace("SwSTEP 2.0","SwSTEP 2.1",StringComparison.Ordinal));
        Assert.NotEqual(Convert.ToHexString(SHA256.HashData(reviewed)),Convert.ToHexString(SHA256.HashData(changed)));
        var unpinnedSphere=Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Fixture("T002_SPHERE"))
            .Replace("\n","\r\n",StringComparison.Ordinal));
        foreach(var bytes in new[]{crlf,changed,unpinnedSphere})
        {
            Assert.True(StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Succeeded);
            var rejected=ViaViewer(bytes);
            Assert.Null(rejected.Preview);
            Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",rejected.DiagnosticCode);
        }
        var prism=Fixture("T001_PRISM");
        var old=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.Create(prism).Preview);
        var current=Assert.IsType<StepMeshPreview>(ViaViewer(prism).Preview);
        Assert.Equal(StepMeshContentFingerprint.Compute(old.Mesh),StepMeshContentFingerprint.Compute(current.Mesh));
    }

    [Fact]
    public void OrthogonalAdmissionUsesGeometryNotReviewedSourceBytes()
    {
        var pocket=Fixture("T101_BASIC_POCKET");
        string raw=Encoding.Latin1.GetString(pocket);
        var variants=new[]{pocket,
            Encoding.Latin1.GetBytes(raw.Replace("\n","\r\n",StringComparison.Ordinal)),
            Encoding.Latin1.GetBytes(raw.Replace("SwSTEP 2.0","SwSTEP 2.1",StringComparison.Ordinal))};
        var fingerprints=new HashSet<string>();
        string? contentHash=null;
        foreach(var bytes in variants)
        {
            var result=StepMeshPreviewService.CreateOrthogonalForProbe(bytes);
            Assert.True(result.Succeeded,result.DiagnosticCode);
            Assert.Null(result.DiagnosticCode);
            var preview=Assert.IsType<StepMeshPreview>(result.Preview);
            Assert.Equal(28,preview.Mesh.TriangleCount);
            Assert.Equal(11,preview.Faces.Count);
            Verify(bytes,preview,25200,136000);
            Assert.True(fingerprints.Add(preview.SourceSha256));
            var hash=StepMeshContentFingerprint.Compute(preview.Mesh);
            contentHash??=hash;
            Assert.Equal(contentHash,hash);
        }
        var prism=Fixture("T001_PRISM");
        var checkedPrism=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateOrthogonalForProbe(prism).Preview);
        Assert.Equal(12,checkedPrism.Mesh.TriangleCount);
        Verify(prism,checkedPrism,23200,160000);
    }

    [Fact]
    public void OrthogonalAdmissionRejectsCurvesBadInputAndCancellation()
    {
        var cylinder=StepMeshPreviewService.CreateOrthogonalForProbe(Fixture("T003_CYLINDER"));
        Assert.Null(cylinder.Preview);
        Assert.Equal("MESH_UNSUPPORTED_ORTHOGONAL_SOLID",cylinder.DiagnosticCode);
        var empty=StepMeshPreviewService.CreateOrthogonalForProbe([]);
        Assert.Null(empty.Preview);
        Assert.Equal("GEOMETRY_CAPTURE_SIZE",empty.DiagnosticCode);
        string source=Encoding.Latin1.GetString(Fixture("T101_BASIC_POCKET"));
        const string original="#53 = ADVANCED_FACE ( 'NONE', ( #185, #129 ), #55, .F. ) ;";
        Assert.Contains(original,source);
        var bad=StepMeshPreviewService.CreateOrthogonalForProbe(Encoding.Latin1.GetBytes(
            source.Replace(original,original.Replace(".F.",".T.",StringComparison.Ordinal),StringComparison.Ordinal)));
        Assert.False(bad.Succeeded);
        Assert.Null(bad.Preview);
        Assert.False(string.IsNullOrEmpty(bad.DiagnosticCode));
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>StepMeshPreviewService.CreateOrthogonalForProbe(
            Fixture("T101_BASIC_POCKET"),cts.Token));
    }

    [Fact]
    public void OrthogonalGateRejectsObliqueButOtherwiseSupportedPrism()
    {
        // Rotate the entire source coordinate frame (all points/directions)
        // around Z using a proper rigid rotation, not a malformed solid.
        string source=Encoding.Latin1.GetString(Fixture("T001_PRISM"));
        int changed=0;
        string rotated=System.Text.RegularExpressions.Regex.Replace(source,
            @"((?:CARTESIAN_POINT|DIRECTION)\s*\(\s*'NONE',\s*\(\s*)([-+0-9.Ee]+)\s*,\s*([-+0-9.Ee]+)\s*,\s*([-+0-9.Ee]+)",
            match=>
            {
                double Read(int i)=>double.Parse(match.Groups[i].Value,System.Globalization.CultureInfo.InvariantCulture);
                double x=Read(2),y=Read(3),z=Read(4);
                changed++;
                return match.Groups[1].Value+
                    FormattableString.Invariant($"{0.6*x-0.8*y:F17}, {0.8*x+0.6*y:F17}, {z:F17}");
            });
        Assert.True(changed>20);
        byte[] bytes=Encoding.Latin1.GetBytes(rotated);
        var general=StepMeshPreviewService.CreateGeneralPlanarForProbe(bytes);
        Assert.True(general.Succeeded,general.DiagnosticCode);
        Assert.Equal(12,Assert.IsType<StepMeshPreview>(general.Preview).Mesh.TriangleCount);
        var rejected=StepMeshPreviewService.CreateOrthogonalForProbe(bytes);
        Assert.False(rejected.Succeeded);
        Assert.Null(rejected.Preview);
        Assert.Equal("MESH_UNSUPPORTED_ORTHOGONAL_SOLID",rejected.DiagnosticCode);
    }

    [Fact]
    public void T103OrthogonalSolidPreservesThreeIslandsAndCompleteSourceMapping()
    {
        var bytes=Fixture("T103_MULTIPLE_ISLANDS");
        var result=StepMeshPreviewService.CreateOrthogonalForProbe(bytes);
        Assert.True(result.Succeeded,result.DiagnosticCode);
        var preview=Assert.IsType<StepMeshPreview>(result.Preview);
        Assert.Equal(26,preview.Faces.Count);
        Assert.Equal(120,preview.Mesh.Positions.Count);
        Assert.Equal(76,preview.Mesh.TriangleCount);
        Verify(bytes,preview,29100,107125);
        var floor=Assert.Single(preview.Faces.Where(f=>f.SourceFaceId=="#407"));
        Assert.Equal(20,preview.Mesh.FaceIndices.Count(i=>i==floor.Ordinal));
        var repeat=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateOrthogonalForProbe(bytes).Preview);
        Assert.Equal(StepMeshContentFingerprint.Compute(preview.Mesh),StepMeshContentFingerprint.Compute(repeat.Mesh));
        Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",StepMeshPreviewService.Create(bytes).DiagnosticCode);
    }

    [Fact]
    public void ViewerAdmitsOnlyExactVerifiedT103BytesThroughAuditedProducer()
    {
        var bytes=Fixture("T103_MULTIPLE_ISLANDS");
        Assert.Equal("B54769A3969B6FFD9EF582F1C0791C682561300CF79C15F4883095CD2A065CD4",
            Convert.ToHexString(SHA256.HashData(bytes)));
        Assert.Equal(StepMeshPreviewService.ReviewedIslandsSourceFingerprint,Convert.ToHexString(SHA256.HashData(bytes)));
        StepMeshPreviewResult ViaViewer(byte[] input)
        {
            using var stream=new MemoryStream(input);
            return StepMeshPreviewService.CreateViewerFromStream(stream);
        }
        var actual=Assert.IsType<StepMeshPreview>(ViaViewer(bytes).Preview);
        Assert.Equal(76,actual.Mesh.TriangleCount);
        Assert.Equal(26,actual.Faces.Count);
        Verify(bytes,actual,29100,107125);
        var headless=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateOrthogonalForProbe(bytes).Preview);
        var content=StepMeshContentFingerprint.Compute(headless.Mesh);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(actual.Mesh));
        string raw=Encoding.Latin1.GetString(bytes);
        Assert.DoesNotContain('\r',raw);
        var crlf=Encoding.Latin1.GetBytes(raw.Replace("\n","\r\n",StringComparison.Ordinal));
        var changed=Encoding.Latin1.GetBytes(raw.Replace("SwSTEP 2.0","SwSTEP 2.1",StringComparison.Ordinal));
        foreach(var variant in new[]{crlf,changed})
        {
            Assert.NotEqual(actual.SourceSha256,Convert.ToHexString(SHA256.HashData(variant)));
            var verified=Assert.IsType<StepMeshPreview>(StepMeshPreviewService.CreateOrthogonalForProbe(variant).Preview);
            Assert.Equal(content,StepMeshContentFingerprint.Compute(verified.Mesh));
            var rejected=ViaViewer(variant);
            Assert.Null(rejected.Preview);
            Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",rejected.DiagnosticCode);
        }
    }

    private static StepMeshPreview Produce(byte[] bytes)
    {
        var result=StepMeshPreviewService.CreateGeneralPlanarForProbe(bytes);
        Assert.True(result.Succeeded,result.DiagnosticCode);
        Assert.Null(result.DiagnosticCode);
        return Assert.IsType<StepMeshPreview>(result.Preview);
    }

    private static void Verify(byte[] bytes,StepMeshPreview preview,double expectedArea,double expectedVolume)
    {
        var source=Assert.IsType<StepCanonicalGeometryPreview>(StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry);
        var mesh=preview.Mesh;
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)),preview.SourceSha256);
        Assert.Equal(source.Root,preview.SourceRoot);
        Assert.Equal(MeshLengthUnit.Millimetre,mesh.Unit);
        Assert.Equal(MeshCoordinateFrame.RightHandedZUp,mesh.Frame);
        Assert.Equal(source.SourceFaces.Keys.OrderBy(x=>x),preview.Faces.Select(f=>f.SourceFaceId).OrderBy(x=>x));
        Assert.Equal(Enumerable.Range(0,preview.Faces.Count),preview.Faces.Select(f=>f.Ordinal));
        Assert.Equal(preview.Faces.Count,preview.Faces.Select(f=>f.CanonicalFaceId).Distinct().Count());
        Assert.All(preview.Faces,f=>Assert.NotEqual(Guid.Empty,f.CanonicalFaceId));
        var directed=new Dictionary<(MeshPoint,MeshPoint),int>();
        var anchor=mesh.Positions[0];
        double area=0,volume=0;
        void Use(MeshPoint a,MeshPoint b)=>directed[(a,b)]=directed.GetValueOrDefault((a,b))+1;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            var link=preview.Faces[mesh.FaceIndices[i]];
            var face=source.SourceFaces[link.SourceFaceId];
            var plane=Assert.IsType<Plane3D>(face.Surface);
            double sign=face.Orientation==FaceOrientation.Forward?1:-1;
            var n=new MeshPoint(sign*plane.Normal.X,sign*plane.Normal.Y,sign*plane.Normal.Z);
            var boundary=new[]{face.OuterLoopUse}.Concat(face.InnerLoopUses)
                .SelectMany(loop=>loop.Loop.EdgeUses).Select(use=>use.StartVertex.Position)
                .Select(p=>new MeshPoint(p.X,p.Y,p.Z)).ToHashSet();
            int ai=mesh.TriangleIndices[3*i],bi=mesh.TriangleIndices[3*i+1],ci=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ai];var b=mesh.Positions[bi];var c=mesh.Positions[ci];
            Assert.All(new[]{ai,bi,ci},j=>
            {
                Assert.Contains(mesh.Positions[j],boundary);
                Assert.Equal(n,mesh.Normals[j]);
            });
            var cross=Cross(Sub(b,a),Sub(c,a));
            Assert.True(Dot(cross,n)>0);
            area+=Math.Sqrt(Dot(cross,cross))/2;
            volume+=Dot(Sub(a,anchor),Cross(Sub(b,anchor),Sub(c,anchor)))/6;
            Use(a,b);Use(b,c);Use(c,a);
        }
        Assert.All(directed,p=>
        {
            Assert.Equal(1,p.Value);
            Assert.Equal(1,directed.GetValueOrDefault((p.Key.Item2,p.Key.Item1)));
        });
        Assert.InRange(Math.Abs(area-expectedArea),0,1e-7);
        Assert.InRange(Math.Abs(volume-expectedVolume),0,1e-7);
    }
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
