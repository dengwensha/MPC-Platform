using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using Xunit.Abstractions;
using MPC.StepMesh.Evidence;

namespace MPC.StepMesh.Probe.Tests;

// Actual independently imported STEP -> explicit headless producer -> independent
// radial/normal/plane/trim oracle. No transport, Viewer or product admission.
public sealed class ObliqueCylinderProducerTests
{
    private const string Hash="B36C53660B5BEAFC2BFEF4331984EB602C033066F735E8D9A67B02224287AB05";
    private const double Chord=0.01,ExplicitAngle=Math.PI/360,R=50;
    private readonly ITestOutputHelper _output;
    public ObliqueCylinderProducerTests(ITestOutputHelper output)=>_output=output;
    private static StepCanonicalGeometryPreview Import(string relative)
    {
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,relative)));
        Assert.True(result.Succeeded,result.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
    }
    private static StepCanonicalGeometryPreview Reference()
    {
        var g=Import(Path.Combine("TestData","T003_OBLIQUE_R50.step"));
        Assert.Equal(Hash,g.Fingerprint);return g;
    }
    private static void Near(double expected,double measured,double reserve)=>Assert.InRange(Math.Abs(expected-measured),0d,reserve);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualOffAxisMeshPassesIndependentSupportingAndTrimOracles(bool explicitAngle)
    {
        var g=Reference();
        double? angleLimit=explicitAngle?ExplicitAngle:null;
        var actual=CanonicalCylinderSolidTessellator.CreateOrientedParametric(
            g.Assembly.Solid,Guid.NewGuid(),new(2,Chord,angleLimit),default);
        var m=actual.Result.Mesh;
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic,m.Unit);
        Assert.Equal(explicitAngle?1448:632,m.TriangleCount);
        Assert.Equal(R,actual.Tolerance.ActualRadiusMillimetres);
        Assert.False(actual.Tolerance.BelowSelectedMachinableRadius);
        Assert.Equal(angleLimit,actual.Tolerance.ExplicitAngularLimitRadians);
        double budget=angleLimit is double limit?Math.Min(Chord,R*(1-Math.Cos(limit))):Chord;
        Near(budget,actual.Tolerance.LocalChordBudgetMillimetres,1e-12);
        Assert.Equal(4,actual.Result.CanonicalFaceIds.Count);
        Assert.Equal(g.SourceFaces.Values.Select(f=>f.Id).OrderBy(x=>x).ToArray(),
            actual.Result.CanonicalFaceIds.OrderBy(x=>x).ToArray());
        string[] sourceByOrdinal=actual.Result.CanonicalFaceIds.Select(id=>
            g.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray();
        // Face GUIDs are import-local. Reopen exact STEP independently and bind
        // by source IDs, never by the producer's canonical GUIDs.
        var independent=Reference();
        Assert.All(independent.SourceFaces.Values,f=>Assert.DoesNotContain(f.Id,actual.Result.CanonicalFaceIds));
        var auditMesh=new MeshSnapshot(m.Revision,MeshLengthUnit.Millimetre,m.Frame,
            m.Positions.ToArray(),m.TriangleIndices.ToArray(),m.Normals.ToArray(),m.FaceIndices.ToArray());
        var profile=new ParametricMeshProfile(2,Chord,angleLimit);
        string content=StepMeshContentFingerprint.Compute(auditMesh);
        var audit=IndependentCylinderReferenceAudit.Verify(Hash,independent,auditMesh,sourceByOrdinal,profile,content);
        Near(budget,audit.Chord,1e-12);
        Assert.Equal(actual.Tolerance.BelowSelectedMachinableRadius,audit.BelowSelectedMinimum);
        Assert.Equal(4,audit.Coverage.Length);
        for(int i=0;i<4;i++)Near(2500*Math.PI,audit.Coverage[i].ExpectedArea,1e-6);
        string record=FormattableString.Invariant($"OBLIQUE_PRODUCER_PASS explicit={(explicitAngle?1:0)} triangles={m.TriangleCount} faces={audit.Coverage.Length} radial_mm={audit.Radial:R} plane_mm={audit.Plane:R} normal_rad={audit.Normal:R} facet_rad={audit.Facet:R} chord_mm={audit.Chord:R}");
        string binding=FormattableString.Invariant($"OBLIQUE_AUDIT_BINDING_PASS explicit={(explicitAngle?1:0)} source_sha256={audit.SourceSha256} profile_sha256={audit.ProfileSha256} content_sha256={audit.ContentSha256} binding_sha256={audit.BindingSha256} triangles={m.TriangleCount} below={(audit.BelowSelectedMinimum?1:0)}");
        string[] faceRecords=audit.Coverage.Select((x,i)=>FormattableString.Invariant(
            $"OBLIQUE_AUDIT_FACE explicit={(explicitAngle?1:0)} face={i} projected_mm2={x.ProjectedArea:R} analytic_mm2={x.ExpectedArea:R} boundary_edges={x.BoundaryEdges}")).ToArray();
        _output.WriteLine(binding);
        foreach(string faceRecord in faceRecords)_output.WriteLine(faceRecord);
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"oblique-producer-{(explicitAngle?1:0)}.txt"),record+Environment.NewLine);
            File.WriteAllLines(Path.Combine(dir,$"oblique-audit-{(explicitAngle?1:0)}.txt"),new[]{binding}.Concat(faceRecords));
        }
    }

    [Fact]
    public void SelectedMinimumRadiusFlagsButDoesNotChangeActualGeometry()
    {
        var g=Reference();var solid=g.Assembly.Solid;
        var a=CanonicalCylinderSolidTessellator.CreateOrientedParametric(solid,Guid.NewGuid(),new(2,Chord),default);
        var b=CanonicalCylinderSolidTessellator.CreateOrientedParametric(solid,Guid.NewGuid(),new(60,Chord),default);
        Assert.False(a.Tolerance.BelowSelectedMachinableRadius);Assert.True(b.Tolerance.BelowSelectedMachinableRadius);
        Assert.Null(a.Tolerance.ExplicitAngularLimitRadians);Assert.Null(b.Tolerance.ExplicitAngularLimitRadians);
        Assert.Equal(a.Tolerance.LocalChordBudgetMillimetres,b.Tolerance.LocalChordBudgetMillimetres);
        Assert.Equal(a.Result.Mesh.Positions.ToArray(),b.Result.Mesh.Positions.ToArray());
        Assert.Equal(a.Result.Mesh.TriangleIndices.ToArray(),b.Result.Mesh.TriangleIndices.ToArray());
        Assert.Equal(a.Result.Mesh.Normals.ToArray(),b.Result.Mesh.Normals.ToArray());
        Assert.Equal(a.Result.Mesh.FaceIndices.ToArray(),b.Result.Mesh.FaceIndices.ToArray());
    }

    [Fact]
    public void ExplicitOrientedProducerRetainsScopeAndCancellationControls()
    {
        var g=Reference();
        Assert.Throws<ArgumentException>(()=>CanonicalCylinderSolidTessellator.CreateParametric(
            g.Assembly.Solid,Guid.NewGuid(),new(2,Chord),default));
        var prism=Import(Path.Combine("TestData","Step","Golden","T001_PRISM.step"));
        Assert.Equal("CYL_SCOPE",Assert.Throws<ArgumentException>(()=>
            CanonicalCylinderSolidTessellator.CreateOrientedParametric(prism.Assembly.Solid,Guid.NewGuid(),new(2,Chord),default)).Message);
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(()=>CanonicalCylinderSolidTessellator.CreateOrientedParametric(
            g.Assembly.Solid,Guid.NewGuid(),new(2,Chord),cancelled.Token));
    }
}
