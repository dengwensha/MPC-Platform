using System.Numerics;
using MPC.Mesh.Contract;
using S=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using M=global::MPC.StepMesh.Probe.Tests.IndependentSourceMeshCorrespondence;
using T=global::MPC.StepMesh.Probe.Tests.IndependentSourceBoundaryTopology;
using F=global::MPC.StepMesh.Probe.Tests.IndependentFiniteEdgeDomain;

namespace MPC.StepMesh.Probe.Tests;

// Test-only certificate of the actual mesh's affine projected polygonal
// face domains. Not a certificate of equality with analytic STEP trims.
internal static class IndependentProjectedFaceCoverage
{
    internal readonly record struct P(S.I X,S.I Y)
    {
        public static P operator -(P a,P b)=>new(a.X-b.X,a.Y-b.Y);
    }
    internal sealed record BoundaryResult(int Adjacent,int Disjoint);
    internal sealed record Result(int Faces,int Triangles,int BoundarySegments,int AdjacentChecks,int DisjointChecks,BigInteger MinDet);
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    private static S.I Cross(P a,P b)=>a.X*b.Y-a.Y*b.X;
    private static S.I Dot(P a,P b)=>a.X*b.X+a.Y*b.Y;
    internal static S.I Orient(P a,P b,P c)=>Cross(b-a,c-a);
    private static bool Nonzero(S.I v)=>v.Lo>0||v.Hi<0;
    private static bool SameStrictSide(S.I a,S.I b)=>(a.Lo>0&&b.Lo>0)||(a.Hi<0&&b.Hi<0);
    private static bool AxisSeparated(S.I a,S.I b,S.I c,S.I d)=>
        BigInteger.Max(a.Hi,b.Hi)<BigInteger.Min(c.Lo,d.Lo)||
        BigInteger.Max(c.Hi,d.Hi)<BigInteger.Min(a.Lo,b.Lo);

    // Either disjoint coordinate ranges or a strict supporting-line
    // separation suffices for the two closed segments. An unresolved
    // interval comparison is not a proof of separation.
    internal static bool Separated(P a,P b,P c,P d)=>
        AxisSeparated(a.X,b.X,c.X,d.X)||AxisSeparated(a.Y,b.Y,c.Y,d.Y)||
        SameStrictSide(Orient(a,b,c),Orient(a,b,d))||
        SameStrictSide(Orient(c,d,a),Orient(c,d,b));

    internal static BoundaryResult CertifyBoundary(IReadOnlyList<P> p)
    {
        int n=p.Count;Check(n>=3,"FACE_CHART_BOUNDARY_COUNT");
        int adjacent=0,disjoint=0;
        for(int i=0;i<n;i++)
        {
            P a=p[i],b=p[(i+1)%n],c=p[(i+2)%n];
            P back=a-b,forward=c-b;
            Check(Nonzero(back.X)||Nonzero(back.Y),"FACE_CHART_BOUNDARY_EDGE");
            // Two incident straight segments share only the endpoint if
            // their rays are non-collinear or form a strictly obtuse angle.
            // Opposite collinear rays are allowed; same-ray overlap is not.
            Check(Nonzero(Cross(back,forward))||Dot(back,forward).Hi<0,"FACE_CHART_ADJACENT");
            adjacent++;
        }
        for(int i=0;i<n;i++)for(int j=i+1;j<n;j++)
        {
            if(j==i+1||(i==0&&j==n-1))continue;
            Check(Separated(p[i],p[(i+1)%n],p[j],p[(j+1)%n]),"FACE_CHART_BOUNDARY_INTERSECTION");
            disjoint++;
        }
        return new(adjacent,disjoint);
    }

    // The real-valued source cone chart is affine in world position.
    // On the quarter-cone side use (v-u,h), not a nonlinear angular chart;
    // its increasing first coordinate follows the positive quarter sweep.
    // Each selected projection preserves source outward face orientation.
    internal static P Project(string face,S.V p)=>face switch
    {
        "#801"=>new(p.Y,p.X), // lower cap: -axis
        "#802"=>new(p.X,p.Y), // upper cap: +axis
        "#803"=>new(p.X,p.Z), // radial plane: -v
        "#804"=>new(p.Z,p.Y), // radial plane: -u
        "#805"=>new(p.Y-p.X,p.Z), // outward radial side on quarter cone
        _=>throw new InvalidDataException("FACE_CHART_SCOPE")
    };

    internal static Result Inspect(byte[] manifest,byte[] captured,string sha,MeshSnapshot mesh,IReadOnlyList<string> ids,string content)
    {
        // Bind metric support, exact ordered topology, finite source-domain
        // traces, and the source frame. Each is a distinct earlier gate.
        F.Inspect(manifest,captured,sha,mesh,ids,content);
        var t=T.InspectWithChains(manifest,captured,sha,mesh,ids,content);
        var source=S.Inspect(captured,sha);
        var cache=new Dictionary<(string,MeshPoint),P>();
        P Chart(string face,MeshPoint p)
        {
            var key=(face,p);
            if(!cache.TryGetValue(key,out var value))
            {
                value=Project(face,M.Chart(M.World(p),source));cache.Add(key,value);
            }
            return value;
        }
        BigInteger? min=null;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            string face=ids[mesh.FaceIndices[i]];
            P a=Chart(face,mesh.Positions[mesh.TriangleIndices[3*i]]);
            P b=Chart(face,mesh.Positions[mesh.TriangleIndices[3*i+1]]);
            P c=Chart(face,mesh.Positions[mesh.TriangleIndices[3*i+2]]);
            // Each projected triangle is affine. A strictly positive lower
            // determinant therefore certifies its entire interior Jacobian.
            var det=Orient(a,b,c);
            Check(det.Lo>0,"FACE_CHART_TRIANGLE_ORIENTATION");
            min=min.HasValue?BigInteger.Min(min.Value,det.Lo):det.Lo;
        }
        int segments=0,adjacent=0,disjoint=0;
        foreach(var f in t.Faces)
        {
            var b=CertifyBoundary(f.Points.Select(p=>Chart(f.FaceId,p)).ToArray());
            segments+=f.Points.Length;adjacent+=b.Adjacent;disjoint+=b.Disjoint;
        }
        Check(t.Faces.Length==t.Certificate.FaceDisks&&segments==2*t.Certificate.BoundarySegments&&
            adjacent==segments&&min.HasValue,"FACE_CHART_INVENTORY");

        // The certified abstract face is an oriented disk. All triangles
        // have positive projected determinant, and the oriented boundary
        // embeds as one simple polygon. Summing signed triangle areas
        // makes the boundary CCW. For a regular point off projected edges,
        // winding/degree equals the number of preimages (each +1): one
        // inside the polygon and zero outside. Interior edge neighborhoods
        // are open by opposing incidence; the cyclic link at an interior
        // vertex has strictly positive turns and nonzero winding, hence
        // its projected star is open as well. Thus no extra interior
        // contact, overlap, hole or excursion can hide on the skeleton.
        // This proves continuous coverage of the mesh's OWN projected
        // polygon, not equality to the analytic source's trimmed domain.
        return new(t.Faces.Length,mesh.TriangleCount,segments,adjacent,disjoint,min!.Value);
    }
}
