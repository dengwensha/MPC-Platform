using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

public sealed class ReviewedCylinderReferenceTests
{
    private const string ZHash="A78EBDD2613C4E9D7897B0FAA60061D0B8212BC685CE4480D9963C267E3D4E65";
    private const string ObliqueHash="B36C53660B5BEAFC2BFEF4331984EB602C033066F735E8D9A67B02224287AB05";
    private static byte[] Bytes()
    {
        using var stream=typeof(ReviewedCylinderReferences).Assembly.GetManifestResourceStream(ReviewedCylinderReferences.ResourceName)!;
        using var copy=new MemoryStream();stream.CopyTo(copy);return copy.ToArray();
    }
    private static JsonObject Root()=>JsonNode.Parse(Bytes())!.AsObject();
    private static JsonObject Entry(JsonObject root,int index=0)=>root["references"]![index]!.AsObject();
    private static void Reject(string expected,Action<JsonObject> mutate)
    {
        var root=Root();mutate(root);
        var error=Assert.Throws<InvalidDataException>(()=>ReviewedCylinderReferences.Read(Encoding.UTF8.GetBytes(root.ToJsonString())));
        Assert.Equal(expected,error.Message);
    }

    [Fact]
    public void EmbeddedRegistryHasExactlyTwoReviewedIdentities()
    {
        var references=ReviewedCylinderReferences.LoadEmbedded();
        Assert.Equal(2,references.Count);
        var z=references[ZHash];var oblique=references[ObliqueHash];
        Assert.Equal("legacy-z",z.Producer);Assert.Equal("oriented",oblique.Producer);
        Assert.Equal(new MeshPoint(0,0,0),z.Origin);
        Assert.Equal(new MeshPoint(11,-7,19),oblique.Origin);
        Assert.Equal(new MeshPoint(2d/3,2d/3,1d/3),oblique.Axis);
        Assert.Equal(new MeshPoint(2d/3,-1d/3,-2d/3),oblique.Seam);
        Assert.All(references.Values,r=>{
            Assert.Equal("#98",r.Root);Assert.Equal(50d,r.RadiusMm);Assert.Equal(50d,r.HeightMm);
            Assert.Equal(new[]{"#89","#101","#55","#10"},r.Faces.Select(f=>f.SourceId));
            Assert.Equal(new[]{"half0","half1","bottom","top"},r.Faces.Select(f=>f.Role));
            Assert.All(r.Faces,f=>Assert.Equal(2500*Math.PI,f.AnalyticAreaMm2,8));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactSourceBytesAndSeparateImportMatchRegistry(bool oblique)
    {
        string path=oblique?Path.Combine("TestData","T003_OBLIQUE_R50.step"):
            Path.Combine("TestData","Step","Golden","T003_CYLINDER.step");
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,path));
        string hash=Convert.ToHexString(SHA256.HashData(bytes));
        var registry=ReviewedCylinderReferences.LoadEmbedded();
        var r=registry[hash];
        Assert.Equal(oblique?ObliqueHash:ZHash,hash);
        Assert.False(registry.ContainsKey(Convert.ToHexString(SHA256.HashData(bytes.Concat(new byte[]{10}).ToArray()))));
        var imported=StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(imported.Succeeded,imported.DiagnosticCode);
        var g=Assert.IsType<StepCanonicalGeometryPreview>(imported.Geometry);
        Assert.Equal(hash,g.Fingerprint);Assert.Equal(r.Root,g.Root);
        Assert.Equal(r.Faces.Select(f=>f.SourceId).OrderBy(x=>x),g.SourceFaces.Keys.OrderBy(x=>x));
        Assert.All(r.Faces.Take(2),f=>{
            var surface=Assert.IsType<Cylinder3D>(g.SourceFaces[f.SourceId].Surface);
            Assert.InRange(Math.Abs(surface.Radius-r.RadiusMm),0,1e-8);
            double dot=surface.AxisDirection.X*r.Axis.X+surface.AxisDirection.Y*r.Axis.Y+surface.AxisDirection.Z*r.Axis.Z;
            Assert.InRange(Math.Abs(Math.Abs(dot)-1),0,1e-10);
        });
        foreach(var f in r.Faces.Skip(2))
        {
            var plane=Assert.IsType<Plane3D>(g.SourceFaces[f.SourceId].Surface);
            double h=f.Role=="top"?r.HeightMm:0;
            Assert.InRange(Math.Abs(plane.Origin.X-r.Origin.X-h*r.Axis.X),0,1e-8);
            Assert.InRange(Math.Abs(plane.Origin.Y-r.Origin.Y-h*r.Axis.Y),0,1e-8);
            Assert.InRange(Math.Abs(plane.Origin.Z-r.Origin.Z-h*r.Axis.Z),0,1e-8);
        }
    }

    [Fact]
    public void StructuralAndDuplicateFieldsFailClosed()
    {
        Reject("REFERENCE_MANIFEST_SCHEMA",r=>r["schemaVersion"]=2);
        Reject("REFERENCE_MANIFEST_FIELD",r=>r["unknown"]=1);
        Reject("REFERENCE_MANIFEST_FIELD",r=>Entry(r).Remove("root"));
        string duplicate=Encoding.UTF8.GetString(Bytes()).Replace("\"schemaVersion\": 1","\"schemaVersion\": 1, \"schemaVersion\": 1");
        Assert.Equal("REFERENCE_MANIFEST_FIELD",Assert.Throws<InvalidDataException>(()=>ReviewedCylinderReferences.Read(Encoding.UTF8.GetBytes(duplicate))).Message);
        Assert.Equal("REFERENCE_MANIFEST_JSON",Assert.Throws<InvalidDataException>(()=>ReviewedCylinderReferences.Read(Encoding.UTF8.GetBytes("{"))).Message);
        Assert.Equal("REFERENCE_MANIFEST_LENGTH",Assert.Throws<InvalidDataException>(()=>ReviewedCylinderReferences.Read(new byte[ReviewedCylinderReferences.MaximumBytes+1])).Message);
    }

    [Fact]
    public void DuplicateOrMalformedSourceAndUnsupportedDispatchFailClosed()
    {
        Reject("REFERENCE_MANIFEST_DUPLICATE",r=>Entry(r,1)["sourceSha256"]=ZHash);
        Reject("REFERENCE_MANIFEST_HASH",r=>Entry(r)["sourceSha256"]=ZHash.ToLowerInvariant());
        Reject("REFERENCE_MANIFEST_HASH",r=>Entry(r)["sourceSha256"]="bad");
        Reject("REFERENCE_MANIFEST_FAMILY",r=>Entry(r)["operation"]=3);
        Reject("REFERENCE_MANIFEST_FAMILY",r=>Entry(r)["family"]="cone");
        Reject("REFERENCE_MANIFEST_PRODUCER",r=>Entry(r)["producer"]="general");
    }

    [Fact]
    public void InvalidFramesDimensionsAndFaceRolesFailClosed()
    {
        Reject("REFERENCE_MANIFEST_FRAME",r=>Entry(r,1)["axis"]=new JsonArray(0,0,2));
        Reject("REFERENCE_MANIFEST_FRAME",r=>Entry(r,1)["seam"]=Entry(r,1)["axis"]!.DeepClone());
        Reject("REFERENCE_MANIFEST_DIMENSION",r=>Entry(r)["heightMm"]=0);
        Reject("REFERENCE_MANIFEST_DIMENSION",r=>Entry(r)["radiusMm"]=-1);
        Reject("REFERENCE_MANIFEST_FACE",r=>Entry(r)["faces"]![1]!["sourceId"]="#89");
        Reject("REFERENCE_MANIFEST_FACE",r=>Entry(r)["faces"]![0]!["role"]="top");
        Reject("REFERENCE_MANIFEST_FACE",r=>Entry(r)["faces"]![0]!["sourceId"]="#098");
        Reject("REFERENCE_MANIFEST_AREA",r=>Entry(r)["faces"]![0]!["analyticAreaMm2"]=1);
    }
}
