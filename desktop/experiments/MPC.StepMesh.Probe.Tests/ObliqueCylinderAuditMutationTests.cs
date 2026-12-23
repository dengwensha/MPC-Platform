using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;

namespace MPC.StepMesh.Probe.Tests;

public sealed class ObliqueCylinderAuditMutationTests
{
    private sealed record CaseData(StepCanonicalGeometryPreview Reference,MeshSnapshot Mesh,
        string[] SourceIds,ParametricMeshProfile Profile)
    {
        internal IndependentCylinderReferenceAudit.Evidence Audit(MeshSnapshot? mesh=null,string[]? ids=null,
            ParametricMeshProfile? profile=null,string? claimed=null,StepCanonicalGeometryPreview? reference=null,string? expectedSource=null)
        {
            var m=mesh??Mesh;
            return IndependentCylinderReferenceAudit.Verify(expectedSource??Reference.Fingerprint,reference??Reference,m,ids??SourceIds,profile??Profile,
                claimed??StepMeshContentFingerprint.Compute(m));
        }
        internal MeshSnapshot Changed(MeshPoint[]? p=null,int[]? ix=null,MeshPoint[]? n=null,int[]? f=null)=>
            new(Mesh.Revision,Mesh.Unit,Mesh.Frame,p??Mesh.Positions.ToArray(),
                ix??Mesh.TriangleIndices.ToArray(),n??Mesh.Normals.ToArray(),f??Mesh.FaceIndices.ToArray());
        internal int FirstTriangle(params string[] ids)=>
            Enumerable.Range(0,Mesh.TriangleCount).First(i=>ids.Contains(SourceIds[Mesh.FaceIndices[i]]));
    }
    private static StepCanonicalGeometryPreview Import(string path)
    {
        var g=StepCanonicalGeometryPreviewService.ImportCaptured(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,path)));
        Assert.True(g.Succeeded,g.DiagnosticCode);return Assert.IsType<StepCanonicalGeometryPreview>(g.Geometry);
    }
    private static CaseData Create(bool oblique=true,bool explicitAngle=false)
    {
        string path=oblique?Path.Combine("TestData","T003_OBLIQUE_R50.step"):
            Path.Combine("TestData","Step","Golden","T003_CYLINDER.step");
        var producer=Import(path);
        var profile=new ParametricMeshProfile(2,0.01,explicitAngle?Math.PI/360:null);
        var tolerance=new ParametricGeometryTolerance(profile);
        var result=oblique?
            CanonicalCylinderSolidTessellator.CreateOrientedParametric(producer.Assembly.Solid,Guid.NewGuid(),tolerance,default).Result:
            CanonicalCylinderSolidTessellator.CreateParametric(producer.Assembly.Solid,Guid.NewGuid(),tolerance,default).Result;
        var raw=result.Mesh;
        var ids=result.CanonicalFaceIds.Select(id=>producer.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray();
        var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,
            raw.Positions.ToArray(),raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
        return new(Import(path),mesh,ids,profile);
    }
    private static void Reject(string code,Action action)=>
        Assert.Equal(code,Assert.Throws<InvalidDataException>(action).Message);

    [Fact]
    public void ClaimedDigestAndIncorrectFaceMapFailEvenWithValidMesh()
    {
        var c=Create();var good=c.Audit();
        Assert.Equal(StepMeshContentFingerprint.Compute(c.Mesh),good.ContentSha256);
        Reject("OBLIQUE_AUDIT_CONTENT",()=>c.Audit(claimed:new string('0',64)));
        var duplicate=c.SourceIds.ToArray();duplicate[1]=duplicate[0];
        Reject("OBLIQUE_AUDIT_ASSOCIATION",()=>c.Audit(ids:duplicate));
        var wrong=c.SourceIds.Select(id=>id switch {"#89"=>"#101","#101"=>"#89",_=>id}).ToArray();
        Reject("V2_TRIM_VERTEX",()=>c.Audit(ids:wrong));
    }

    [Fact]
    public void ChangedTopologyWithRecomputedContentHashFailsGeometryAudit()
    {
        var c=Create();var ix=c.Mesh.TriangleIndices.ToArray();var f=c.Mesh.FaceIndices.ToArray();
        var missing=c.Changed(ix:ix[3..],f:f[1..]);
        var duplicate=c.Changed(ix:ix.Concat(ix.Take(3)).ToArray(),f:f.Append(f[0]).ToArray());
        Assert.NotEqual(StepMeshContentFingerprint.Compute(c.Mesh),StepMeshContentFingerprint.Compute(missing));
        Reject("V2_TRIM_TOPOLOGY",()=>c.Audit(missing));
        Reject("V2_TRIM_TOPOLOGY",()=>c.Audit(duplicate));
        (ix[1],ix[2])=(ix[2],ix[1]);
        Reject("OBLIQUE_AUDIT_WINDING",()=>c.Audit(c.Changed(ix:ix)));
    }

    [Fact]
    public void WrongNormalRadialAndCapGeometryFailWithFreshContentHashes()
    {
        var c=Create();
        int side=c.Mesh.TriangleIndices[3*c.FirstTriangle("#89","#101")];
        var normals=c.Mesh.Normals.ToArray();var n=normals[side];
        normals[side]=new(-n.X,-n.Y,-n.Z);
        Reject("OBLIQUE_AUDIT_NORMAL",()=>c.Audit(c.Changed(n:normals)));
        var positions=c.Mesh.Positions.ToArray();var p=positions[side];
        positions[side]=new(p.X+0.05*n.X,p.Y+0.05*n.Y,p.Z+0.05*n.Z);
        Reject("OBLIQUE_AUDIT_RADIAL",()=>c.Audit(c.Changed(p:positions)));
        int cap=c.Mesh.TriangleIndices[3*c.FirstTriangle("#55","#10")];
        positions=c.Mesh.Positions.ToArray();p=positions[cap];n=c.Mesh.Normals[cap];
        positions[cap]=new(p.X+0.02*n.X,p.Y+0.02*n.Y,p.Z+0.02*n.Z);
        Reject("OBLIQUE_AUDIT_PLANE",()=>c.Audit(c.Changed(p:positions)));
    }

    [Fact]
    public void BindingSeparatesCallerProfileAndImportedReferenceFromContent()
    {
        var c=Create();var a=c.Audit();var b=c.Audit(profile:new(60,0.01));
        Assert.False(a.BelowSelectedMinimum);Assert.True(b.BelowSelectedMinimum);
        Assert.Equal(a.ContentSha256,b.ContentSha256);Assert.Equal(a.Radial,b.Radial);
        Assert.NotEqual(a.ProfileSha256,b.ProfileSha256);Assert.NotEqual(a.BindingSha256,b.BindingSha256);
        Assert.Equal(a.BindingSha256,c.Audit().BindingSha256);
        Reject("OBLIQUE_AUDIT_RADIAL",()=>c.Audit(profile:new(2,0.001)));
        var other=Import(Path.Combine("TestData","Step","Golden","T003_CYLINDER.step"));
        Reject("OBLIQUE_AUDIT_REFERENCE",()=>c.Audit(reference:other));
        Reject("OBLIQUE_AUDIT_REFERENCE",()=>c.Audit(expectedSource:new string('0',64)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyCylinderAlsoPassesManifestDrivenAudit(bool explicitAngle)
    {
        var c=Create(oblique:false,explicitAngle:explicitAngle);
        var audit=c.Audit();
        Assert.Equal(explicitAngle?1448:632,c.Mesh.TriangleCount);
        Assert.Equal(c.Reference.Fingerprint,audit.SourceSha256);
        Assert.Equal(c.Profile.ProfileSha256,audit.ProfileSha256);
        Assert.Equal(StepMeshContentFingerprint.Compute(c.Mesh),audit.ContentSha256);
        Assert.Equal(4,audit.Coverage.Length);
        Assert.All(audit.Coverage,face=>Assert.InRange(Math.Abs(face.ExpectedArea-2500*Math.PI),0,1e-8));
        Assert.InRange(audit.Radial,0,audit.Chord);
        Assert.InRange(audit.Plane,0,1e-8);
        Assert.False(audit.BelowSelectedMinimum);
    }
}
