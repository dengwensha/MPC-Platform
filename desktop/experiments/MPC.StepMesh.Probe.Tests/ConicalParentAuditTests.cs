using System.Text;
using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using Xunit.Abstractions;
using Audit=IndependentConicalReferenceAudit;

namespace MPC.StepMesh.Probe.Tests;

public sealed class ConicalParentAuditTests
{
    private const string Z45="56A5E3EE6C44C83026708346467B284E20B7BB553C1AF28152524381014E95A2";
    private const string O45="71BB757278C22B7D9B116EE15037B7B53EEB8665BC673025514DF3FFC7A87937";
    private const string Z5="00D90535E2230FA5222C80D5196E70C191EF20AC3C5E709B39B67F73446375D0";
    private const string O5="504BCF27AA85D1F3A44B7E0114D97D772C18C019812D44AA34288690D1F0983B";
    private readonly ITestOutputHelper _output;
    public ConicalParentAuditTests(ITestOutputHelper output)=>_output=output;
    private static (byte[] Bytes,MeshSnapshot Mesh,string[] Roles,ParametricMeshProfile Profile) Produce(string hash,bool explicitAngle)
    {
        var r=Assert.IsType<ReviewedConicalReferences.Reference>(ReviewedConicalReferences.Find(hash));
        byte[] source=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData",r.File));
        var g=StepCanonicalGeometryPreviewService.ImportCaptured(source).Geometry??throw new InvalidOperationException("CONE_TEST_IMPORT");
        bool small=hash==Z5||hash==O5;
        var profile=new ParametricMeshProfile(0.1,small?0.005:0.025,explicitAngle?(small?8:10)*Math.PI/180:null);
        var result=CanonicalConicalSolidTessellator.Create(g.Assembly.Solid,Guid.NewGuid(),profile,default);
        string[] ids=result.CanonicalFaceIds.Select(id=>g.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray();
        var raw=result.Mesh;
        var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,raw.Positions.ToArray(),
            raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
        return (source,mesh,ids,profile);
    }

    [Theory]
    [InlineData(Z45,false)]
    [InlineData(O45,true)]
    [InlineData(Z5,false)]
    [InlineData(O5,true)]
    public void ParentReimportsActualSourceAndReconcilesMeshAndRadiusRange(string hash,bool explicitAngle)
    {
        var (source,mesh,ids,profile)=Produce(hash,explicitAngle);
        string content=StepMeshContentFingerprint.Compute(mesh);
        var a=Audit.Verify(hash,source,mesh,ids,profile,content);
        Assert.Equal(hash,a.SourceSha256);Assert.Equal(content,a.ContentSha256);
        Assert.Equal(profile.ProfileSha256,a.ProfileSha256);Assert.Equal(5,a.Coverage.Length);
        bool small=hash==Z5||hash==O5;
        double r=small?Math.Tan(Math.PI/36):1;
        Assert.InRange(Math.Abs(a.SectionRadii.MinimumMm-r),0,1e-12);
        Assert.InRange(Math.Abs(a.SectionRadii.MaximumMm-2*r),0,1e-12);
        Assert.Equal(small?Audit.SectionThresholdRelation.PartBelow:Audit.SectionThresholdRelation.NoneBelow,a.SectionRadii.Relation);
        Assert.Equal(a.BindingSha256,Audit.Verify(hash,source,mesh,ids,profile,content).BindingSha256);
        // Geometry is unchanged; the independently recomputed inspection
        // relation and evidence identity change with caller threshold.
        var higher=new ParametricMeshProfile(3,profile.MaximumChordDeviationMillimetres,profile.MaximumFacetNormalDeviationRadians);
        var b=Audit.Verify(hash,source,mesh,ids,higher,content);
        Assert.Equal(Audit.SectionThresholdRelation.AllBelow,b.SectionRadii.Relation);
        Assert.Equal(content,b.ContentSha256);Assert.NotEqual(a.BindingSha256,b.BindingSha256);
        string record=FormattableString.Invariant($"CONICAL_PARENT_AUDIT_PASS source_sha256={hash} explicit={(explicitAngle?1:0)} profile_sha256={a.ProfileSha256} content_sha256={a.ContentSha256} binding_sha256={a.BindingSha256} radius_min_mm={a.SectionRadii.MinimumMm:R} radius_max_mm={a.SectionRadii.MaximumMm:R} relation={a.SectionRadii.Relation} threshold_mm=0.1 faces=5 higher_all_below=1");
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"conical-parent-{hash}.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void RangeThresholdHasExplicitStrictBoundarySemantics()
    {
        Assert.Equal(Audit.SectionThresholdRelation.NoneBelow,Audit.Classify(1,2,0.5).Relation);
        Assert.Equal(Audit.SectionThresholdRelation.NoneBelow,Audit.Classify(1,2,1).Relation);
        Assert.Equal(Audit.SectionThresholdRelation.PartBelow,Audit.Classify(1,2,1.5).Relation);
        Assert.Equal(Audit.SectionThresholdRelation.PartBelow,Audit.Classify(1,2,2).Relation);
        Assert.Equal(Audit.SectionThresholdRelation.AllBelow,Audit.Classify(1,2,Math.BitIncrement(2d)).Relation);
        Assert.Throws<InvalidDataException>(()=>Audit.Classify(1,1,2));
        Assert.Throws<InvalidDataException>(()=>Audit.Classify(1,2,double.NaN));
    }

    [Fact]
    public void WrongSourceAssociationContentAndRehashedWrongGeometryReject()
    {
        var (source,mesh,ids,profile)=Produce(Z45,false);string content=StepMeshContentFingerprint.Compute(mesh);
        byte[] changed=source.Append((byte)10).ToArray();
        Assert.Equal("CONE_AUDIT_SOURCE",Assert.Throws<InvalidDataException>(()=>Audit.Verify(Z45,changed,mesh,ids,profile,content)).Message);
        Assert.Equal("CONE_AUDIT_REFERENCE",Assert.Throws<InvalidDataException>(()=>Audit.Verify(new string('0',64),source,mesh,ids,profile,content)).Message);
        Assert.Equal("CONE_AUDIT_CONTENT",Assert.Throws<InvalidDataException>(()=>Audit.Verify(Z45,source,mesh,ids,profile,new string('0',64))).Message);
        var duplicate=ids.ToArray();duplicate[1]=duplicate[2];
        Assert.Equal("CONE_AUDIT_ASSOCIATION",Assert.Throws<InvalidDataException>(()=>Audit.Verify(Z45,source,mesh,duplicate,profile,content)).Message);
        var swapped=ids.ToArray();(swapped[1],swapped[2])=(swapped[2],swapped[1]);
        Assert.Equal("CONE_AUDIT_PLANE_WINDING",Assert.Throws<InvalidDataException>(()=>Audit.Verify(Z45,source,mesh,swapped,profile,content)).Message);
        // Valid snapshot and correct content hash are insufficient. This
        // displaced body has the same face map and the same closed topology.
        var moved=new MeshSnapshot(mesh.Revision,mesh.Unit,mesh.Frame,mesh.Positions.Select(p=>new MeshPoint(p.X,p.Y,p.Z+0.1)).ToArray(),
            mesh.TriangleIndices.ToArray(),mesh.Normals.ToArray(),mesh.FaceIndices.ToArray());
        string wrongContent=StepMeshContentFingerprint.Compute(moved);
        Assert.Equal("CONE_AUDIT_DEVIATION",Assert.Throws<InvalidDataException>(()=>Audit.Verify(Z45,source,moved,ids,profile,wrongContent)).Message);
    }

    [Fact]
    public void EmbeddedRegistryStrictlyRejectsInvalidSchemaAndUnexpectedFields()
    {
        Assert.Equal(4,ReviewedConicalReferences.LoadEmbedded().Count);
        using var stream=typeof(ReviewedConicalReferences).Assembly.GetManifestResourceStream(ReviewedConicalReferences.ResourceName)
            ??throw new InvalidOperationException("CONE_REGISTRY_RESOURCE");
        using var reader=new StreamReader(stream);string json=reader.ReadToEnd();
        Assert.Equal("CONE_REGISTRY_SCHEMA",Assert.Throws<InvalidDataException>(()=>ReviewedConicalReferences.Read(
            Encoding.UTF8.GetBytes(json.Replace("\"schemaVersion\": 1","\"schemaVersion\": 2",StringComparison.Ordinal)))).Message);
        Assert.Equal("CONE_REGISTRY_FIELD",Assert.Throws<InvalidDataException>(()=>ReviewedConicalReferences.Read(
            Encoding.UTF8.GetBytes(json.Replace("\"schemaVersion\": 1","\"schemaVersion\": 1, \"unexpected\": 0",StringComparison.Ordinal)))).Message);
        Assert.Null(ReviewedConicalReferences.Find(new string('0',64)));
    }
}
