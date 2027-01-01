using System.Numerics;
using System.Diagnostics;
using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using Xunit.Abstractions;
using Audit=global::MPC.StepMesh.Probe.Tests.ActualConeChartNumericalAudit;
using Legacy=IndependentConicalReferenceAudit;
using Source=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using Correspondence=global::MPC.StepMesh.Probe.Tests.IndependentSourceMeshCorrespondence;
using BoundaryTopology=global::MPC.StepMesh.Probe.Tests.IndependentSourceBoundaryTopology;
using FiniteDomain=global::MPC.StepMesh.Probe.Tests.IndependentFiniteEdgeDomain;
using FaceCoverage=global::MPC.StepMesh.Probe.Tests.IndependentProjectedFaceCoverage;
using AnalyticBand=global::MPC.StepMesh.Probe.Tests.IndependentAnalyticBoundaryBand;
using World=global::MPC.StepMesh.Probe.Tests.IndependentWorldTriangleCompatibility;
using ConeOracle=global::MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class ActualConeChartNumericalAuditTests
{
    private readonly ITestOutputHelper output;
    public ActualConeChartNumericalAuditTests(ITestOutputHelper output)=>this.output=output;
    private static byte[] Manifest()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","VC01-reference-trim.v1.json"));
    private static (byte[] Captured,MeshSnapshot Mesh,string[] Ids,ParametricMeshProfile Profile) Produce(string hash,bool explicitAngle,double? chordOverride=null)
    {
        var r=Assert.IsType<ReviewedConicalReferences.Reference>(ReviewedConicalReferences.Find(hash));
        byte[] bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData",r.File));
        var g=StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry??throw new InvalidOperationException("CHART_TEST_IMPORT");
        bool small=hash==Audit.Z5||hash==Audit.O5;
        var profile=new ParametricMeshProfile(.1,chordOverride ?? (small ? 0.005 : 0.025),explicitAngle ? (small ? 8 : 10)*Math.PI/180 : null);
        var made=CanonicalConicalSolidTessellator.Create(g.Assembly.Solid,Guid.NewGuid(),profile,default);
        string[] ids=made.CanonicalFaceIds.Select(id=>g.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray();
        var raw=made.Mesh;
        var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,raw.Positions.ToArray(),
            raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
        return (bytes,mesh,ids,profile);
    }

    [Theory]
    [InlineData(Audit.Z45,false,36,20,18,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,76,40,38,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,24,14,12,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,96,50,48,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshHasBoundedButNonexactNominalCorrespondence(string sha,bool explicitAngle,
        int triangles,int vertices,int side,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,explicitAngle);
        string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal(expectedContent,content);Assert.Equal(triangles,mesh.TriangleCount);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(content,legacy.ContentSha256);
        Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);Assert.Equal(5,legacy.Coverage.Length);
        var e=Audit.Inspect(Manifest(),bytes,sha,mesh,ids,profile,content);
        Assert.Equal(VerificationOutcome.Inconclusive,e.Outcome);
        Assert.Equal("CONE_CORRESPONDENCE_PENDING",e.Code);
        Assert.Equal(vertices,e.Vertices);Assert.Equal(side,e.SideVertices);Assert.Equal(side,e.RingVertices);
        Assert.InRange(e.SideOffNominal,1,side);Assert.InRange(e.RingOffNominal,1,side);
        if(sha==Audit.Z45||sha==Audit.Z5)Assert.Equal(0,e.RoundedVertices);
        else Assert.InRange(e.RoundedVertices,1,vertices);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh)); // no mutation
        string record=FormattableString.Invariant($"VC01_ACTUAL_CHART_AUDIT_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} triangles={triangles} vertices={vertices} side_vertices={side} ring_vertices={e.RingVertices} rounded={e.RoundedVertices} side_off_exact={e.SideOffNominal} plane_off_exact={e.PlaneOffNominal} ring_off_exact={e.RingOffNominal} outside_exact={e.OutsideNominal} arithmetic_bound_mm=1e-12 nominal_bound_mm=1e-10 legacy=PASS new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-actual-chart-{sha}.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void RationalFrameKnownPointAndNonDyadicProjection()
    {
        var frame=new Audit.Frame(true);
        BigInteger q=BigInteger.One<<1074;
        var p=frame.Project(new(13,-8,21));
        Assert.Equal(3,p.Denominator);Assert.Equal(9*q,p.X);Assert.Equal(BigInteger.Zero,p.Y);
        Assert.Equal(BigInteger.Zero,p.H);Assert.False(p.Rounded);
        // unit X translation from apex maps to (2/3,2/3,-1/3).
        var u=frame.Project(new(12,-7,19));
        Assert.Equal(2*q,u.X);Assert.Equal(2*q,u.Y);Assert.Equal(-q,u.H);Assert.True(u.Rounded);
    }

    [Fact]
    public void ExactSideAndBoundedNonexactSideAreDistinguished()
    {
        var frame=new Audit.Frame(false);
        var on=frame.Project(new(1,0,1));
        var near=frame.Project(new(1.00000000001,0,1));
        var far=frame.Project(new(1.01,0,1));
        Assert.True(Audit.SideWithin(on,1,0));
        Assert.False(Audit.SideWithin(near,1,0));Assert.True(Audit.SideWithin(near,1,Audit.NominalCeiling));
        Assert.False(Audit.SideWithin(far,1,Audit.NominalCeiling));
    }

    [Fact]
    public void WrongFrameDirectionRejectsDiagnosticReconciliation()
    {
        var frame=new Audit.Frame(true);
        frame.Direction(new(-1d/3,2d/3,2d/3),2);
        Assert.Equal("CONE_CORRESPONDENCE_DIRECTION",
            Assert.Throws<InvalidDataException>(()=>frame.Direction(new(0,0,1),2)).Message);
    }

    [Fact]
    public void WrongManifestSourceContentAndFaceIdentityRejectBeforeReconciliation()
    {
        var (bytes,mesh,ids,profile)=Produce(Audit.Z45,false);
        byte[] m=Manifest();string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal("CONE_CORRESPONDENCE_MANIFEST",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m.Append((byte)10).ToArray(),bytes,Audit.Z45,mesh,ids,profile,content)).Message);
        Assert.Equal("CONE_CORRESPONDENCE_SOURCE",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m,bytes.Append((byte)10).ToArray(),Audit.Z45,mesh,ids,profile,content)).Message);
        Assert.Equal("CONE_CORRESPONDENCE_CONTENT",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m,bytes,Audit.Z45,mesh,ids,profile,new string('0',64))).Message);
        ids[0]=ids[1];
        Assert.Equal("CONE_CORRESPONDENCE_FACE_MAP",Assert.Throws<InvalidDataException>(()=>
            Audit.Inspect(m,bytes,Audit.Z45,mesh,ids,profile,content)).Message);
    }

    [Theory]
    [InlineData(Audit.Z45,false,36,20,18,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,76,40,38,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,24,14,12,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,96,50,48,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshHasUniformChartAndBoundaryVertexEnclosures(string sha,bool angle,int triangles,int vertices,int sides,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,angle);
        string content=StepMeshContentFingerprint.Compute(mesh);Assert.Equal(expectedContent,content);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);
        Assert.Equal(content,legacy.ContentSha256);
        var e=Correspondence.Inspect(bytes,sha,mesh,ids,content);
        Assert.Equal(vertices,e.Vertices);Assert.Equal(triangles,e.Triangles);Assert.Equal(sides,e.SideVertices);
        Assert.Equal(9,e.BoundaryPairs);Assert.Equal(6,e.Corners);
        foreach(var bound in new[]{e.ChartBound,e.ConeBound,e.PlaneBound,e.LineBound,e.RingBound,e.CornerBound})
            Assert.InRange(bound,BigInteger.Zero,Correspondence.Bound);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"VC01_SOURCE_MESH_CORRESPONDENCE_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} q_bits=128 triangles={triangles} vertices={vertices} side_vertices={sides} boundary_pairs={e.BoundaryPairs} corners={e.Corners} chart={e.ChartBound} cone={e.ConeBound} planes={e.PlaneBound} lines={e.LineBound} rings={e.RingBound} corner={e.CornerBound} bound_scaled={Correspondence.Bound} continuous_chart=PASS new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-source-mesh-{sha}.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void SourceMeshExactBinaryAndSquareIncludeZeroAndRejectNonfinite()
    {
        var x=Correspondence.Binary(0.1);
        Assert.Equal(IndependentPlanarTrimOracle.Exact(0.1)*Source.I.Q/(BigInteger.One<<1074),x.Lo);
        Assert.Equal(x.Lo,x.Hi);
        var y=Correspondence.Square(new Source.I(-Source.I.Q,2*Source.I.Q));
        Assert.Equal(BigInteger.Zero,y.Lo);Assert.Equal(4*Source.I.Q,y.Hi);
        Assert.Throws<InvalidDataException>(()=>Correspondence.Binary(double.NaN));
    }

    [Fact]
    public void SourceMeshPointResidualsSeparateOnSupportFromDisplacement()
    {
        var on=Correspondence.World(new MeshPoint(1,0,1));
        var off=Correspondence.World(new MeshPoint(1.01,0,1));
        Assert.Equal(BigInteger.Zero,Correspondence.ConeResidual(on,Source.I.N(1)));
        Assert.True(Correspondence.ConeResidual(off,Source.I.N(1))>Correspondence.Bound);
        var origin=Correspondence.World(new MeshPoint(0,0,0));
        var direction=Correspondence.World(new MeshPoint(1,0,0));
        Assert.Equal(BigInteger.Zero,Correspondence.LineResidual(direction,origin,direction));
        Assert.True(Correspondence.LineResidual(on,origin,direction)>Correspondence.Bound);
    }

    [Fact]
    public void SourceMeshCorrespondenceRejectsWrongHashContentAndFaceIdentity()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal("SOURCE_HASH",Assert.Throws<InvalidDataException>(()=>Correspondence.Inspect(bytes,Audit.Z5,mesh,ids,content)).Message);
        Assert.Equal("SOURCE_MESH_CONTENT",Assert.Throws<InvalidDataException>(()=>Correspondence.Inspect(bytes,Audit.Z45,mesh,ids,new string('0',64))).Message);
        ids[0]=ids[1];
        Assert.Equal("SOURCE_MESH_FACE_MAP",Assert.Throws<InvalidDataException>(()=>Correspondence.Inspect(bytes,Audit.Z45,mesh,ids,content)).Message);
    }

    [Fact]
    public void SourceMeshCorrespondenceRejectsTranslatedMeshEvenWithRecomputedContent()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var translated=mesh.Positions.Select(p=>new MeshPoint(p.X+0.01,p.Y,p.Z)).ToArray();
        var bad=new MeshSnapshot(mesh.Revision,mesh.Unit,mesh.Frame,translated,mesh.TriangleIndices.ToArray(),mesh.Normals.ToArray(),mesh.FaceIndices.ToArray());
        string changed=StepMeshContentFingerprint.Compute(bad);
        Assert.NotEqual(StepMeshContentFingerprint.Compute(mesh),changed);
        var error=Assert.Throws<InvalidDataException>(()=>Correspondence.Inspect(bytes,Audit.Z45,bad,ids,changed)).Message;
        Assert.Contains(error,new[]{"SOURCE_MESH_CONE_BOUND","SOURCE_MESH_PLANE_BOUND","SOURCE_MESH_LINE_BOUND","SOURCE_MESH_RING_BOUND","SOURCE_MESH_CORNER_BOUND"});
    }

    [Theory]
    [InlineData(Audit.Z45,false,36,20,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,76,40,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,24,14,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,96,50,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshHasManifestDirectedBoundaryChains(string sha,bool angle,int triangles,int vertices,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,angle);
        string content=StepMeshContentFingerprint.Compute(mesh);Assert.Equal(expectedContent,content);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);Assert.Equal(content,legacy.ContentSha256);
        var metric=Correspondence.Inspect(bytes,sha,mesh,ids,content);
        var e=BoundaryTopology.Inspect(Manifest(),bytes,sha,mesh,ids,content);
        Assert.Equal(metric.Corners,e.Corners);Assert.Equal(metric.BoundaryPairs,e.Chains);
        Assert.Equal(vertices,e.Vertices);Assert.Equal(triangles,e.Triangles);
        Assert.Equal(3*triangles/2,e.Edges);Assert.Equal(5,e.FaceDisks);Assert.Equal(9,e.Chains);Assert.Equal(6,e.Corners);
        Assert.Equal(vertices,e.VertexLinks);Assert.InRange(e.BoundarySegments,9,e.Edges);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"VC01_SOURCE_BOUNDARY_TOPOLOGY_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} triangles={e.Triangles} vertices={e.Vertices} welded_edges={e.Edges} face_disks={e.FaceDisks} shared_chains={e.Chains} corners={e.Corners} vertex_links={e.VertexLinks} boundary_segments={e.BoundarySegments} new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-source-boundary-{sha}.txt"),record+Environment.NewLine);}
    }

    private static MeshSnapshot TopologyCandidate(MeshSnapshot original,int[] indices,int[] faces)=>
        new(original.Revision,original.Unit,original.Frame,original.Positions.ToArray(),indices,original.Normals.ToArray(),faces);

    [Fact]
    public void SourceBoundaryTopologySurvivesTriangleReorderingAndCyclicIndexRotation()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.O45,true);
        int[] order=Enumerable.Range(0,mesh.TriangleCount).Reverse().ToArray();
        var changed=TopologyCandidate(mesh,order.SelectMany(t=>new[]{mesh.TriangleIndices[3*t+1],mesh.TriangleIndices[3*t+2],mesh.TriangleIndices[3*t]}).ToArray(),
            order.Select(t=>mesh.FaceIndices[t]).ToArray());
        var a=BoundaryTopology.Inspect(Manifest(),bytes,Audit.O45,mesh,ids,StepMeshContentFingerprint.Compute(mesh));
        var b=BoundaryTopology.Inspect(Manifest(),bytes,Audit.O45,changed,ids,StepMeshContentFingerprint.Compute(changed));
        Assert.Equal(a,b);
    }

    [Fact]
    public void SourceBoundaryTopologyRejectsGloballyReversedButClosedShell()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var ix=mesh.TriangleIndices.ToArray();
        for(int t=0;t<mesh.TriangleCount;t++)(ix[3*t+1],ix[3*t+2])=(ix[3*t+2],ix[3*t+1]);
        var changed=TopologyCandidate(mesh,ix,mesh.FaceIndices.ToArray());
        Assert.Equal("SOURCE_TOPOLOGY_CHAIN_DIRECTION",Assert.Throws<InvalidDataException>(()=>
            BoundaryTopology.Inspect(Manifest(),bytes,Audit.Z45,changed,ids,StepMeshContentFingerprint.Compute(changed))).Message);
    }

    [Fact]
    public void SourceBoundaryTopologyRejectsLocallyReversedTriangle()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var ix=mesh.TriangleIndices.ToArray();(ix[1],ix[2])=(ix[2],ix[1]);
        var changed=TopologyCandidate(mesh,ix,mesh.FaceIndices.ToArray());
        Assert.Equal("SOURCE_TOPOLOGY_WINDING",Assert.Throws<InvalidDataException>(()=>
            BoundaryTopology.Inspect(Manifest(),bytes,Audit.Z45,changed,ids,StepMeshContentFingerprint.Compute(changed))).Message);
    }

    [Fact]
    public void SourceBoundaryTopologyRejectsMissingTriangle()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var changed=TopologyCandidate(mesh,mesh.TriangleIndices.Skip(3).ToArray(),mesh.FaceIndices.Skip(1).ToArray());
        Assert.Contains(Assert.Throws<InvalidDataException>(()=>BoundaryTopology.Inspect(Manifest(),bytes,Audit.Z45,changed,ids,
            StepMeshContentFingerprint.Compute(changed))).Message,new[]{"SOURCE_TOPOLOGY_UNUSED_VERTEX","SOURCE_TOPOLOGY_WINDING"});
    }

    [Fact]
    public void SourceBoundaryTopologyRejectsDuplicateTriangle()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var changed=TopologyCandidate(mesh,mesh.TriangleIndices.Concat(mesh.TriangleIndices.Take(3)).ToArray(),mesh.FaceIndices.Append(mesh.FaceIndices[0]).ToArray());
        Assert.Equal("SOURCE_TOPOLOGY_TRIANGLE",Assert.Throws<InvalidDataException>(()=>
            BoundaryTopology.Inspect(Manifest(),bytes,Audit.Z45,changed,ids,StepMeshContentFingerprint.Compute(changed))).Message);
    }

    [Fact]
    public void SourceBoundaryTopologyRejectsUnboundManifestSourceContentAndFaceMap()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var manifest=Manifest();string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal("SOURCE_TOPOLOGY_SOURCE",Assert.Throws<InvalidDataException>(()=>
            BoundaryTopology.Inspect(manifest.Append((byte)10).ToArray(),bytes,Audit.Z45,mesh,ids,content)).Message);
        Assert.Equal("SOURCE_TOPOLOGY_SOURCE",Assert.Throws<InvalidDataException>(()=>
            BoundaryTopology.Inspect(manifest,bytes,Audit.Z5,mesh,ids,content)).Message);
        Assert.Equal("SOURCE_TOPOLOGY_CONTENT",Assert.Throws<InvalidDataException>(()=>
            BoundaryTopology.Inspect(manifest,bytes,Audit.Z45,mesh,ids,new string('0',64))).Message);
        ids[0]=ids[1];
        Assert.Equal("SOURCE_TOPOLOGY_FACE_MAP",Assert.Throws<InvalidDataException>(()=>
            BoundaryTopology.Inspect(manifest,bytes,Audit.Z45,mesh,ids,content)).Message);
    }

    [Fact]
    public void SourceBoundaryTopologySurvivesAnInteriorSideDiagonalFlip()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var ix=mesh.TriangleIndices.ToArray();
        var directed=new Dictionary<(int,int),(int Triangle,int Opposite)>();
        var choices=new List<(int A,int B,int C,int D,int First,int Second)>();
        for(int t=0;t<mesh.TriangleCount;t++)
        {
            if(ids[mesh.FaceIndices[t]]!="#805")continue;
            for(int k=0;k<3;k++)
            {
                int a=ix[3*t+k],b=ix[3*t+(k+1)%3],c=ix[3*t+(k+2)%3];
                if(directed.TryGetValue((b,a),out var other)&&other.Opposite!=c)
                    choices.Add((a,b,c,other.Opposite,t,other.Triangle));
                directed.Add((a,b),(t,c));
            }
        }
        var flip=choices.First(f=>!directed.ContainsKey((f.C,f.D))&&!directed.ContainsKey((f.D,f.C)));
        // Opposite half-edges (a,b,c)/(b,a,d) become (c,a,d)/(c,d,b).
        ix[3*flip.First]=flip.C;ix[3*flip.First+1]=flip.A;ix[3*flip.First+2]=flip.D;
        ix[3*flip.Second]=flip.C;ix[3*flip.Second+1]=flip.D;ix[3*flip.Second+2]=flip.B;
        var changed=TopologyCandidate(mesh,ix,mesh.FaceIndices.ToArray());
        var a0=BoundaryTopology.Inspect(Manifest(),bytes,Audit.Z45,mesh,ids,StepMeshContentFingerprint.Compute(mesh));
        var b0=BoundaryTopology.Inspect(Manifest(),bytes,Audit.Z45,changed,ids,StepMeshContentFingerprint.Compute(changed));
        Assert.Equal(a0,b0); // combinatorial scope only; no metric acceptance for mutated mesh
    }

    [Theory]
    [InlineData(Audit.Z45,false,23,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,43,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,17,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,53,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshHasCertifiedFiniteProjectedEdgeDomains(string sha,bool angle,int segments,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,angle);
        string content=StepMeshContentFingerprint.Compute(mesh);Assert.Equal(expectedContent,content);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);Assert.Equal(content,legacy.ContentSha256);
        var e=FiniteDomain.Inspect(Manifest(),bytes,sha,mesh,ids,content);
        Assert.Equal(7,e.Lines);Assert.Equal(2,e.Arcs);Assert.Equal(segments,e.Segments);
        foreach(var err in new[]{e.LineEndpointError,e.ArcEndpointError,e.SourceArcEndpointError})
            Assert.InRange(err,BigInteger.Zero,Correspondence.Bound);
        Assert.True(e.MinLineStep>0&&e.MinArcStep>0);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"VC01_FINITE_EDGE_DOMAIN_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} q_bits=128 line_edges={e.Lines} arc_edges={e.Arcs} segments={e.Segments} line_endpoint={e.LineEndpointError} arc_endpoint={e.ArcEndpointError} source_arc_phase={e.SourceArcEndpointError} min_line_step={e.MinLineStep} min_arc_step={e.MinArcStep} bound_scaled={Correspondence.Bound} projected_domain=PASS new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-finite-edge-domain-{sha}.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void FiniteEdgeTraceAcceptsNonuniformStrictSamples()
    {
        var z=Source.I.N(0);var one=Source.I.N(1);
        var r=FiniteDomain.Trace(z,one,new[]{z,Source.I.Ratio(1,4),Source.I.Ratio(3,4),one},one);
        Assert.Equal(BigInteger.Zero,r.EndpointError);Assert.Equal(Source.I.Q/4,r.MinStep);
    }

    [Fact]
    public void FiniteEdgeTraceRejectsBacktrackingAndOvershootDespiteMatchingEndpoints()
    {
        var z=Source.I.N(0);var one=Source.I.N(1);
        Assert.Equal("FINITE_EDGE_ORDER",Assert.Throws<InvalidDataException>(()=>
            FiniteDomain.Trace(z,one,new[]{z,Source.I.Ratio(3,4),Source.I.Ratio(1,4),one},one)).Message);
        Assert.Equal("FINITE_EDGE_ORDER",Assert.Throws<InvalidDataException>(()=>
            FiniteDomain.Trace(z,one,new[]{z,Source.I.Ratio(5,4),one},one)).Message);
    }

    [Fact]
    public void FiniteEdgeTraceRejectsStrictButWrongEndpoints()
    {
        var z=Source.I.N(0);var one=Source.I.N(1);
        Assert.Equal("FINITE_EDGE_ENDPOINT_BOUND",Assert.Throws<InvalidDataException>(()=>
            FiniteDomain.Trace(z,one,new[]{Source.I.Ratio(1,4),Source.I.Ratio(3,4)},one)).Message);
        Assert.Equal("FINITE_EDGE_SOURCE_SPAN",Assert.Throws<InvalidDataException>(()=>
            FiniteDomain.Trace(one,z,new[]{z,one},one)).Message);
    }

    [Fact]
    public void FiniteEdgeTraceRejectsUnprovedIntervalOrientation()
    {
        var z=Source.I.N(0);var one=Source.I.N(1);BigInteger h=Source.I.Q/2;
        var a=new Source.I(h-2,h+2);var b=new Source.I(h+1,h+3);
        Assert.Equal("FINITE_EDGE_ORDER",Assert.Throws<InvalidDataException>(()=>
            FiniteDomain.Trace(z,one,new[]{z,a,b,one},one)).Message);
    }

    [Fact]
    public void FiniteEdgeArcParameterIsRayInvariantAndRejectsInvalidChart()
    {
        var z=Source.I.N(0);var one=Source.I.N(1);
        Assert.Equal(z,FiniteDomain.ArcParameter(one,z));Assert.Equal(one,FiniteDomain.ArcParameter(z,one));
        Assert.Equal(Source.I.Ratio(1,4),FiniteDomain.ArcParameter(Source.I.N(3),one));
        Assert.Equal(Source.I.Ratio(1,4),FiniteDomain.ArcParameter(Source.I.N(6),Source.I.N(2)));
        Assert.Equal("FINITE_EDGE_ARC_CHART",Assert.Throws<InvalidDataException>(()=>FiniteDomain.ArcParameter(one,Source.I.N(-1))).Message);
        Assert.Equal("FINITE_EDGE_ARC_CHART",Assert.Throws<InvalidDataException>(()=>FiniteDomain.ArcParameter(Source.I.N(-1),z)).Message);
    }

    [Fact]
    public void FiniteEdgeArcEndpointErrorIsLengthBoundNotAnAngleTolerance()
    {
        var scale=Source.I.N(4);
        Assert.Equal(Source.I.Q/2,FiniteDomain.LengthError(Source.I.Ratio(1,8),scale));
        var z=Source.I.N(0);var one=Source.I.N(1);
        var p=Source.I.Decimal("0.000000000001");
        var r=FiniteDomain.Trace(z,one,new[]{p,Source.I.Ratio(1,2),one-p},scale);
        Assert.InRange(r.EndpointError,BigInteger.One,Correspondence.Bound);
        Assert.Throws<InvalidDataException>(()=>FiniteDomain.LengthError(p,z));
    }

    [Theory]
    [InlineData(Audit.Z45,false,36,46,209,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,76,86,1009,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,24,34,86,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,96,106,1634,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshContinuouslyCoversItsOwnProjectedFacePolygons(string sha,bool angle,int triangles,int boundary,int pairs,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,angle);
        string content=StepMeshContentFingerprint.Compute(mesh);Assert.Equal(expectedContent,content);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);Assert.Equal(content,legacy.ContentSha256);
        var e=FaceCoverage.Inspect(Manifest(),bytes,sha,mesh,ids,content);
        Assert.Equal(5,e.Faces);Assert.Equal(triangles,e.Triangles);Assert.Equal(boundary,e.BoundarySegments);
        Assert.Equal(boundary,e.AdjacentChecks);Assert.Equal(pairs,e.DisjointChecks);Assert.True(e.MinDet>0);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"VC01_PROJECTED_FACE_COVERAGE_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} q_bits=128 faces={e.Faces} triangles={e.Triangles} boundary_segments={e.BoundarySegments} adjacent={e.AdjacentChecks} disjoint={e.DisjointChecks} min_det={e.MinDet} own_polygon_coverage=PASS new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-projected-face-coverage-{sha}.txt"),record+Environment.NewLine);}
    }

    private static FaceCoverage.P P2(int x,int y)=>new(Source.I.N(x),Source.I.N(y));

    [Fact]
    public void ProjectedBoundaryAllowsConcavityAndCollinearForwardSubdivision()
    {
        var e=FaceCoverage.CertifyBoundary(new[]{P2(0,0),P2(1,0),P2(2,0),P2(2,2),P2(1,1),P2(0,2)});
        Assert.Equal(6,e.Adjacent);Assert.Equal(9,e.Disjoint);
    }

    [Fact]
    public void ProjectedBoundaryRejectsBowTieIntersection()
    {
        Assert.Equal("FACE_CHART_BOUNDARY_INTERSECTION",Assert.Throws<InvalidDataException>(()=>
            FaceCoverage.CertifyBoundary(new[]{P2(0,0),P2(2,2),P2(0,2),P2(2,0)})).Message);
    }

    [Fact]
    public void ProjectedBoundaryRejectsAdjacentRetracing()
    {
        Assert.Equal("FACE_CHART_ADJACENT",Assert.Throws<InvalidDataException>(()=>
            FaceCoverage.CertifyBoundary(new[]{P2(0,0),P2(2,0),P2(1,0),P2(1,1),P2(0,1)})).Message);
    }

    [Fact]
    public void ProjectedBoundaryRejectsNonadjacentTouch()
    {
        Assert.Equal("FACE_CHART_BOUNDARY_INTERSECTION",Assert.Throws<InvalidDataException>(()=>
            FaceCoverage.CertifyBoundary(new[]{P2(0,0),P2(2,0),P2(2,2),P2(1,0),P2(0,2)})).Message);
    }

    [Fact]
    public void ProjectedBoundaryDoesNotTreatUnresolvedIntervalsAsSeparation()
    {
        Assert.True(FaceCoverage.Separated(P2(0,0),P2(1,0),P2(2,0),P2(3,0)));
        Assert.False(FaceCoverage.Separated(P2(0,0),P2(2,0),P2(1,0),P2(3,0)));
        var uncertain=new Source.I(-1,1);
        Assert.False(FaceCoverage.Separated(P2(0,0),P2(2,0),new FaceCoverage.P(Source.I.N(0),uncertain),
            new FaceCoverage.P(Source.I.N(2),uncertain)));
    }

    [Fact]
    public void ProjectedOrientationRequiresStrictLowerDeterminantAndSourceChartDirection()
    {
        var a=P2(0,0);var b=P2(1,0);var c=P2(0,1);
        Assert.Equal(Source.I.Q,FaceCoverage.Orient(a,b,c).Lo);
        Assert.True(FaceCoverage.Orient(a,c,b).Hi<0);
        Assert.Equal(BigInteger.Zero,FaceCoverage.Orient(a,b,P2(2,0)).Lo);
        var uncertain=new FaceCoverage.P(Source.I.N(2),new Source.I(-1,1));
        Assert.True(FaceCoverage.Orient(a,b,uncertain).Lo<=0&&FaceCoverage.Orient(a,b,uncertain).Hi>=0);
        Source.V L(int x,int y,int h)=>new(Source.I.N(x),Source.I.N(y),Source.I.N(h));
        Assert.True(FaceCoverage.Orient(FaceCoverage.Project("#805",L(1,0,1)),
            FaceCoverage.Project("#805",L(0,1,1)),FaceCoverage.Project("#805",L(0,2,2))).Lo>0);
    }

    [Fact]
    public void ProjectedCoverageSurvivesAnInteriorSideDiagonalFlip()
    {
        var (bytes,mesh,ids,_)=Produce(Audit.Z45,false);
        var ix=mesh.TriangleIndices.ToArray();
        var directed=new Dictionary<(int,int),(int Triangle,int Opposite)>();
        var choices=new List<(int A,int B,int C,int D,int First,int Second)>();
        for(int t=0;t<mesh.TriangleCount;t++)
        {
            if(ids[mesh.FaceIndices[t]]!="#805")continue;
            for(int k=0;k<3;k++)
            {
                int a=ix[3*t+k],b=ix[3*t+(k+1)%3],c=ix[3*t+(k+2)%3];
                if(directed.TryGetValue((b,a),out var other)&&other.Opposite!=c)
                    choices.Add((a,b,c,other.Opposite,t,other.Triangle));
                directed.Add((a,b),(t,c));
            }
        }
        var flip=choices.First(f=>!directed.ContainsKey((f.C,f.D))&&!directed.ContainsKey((f.D,f.C)));
        ix[3*flip.First]=flip.C;ix[3*flip.First+1]=flip.A;ix[3*flip.First+2]=flip.D;
        ix[3*flip.Second]=flip.C;ix[3*flip.Second+1]=flip.D;ix[3*flip.Second+2]=flip.B;
        var changed=TopologyCandidate(mesh,ix,mesh.FaceIndices.ToArray());
        var a0=FaceCoverage.Inspect(Manifest(),bytes,Audit.Z45,mesh,ids,StepMeshContentFingerprint.Compute(mesh));
        var b0=FaceCoverage.Inspect(Manifest(),bytes,Audit.Z45,changed,ids,StepMeshContentFingerprint.Compute(changed));
        Assert.Equal(a0 with {MinDet=b0.MinDet},b0);
        Assert.True(a0.MinDet>0&&b0.MinDet>0);
        // No assertion of changed mesh's physical analytic deviation budget.
    }

    [Theory]
    [InlineData(Audit.Z45,false,23,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,43,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,17,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,53,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshHasCertifiedClosedReferenceBoundaryBand(string sha,bool angle,int segments,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,angle);
        string content=StepMeshContentFingerprint.Compute(mesh);Assert.Equal(expectedContent,content);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);Assert.Equal(content,legacy.ContentSha256);
        var e=AnalyticBand.Inspect(Manifest(),bytes,sha,mesh,ids,content,profile.MaximumChordDeviationMillimetres);
        Assert.Equal(5,e.Faces);Assert.Equal(7,e.Lines);Assert.Equal(2,e.Arcs);Assert.Equal(segments,e.Segments);
        foreach(var bound in new[]{e.RawReference,e.Line,e.ArcVertex})
            Assert.InRange(bound,BigInteger.Zero,Correspondence.Bound);
        Assert.True(e.ArcSagitta>0&&e.ArcTotal>=e.ArcSagitta&&e.ArcTotal<=e.ChordBudget);
        Assert.InRange(e.LowerBand,BigInteger.One,e.ChordBudget);Assert.InRange(e.UpperBand,BigInteger.One,e.ChordBudget);
        Assert.InRange(e.FirstSeamBand,BigInteger.Zero,Correspondence.Bound);Assert.InRange(e.SecondSeamBand,BigInteger.Zero,Correspondence.Bound);
        Assert.Equal(2*BigInteger.Max(e.Line,e.ArcTotal),e.SideBand);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"VC01_ANALYTIC_BOUNDARY_BAND_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} q_bits=128 faces={e.Faces} lines={e.Lines} arcs={e.Arcs} segments={e.Segments} raw_reference={e.RawReference} line={e.Line} arc_vertex={e.ArcVertex} arc_sagitta={e.ArcSagitta} arc_total={e.ArcTotal} lower_band={e.LowerBand} upper_band={e.UpperBand} seam1_band={e.FirstSeamBand} seam2_band={e.SecondSeamBand} side_band={e.SideBand} chord_budget={e.ChordBudget} closed_reference_band=PASS new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-analytic-boundary-band-{sha}.txt"),record+Environment.NewLine);}
    }

    private static Source.V V3(int x,int y,int z)=>new(Source.I.N(x),Source.I.N(y),Source.I.N(z));

    [Fact]
    public void AnalyticLinePairsNonuniformSamplesWithoutEndpointError()
    {
        var a=V3(0,0,0);var b=V3(4,0,0);
        var result=AnalyticBand.Line(new[]{a,V3(1,0,0),V3(3,0,0),b},a,b);
        Assert.Equal(BigInteger.Zero,result.Total);
    }

    [Fact]
    public void AnalyticLineRejectsBacktrackingAndSpanOvershoot()
    {
        var a=V3(0,0,0);var b=V3(4,0,0);
        Assert.Equal("REFERENCE_LINE_FORWARD",Assert.Throws<InvalidDataException>(()=>
            AnalyticBand.Line(new[]{a,V3(3,0,0),V3(2,0,0),b},a,b)).Message);
        Assert.Equal("REFERENCE_LINE_FORWARD",Assert.Throws<InvalidDataException>(()=>
            AnalyticBand.Line(new[]{a,V3(5,0,0),b},a,b)).Message);
    }

    [Fact]
    public void AnalyticLineRejectsOffSupportWithCorrectProjectedOrder()
    {
        var a=V3(0,0,0);var b=V3(4,0,0);
        Assert.Equal("REFERENCE_LINE_RESIDUAL",Assert.Throws<InvalidDataException>(()=>
            AnalyticBand.Line(new[]{a,V3(2,1,0),b},a,b)).Message);
    }

    [Fact]
    public void AnalyticSagittaEnclosesKnownQuarterChordAndScalesWithRadius()
    {
        var u=V3(1,0,0);var v=V3(0,1,0);
        var a=AnalyticBand.Sagitta(u,v,Source.I.N(1));
        var b=AnalyticBand.Sagitta(u,v,Source.I.N(2));
        Assert.InRange(a,Source.I.Decimal("0.2928932188134524").Lo,Source.I.Decimal("0.2928932188134526").Hi);
        Assert.Equal(2*a,b);
        Assert.Equal("REFERENCE_ARC_FORWARD",Assert.Throws<InvalidDataException>(()=>
            AnalyticBand.Sagitta(v,u,Source.I.N(1))).Message);
    }

    [Fact]
    public void AnalyticArcCertifiesNonuniformSubarcsAndRejectsBacktracking()
    {
        var a=V3(1,0,0);var b=V3(0,1,0);var z=Source.I.N(0);
        var p=new Source.V(Source.I.Ratio(4,5),Source.I.Ratio(3,5),z);
        var q=new Source.V(Source.I.Ratio(3,5),Source.I.Ratio(4,5),z);
        var e=AnalyticBand.Arc(new[]{a,p,q,b},Source.I.N(1),z);
        Assert.True(e.Total>=e.Sagitta&&e.Sagitta>0);
        Assert.InRange(e.Vertex,BigInteger.Zero,Correspondence.Bound);
        Assert.Equal("REFERENCE_ARC_FORWARD",Assert.Throws<InvalidDataException>(()=>
            AnalyticBand.Arc(new[]{a,q,p,b},Source.I.N(1),z)).Message);
    }

    [Fact]
    public void AnalyticArcRejectsIncorrectQuadrantAndRadialSupport()
    {
        var a=V3(1,0,0);var b=V3(0,1,0);var z=Source.I.N(0);
        Assert.Equal("REFERENCE_ARC_QUADRANT",Assert.Throws<InvalidDataException>(()=>
            AnalyticBand.Arc(new[]{a,V3(-1,1,0),b},Source.I.N(1),z)).Message);
        Assert.Equal("REFERENCE_ARC_RESIDUAL",Assert.Throws<InvalidDataException>(()=>
            AnalyticBand.Arc(new[]{a,V3(1,1,0),b},Source.I.N(1),z)).Message);
    }

    [Theory]
    [InlineData(Audit.Z45,false,36,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,76,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,24,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,96,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void ActualSourceMeshHasExactWorldTriangleCompatibility(string sha,bool angle,int triangles,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,angle);
        string content=StepMeshContentFingerprint.Compute(mesh);Assert.Equal(expectedContent,content);
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);Assert.Equal(content,legacy.ContentSha256);
        var topology=BoundaryTopology.Inspect(Manifest(),bytes,sha,mesh,ids,content);
        var e=World.Inspect(mesh);
        Assert.Equal(triangles,e.Triangles);Assert.Equal(triangles*(triangles-1)/2,e.Pairs);
        Assert.Equal(e.Pairs,e.SameFace+e.CrossFace);Assert.Equal(e.Pairs,e.Disjoint+e.Vertices+e.Edges);
        Assert.Equal(topology.Edges,e.Edges);Assert.Equal(topology.BoundarySegments,e.CrossEdges);
        Assert.True(e.SameFace>0&&e.CrossFace>0&&e.Disjoint>0&&e.Vertices>0);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"VC01_WORLD_TRIANGLE_COMPATIBILITY_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} triangles={e.Triangles} pairs={e.Pairs} same_face={e.SameFace} cross_face={e.CrossFace} disjoint={e.Disjoint} shared_vertices={e.Vertices} shared_edges={e.Edges} cross_edges={e.CrossEdges} mesh_embedding=PASS new_trim=INCONCLUSIVE");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"vc01-world-triangle-{sha}.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void WorldTriangleCompatibilitySurvivesReorderingAndCyclicIndexRotation()
    {
        var (_,mesh,_,_)=Produce(Audit.O45,true);
        int[] order=Enumerable.Range(0,mesh.TriangleCount).Reverse().ToArray();
        var changed=TopologyCandidate(mesh,order.SelectMany(t=>new[]{mesh.TriangleIndices[3*t+1],mesh.TriangleIndices[3*t+2],mesh.TriangleIndices[3*t]}).ToArray(),
            order.Select(t=>mesh.FaceIndices[t]).ToArray());
        Assert.Equal(World.Inspect(mesh),World.Inspect(changed));
    }

    [Theory]
    [InlineData(Audit.Z45,false,36,"4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4")]
    [InlineData(Audit.O45,true,76,"8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA")]
    [InlineData(Audit.Z5,false,24,"C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47")]
    [InlineData(Audit.O5,true,96,"9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A")]
    public void N01ActualConeStageCoupledCandidate(string sha,bool angle,int triangles,string expectedContent)
    {
        var (bytes,mesh,ids,profile)=Produce(sha,angle);
        string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal(expectedContent,content);Assert.Equal(triangles,mesh.TriangleCount);
        var reference=Assert.IsType<ReviewedConicalReferences.Reference>(ReviewedConicalReferences.Find(sha));
        var legacy=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
        Assert.Equal(sha,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);
        string lateral=reference.Faces.Single(f=>f.Role=="lateral").SourceId;
        int[] side=Enumerable.Range(0,triangles).Where(t=>ids[mesh.FaceIndices[t]]==lateral).ToArray();
        Assert.Equal((triangles-4)/2,side.Length);
        (long Ticks,long Cells) Deviation()
        {
            long cells=0,ticks=0;
            foreach(int t in side)
            {
                int a=mesh.TriangleIndices[3*t],b=mesh.TriangleIndices[3*t+1],c=mesh.TriangleIndices[3*t+2];
                long start=Stopwatch.GetTimestamp();
                var r=ConeOracle.Certify(mesh.Positions[a],mesh.Positions[b],mesh.Positions[c],
                    reference.Apex,reference.Axis,reference.SemiAngleRadians,profile.MaximumChordDeviationMillimetres);
                ticks+=Stopwatch.GetTimestamp()-start;
                Assert.Equal(ConeOracle.Outcome.Certified,r.Status);cells+=r.Cells;
            }
            return(ticks,cells);
        }
        (long Ticks,long Cells) Normal(double? limit)
        {
            long cells=0,ticks=0;
            foreach(int t in side)
            {
                int a=mesh.TriangleIndices[3*t],b=mesh.TriangleIndices[3*t+1],c=mesh.TriangleIndices[3*t+2];
                long start=Stopwatch.GetTimestamp();
                var r=ConeOracle.CertifyNormals(mesh.Positions[a],mesh.Positions[b],mesh.Positions[c],
                    mesh.Normals[a],mesh.Normals[b],mesh.Normals[c],reference.Apex,reference.Axis,
                    reference.SemiAngleRadians,true,limit);
                ticks+=Stopwatch.GetTimestamp()-start;
                Assert.Equal(ConeOracle.Outcome.Certified,r.Status);cells+=r.Cells;
            }
            return(ticks,cells);
        }
        static long Median(long[] x)=>x.OrderBy(v=>v).ElementAt(1);
        var limit=profile.MaximumFacetNormalDeviationRadians;
        var dw=Deviation();var nw=Normal(limit);var zw=Normal(null);
        var dt=new long[3];var nt=new long[3];var zt=new long[3];
        for(int sample=0;sample<3;sample++)
        {
            // Alternate stage order to reduce systematic order bias. The null
            // call is a diagnostic counterfactual, not a new admission profile.
            (long Ticks,long Cells) x,y,z;
            if(sample==1){z=Normal(null);y=Normal(limit);x=Deviation();}
            else{x=Deviation();y=Normal(limit);z=Normal(null);}
            Assert.Equal(dw.Cells,x.Cells);Assert.Equal(nw.Cells,y.Cells);Assert.Equal(zw.Cells,z.Cells);
            dt[sample]=x.Ticks;nt[sample]=y.Ticks;zt[sample]=z.Ticks;
        }
        Assert.Equal((long)side.Length,dw.Cells);Assert.Equal((long)side.Length,zw.Cells);
        Assert.Equal((long)side.Length,nw.Cells);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"DR12_N01_STAGE_COUPLED_CANDIDATE_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} triangles={triangles} side={side.Length} angle_explicit={(angle?1:0)} repeats=3 frequency={Stopwatch.Frequency} deviation_cells={dw.Cells} normal_cells={nw.Cells} normal_null_cells={zw.Cells} deviation_ticks={string.Join(",",dt)} normal_ticks={string.Join(",",nt)} normal_null_ticks={string.Join(",",zt)} deviation_median={Median(dt)} normal_median={Median(nt)} normal_null_median={Median(zt)} acceptance=UNCHANGED");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"dr12-n01-stage-{sha}.txt"),record+Environment.NewLine);}

        // PB01 V02: diagnostic protocol only. Do not change admission or
        // run these repetitions from the product/Viewer path.
        long ParentAudit()
        {
            long start=Stopwatch.GetTimestamp();
            var result=Legacy.Verify(sha,bytes,mesh,ids,profile,content);
            long ticks=Stopwatch.GetTimestamp()-start;
            Assert.Equal(legacy.SourceSha256,result.SourceSha256);
            Assert.Equal(legacy.ProfileSha256,result.ProfileSha256);
            Assert.Equal(legacy.ContentSha256,result.ContentSha256);
            Assert.Equal(legacy.BindingSha256,result.BindingSha256);
            return ticks;
        }
        const int warmup=10,repeats=30;
        var wd=new long[repeats];var wn=new long[repeats];var wz=new long[repeats];var wa=new long[repeats];
        (long D,long N,long Z,long A) Sample(bool reverse)
        {
            (long Ticks,long Cells) d,n,z;
            long a;
            if(reverse){a=ParentAudit();z=Normal(null);n=Normal(limit);d=Deviation();}
            else{d=Deviation();n=Normal(limit);z=Normal(null);a=ParentAudit();}
            Assert.Equal(dw.Cells,d.Cells);Assert.Equal(nw.Cells,n.Cells);Assert.Equal(zw.Cells,z.Cells);
            return(d.Ticks,n.Ticks,z.Ticks,a);
        }
        for(int i=0;i<warmup;i++)Sample(i%2!=0);
        var gcBefore=Enumerable.Range(0,3).Select(GC.CollectionCount).ToArray();
        for(int i=0;i<repeats;i++)
        {
            var sample=Sample(i%2!=0);
            wd[i]=sample.D;wn[i]=sample.N;wz[i]=sample.Z;wa[i]=sample.A;
        }
        var gcAfter=Enumerable.Range(0,3).Select(GC.CollectionCount).ToArray();
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        static string Timing(string name,long[] samples)
        {
            Assert.All(samples,t=>Assert.True(t>0));
            var sorted=samples.OrderBy(t=>t).ToArray();
            // Integral median, rounded down; p95 is nearest rank (29 of 30).
            long median=sorted[14]+(sorted[15]-sorted[14])/2;
            return FormattableString.Invariant($"{name}_ticks={string.Join(",",samples)} {name}_median={median} {name}_p95={sorted[28]} {name}_max={sorted[29]}");
        }
        string warmed=FormattableString.Invariant($"PB01_V02_WARM_STAGE_PASS source_sha256={sha} profile_sha256={profile.ProfileSha256} content_sha256={content} binding_sha256={legacy.BindingSha256} triangles={triangles} side={side.Length} angle_explicit={(angle?1:0)} warmup={warmup} repeats={repeats} frequency={Stopwatch.Frequency} deviation_cells={dw.Cells} normal_cells={nw.Cells} normal_null_cells={zw.Cells} runtime={Environment.Version} os={Environment.OSVersion.Version} arch={System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture} logical_cpu={Environment.ProcessorCount} server_gc={(System.Runtime.GCSettings.IsServerGC?1:0)} gc_latency={System.Runtime.GCSettings.LatencyMode} gc0={gcAfter[0]-gcBefore[0]} gc1={gcAfter[1]-gcBefore[1]} gc2={gcAfter[2]-gcBefore[2]} {Timing("deviation",wd)} {Timing("normal",wn)} {Timing("normal_null",wz)} {Timing("parent_audit",wa)} acceptance=UNCHANGED");
        output.WriteLine(warmed);
        if(!string.IsNullOrWhiteSpace(dir))File.WriteAllText(Path.Combine(dir,$"pb01-v02-stage-{sha}.txt"),warmed+Environment.NewLine);
    }

    [Fact]
    public void N01ClosedLongSideFanWithRecomputedContentRejectedByActiveAudit()
    {
        // Independent negative construction on the exact reviewed Z45 source.
        // Preserve all vertex positions, normals, face map, cap and radial
        // triangles. Replace only the lateral strip by two fans in its
        // (azimuth,height) rectangle, sharing the long diagonal L0-H8.
        var (bytes,mesh,ids,profile)=Produce(Audit.Z45,false);
        string original=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal("4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4",original);
        Assert.Equal(0.025,profile.MaximumChordDeviationMillimetres);
        Assert.Equal(original,Legacy.Verify(Audit.Z45,bytes,mesh,ids,profile,original).ContentSha256);
        var reference=Assert.IsType<ReviewedConicalReferences.Reference>(ReviewedConicalReferences.Find(Audit.Z45));
        string sideId=reference.Faces.Single(f=>f.Role=="lateral").SourceId;
        int[] side=Enumerable.Range(0,mesh.TriangleCount).Where(t=>ids[mesh.FaceIndices[t]]==sideId).ToArray();
        Assert.Equal(16,side.Length);Assert.Equal(36,mesh.TriangleCount);
        var vertices=side.SelectMany(t=>mesh.TriangleIndices.Skip(3*t).Take(3)).Distinct().ToArray();
        int[] Ring(double h)=>vertices.Where(i=>Math.Abs(mesh.Positions[i].Z-h)<1e-9)
            .OrderBy(i=>Math.Atan2(mesh.Positions[i].Y,mesh.Positions[i].X)).ToArray();
        int[] low=Ring(1),high=Ring(2);
        Assert.Equal(9,low.Length);Assert.Equal(9,high.Length);
        Assert.Equal(18,vertices.Length);
        Assert.Equal(new MeshPoint(1,0,1),mesh.Positions[low[0]]);
        Assert.Equal(new MeshPoint(0,2,2),mesh.Positions[high[^1]]);
        var indices=mesh.TriangleIndices.ToArray();
        var fan=new List<int>();
        for(int i=0;i<8;i++)fan.AddRange(new[]{low[i],low[i+1],high[^1]});
        for(int i=0;i<8;i++)fan.AddRange(new[]{low[0],high[i+1],high[i]});
        for(int i=0;i<side.Length;i++)Array.Copy(fan.ToArray(),3*i,indices,3*side[i],3);
        int[] nonSide=Enumerable.Range(0,mesh.TriangleCount).Except(side).ToArray();
        foreach(int t in nonSide)Assert.Equal(mesh.TriangleIndices.Skip(3*t).Take(3),indices.Skip(3*t).Take(3));
        var altered=new MeshSnapshot(mesh.Revision,mesh.Unit,mesh.Frame,mesh.Positions.ToArray(),
            indices,mesh.Normals.ToArray(),mesh.FaceIndices.ToArray());
        Assert.Equal(mesh.Positions.ToArray(),altered.Positions.ToArray());
        Assert.Equal(mesh.Normals.ToArray(),altered.Normals.ToArray());
        Assert.Equal(mesh.FaceIndices.ToArray(),altered.FaceIndices.ToArray());
        // Independently reconcile welded directed incidence and Euler number.
        var edges=new Dictionary<(MeshPoint,MeshPoint),int>();
        void Edge(MeshPoint a,MeshPoint b)=>edges[(a,b)]=edges.GetValueOrDefault((a,b))+1;
        for(int t=0;t<altered.TriangleCount;t++)
        {
            var a=altered.Positions[indices[3*t]];var b=altered.Positions[indices[3*t+1]];var c=altered.Positions[indices[3*t+2]];
            Edge(a,b);Edge(b,c);Edge(c,a);
        }
        Assert.All(edges,e=>{Assert.Equal(1,e.Value);Assert.Equal(1,edges.GetValueOrDefault((e.Key.Item2,e.Key.Item1)));});
        int unique=altered.Positions.Distinct().Count();
        Assert.Equal(20,unique);Assert.Equal(108,edges.Count);
        Assert.Equal(2,unique-edges.Count/2+altered.TriangleCount);
        // At t=2/5 on L0->H8: (0.6,0.8,1.4), ||w||=1.
        // F=(1-1.4)/sqrt(2)=-sqrt(2)/5, a strict interior-edge witness.
        var l=mesh.Positions[low[0]];var h=mesh.Positions[high[^1]];
        var point=new MeshPoint(.6*l.X+.4*h.X,.6*l.Y+.4*h.Y,.6*l.Z+.4*h.Z);
        double residual=(Math.Sqrt(point.X*point.X+point.Y*point.Y)-point.Z)/Math.Sqrt(2);
        Assert.InRange(residual,-Math.Sqrt(2)/5-1e-12,-Math.Sqrt(2)/5+1e-12);
        Assert.True(residual< -profile.MaximumChordDeviationMillimetres);
        string content=StepMeshContentFingerprint.Compute(altered);
        Assert.NotEqual(original,content);
        Assert.Equal("CONE_AUDIT_CONTENT",Assert.Throws<InvalidDataException>(()=>
            Legacy.Verify(Audit.Z45,bytes,altered,ids,profile,original)).Message);
        Assert.Equal("CONE_AUDIT_DEVIATION",Assert.Throws<InvalidDataException>(()=>
            Legacy.Verify(Audit.Z45,bytes,altered,ids,profile,content)).Message);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(altered));
        string record=FormattableString.Invariant($"DR12_N01_CLOSED_FAN_NEGATIVE_PASS source_sha256={Audit.Z45} profile_sha256={profile.ProfileSha256} original_content_sha256={original} altered_content_sha256={content} triangles=36 lateral=16 welded_vertices={unique} directed_edges={edges.Count} euler=2 chord_mm=0.025 witness_mm={residual:R} stale_hash=REJECT_CONTENT recomputed_hash=REJECT_DEVIATION reviewer_exact=NOT_PROVIDED");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"dr12-n01-closed-fan-negative.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void N01ActualZ45TighterChordCertifiesPreviouslyRejectedMesh()
    {
        var (bytes,mesh,ids,profile)=Produce(Audit.Z45,false,0.004);
        string content=StepMeshContentFingerprint.Compute(mesh);
        Assert.Equal(0.004,profile.MaximumChordDeviationMillimetres);
        Assert.Null(profile.MaximumFacetNormalDeviationRadians);
        var reference=Assert.IsType<ReviewedConicalReferences.Reference>(ReviewedConicalReferences.Find(Audit.Z45));
        string lateral=reference.Faces.Single(f=>f.Role=="lateral").SourceId;
        // Same source, profile, ordered mesh and triangle as V02.
        Assert.Equal("4146595124B0D929EFAC8000E4CE9ABCBF3FA2A0B6600DA3704A5CC75C7E61D3",profile.ProfileSha256);
        Assert.Equal("C832B1A0F4FBFBCEB01A8D95A49BBA98E92F77A7EE137D62594B788C02DFC418",content);
        Assert.Equal(76,mesh.TriangleCount);
        const int t=1;
        Assert.Equal(lateral,ids[mesh.FaceIndices[t]]);
        int a=mesh.TriangleIndices[3*t],b=mesh.TriangleIndices[3*t+1],c=mesh.TriangleIndices[3*t+2];
        ConeOracle.Result D()=>ConeOracle.Certify(mesh.Positions[a],mesh.Positions[b],mesh.Positions[c],
            reference.Apex,reference.Axis,reference.SemiAngleRadians,profile.MaximumChordDeviationMillimetres);
        ConeOracle.NormalResult N()=>ConeOracle.CertifyNormals(mesh.Positions[a],mesh.Positions[b],mesh.Positions[c],
            mesh.Normals[a],mesh.Normals[b],mesh.Normals[c],reference.Apex,reference.Axis,reference.SemiAngleRadians,true,null);
        var dw=D();var nw=N();
        Assert.Equal(ConeOracle.Outcome.Certified,dw.Status);Assert.Equal(1,dw.Cells);Assert.Equal(1,nw.Cells);
        Assert.Equal(ConeOracle.Outcome.Certified,nw.Status);
        var dt=new long[3];var nt=new long[3];
        for(int i=0;i<3;i++)
        {
            long start=Stopwatch.GetTimestamp();var dv=D();dt[i]=Stopwatch.GetTimestamp()-start;
            start=Stopwatch.GetTimestamp();var nv=N();nt[i]=Stopwatch.GetTimestamp()-start;
            Assert.Equal(dw.Status,dv.Status);Assert.Equal(dw.Cells,dv.Cells);
            Assert.Equal(nw.Status,nv.Status);Assert.Equal(nw.Cells,nv.Cells);
        }
        var legacy=Legacy.Verify(Audit.Z45,bytes,mesh,ids,profile,content);
        Assert.Equal(Audit.Z45,legacy.SourceSha256);Assert.Equal(profile.ProfileSha256,legacy.ProfileSha256);
        Assert.Equal(content,StepMeshContentFingerprint.Compute(mesh));
        string record=FormattableString.Invariant($"DR12_N01_TIGHT_SOURCE_DEVIATION_CANDIDATE_PASS source_sha256={Audit.Z45} profile_sha256={profile.ProfileSha256} content_sha256={content} chord_mm=0.004 triangles={mesh.TriangleCount} measured_triangle_ordinal={t} deviation=Certified deviation_cells={dw.Cells} normal=Certified normal_cells={nw.Cells} repeats=3 frequency={Stopwatch.Frequency} deviation_ticks={string.Join(",",dt)} normal_ticks={string.Join(",",nt)} deviation_median={dt.OrderBy(v=>v).ElementAt(1)} normal_median={nt.OrderBy(v=>v).ElementAt(1)} legacy=ACCEPT");
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"dr12-n01-tight-source.txt"),record+Environment.NewLine);}
    }
}
