using System.Globalization;
using System.Numerics;
using MPC.Mesh.Contract;
using S=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using M=global::MPC.StepMesh.Probe.Tests.IndependentSourceMeshCorrespondence;
using T=global::MPC.StepMesh.Probe.Tests.IndependentSourceBoundaryTopology;
using C=global::MPC.StepMesh.Probe.Tests.IndependentProjectedFaceCoverage;

namespace MPC.StepMesh.Probe.Tests;

// Closed analytic reference derived from the raw cone support. This is
// NOT a claim that all finite decimal STEP curves form that exact closure.
internal static class IndependentAnalyticBoundaryBand
{
    internal sealed record EdgeBound(BigInteger Vertex,BigInteger Sagitta,BigInteger Total);
    internal sealed record Result(int Faces,int Lines,int Arcs,int Segments,BigInteger RawReference,
        BigInteger Line,BigInteger ArcVertex,BigInteger ArcSagitta,BigInteger ArcTotal,
        BigInteger LowerBand,BigInteger UpperBand,BigInteger FirstSeamBand,BigInteger SecondSeamBand,BigInteger SideBand,BigInteger ChordBudget);
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    private static BigInteger Max(BigInteger a,BigInteger b)=>BigInteger.Max(a,b);
    private static S.V V(S.I x,S.I y,S.I z)=>new(x,y,z);
    private static S.V UnitRay(S.V p)
    {
        Check(p.X.Lo>0&&p.Y.Lo>0,"REFERENCE_ARC_QUADRANT");
        var length=M.Radius(p);var z=S.I.N(0);
        return V(p.X/length,p.Y/length,z);
    }
    internal static BigInteger Sagitta(S.V u,S.V v,S.I radius)
    {
        Check(radius.Lo>0,"REFERENCE_ARC_RADIUS");
        var cross=u.X*v.Y-u.Y*v.X;
        Check(cross.Lo>0,"REFERENCE_ARC_FORWARD");
        // Unit rays on the positive quarter branch. Exact-real formula for
        // the maximum radial deficit of the corrected chord.
        var cosHalf=((S.I.N(1)+u.X*v.X+u.Y*v.Y)/S.I.N(2)).Sqrt();
        return Max(BigInteger.Zero,(radius*(S.I.N(1)-cosHalf)).Hi);
    }
    internal static EdgeBound Line(IReadOnlyList<S.V> points,S.V a,S.V b)
    {
        Check(points.Count>=2,"REFERENCE_LINE_COUNT");
        S.V d=b-a;
        S.I square=M.Square(d.X)+M.Square(d.Y)+M.Square(d.Z);
        Check(square.Lo>0,"REFERENCE_LINE_SPAN");
        S.I previous=S.I.N(0);
        BigInteger error=M.Norm(points[0]-a).Hi;
        for(int i=1;i<points.Count;i++)
        {
            var t=i==points.Count-1?S.I.N(1):(points[i]-a).Dot(d)/square;
            Check(t.Lo>previous.Hi&&t.Hi<=S.I.Q,"REFERENCE_LINE_FORWARD");
            S.V target=i==points.Count-1?b:a+d*t;
            error=Max(error,M.Norm(points[i]-target).Hi);previous=t;
        }
        Check(error<=M.Bound,"REFERENCE_LINE_RESIDUAL");
        // Paired affine interpolation preserves this maximum vertex error
        // along every segment, and strict t order covers the reference line.
        return new(error,BigInteger.Zero,error);
    }
    internal static EdgeBound Arc(IReadOnlyList<S.V> points,S.I radius,S.I h)
    {
        Check(points.Count>=2&&radius.Lo>0,"REFERENCE_ARC_COUNT");
        var z=S.I.N(0);var one=S.I.N(1);
        S.V previous=V(one,z,z);
        BigInteger vertex=M.Norm(points[0]-V(radius,z,h)).Hi;
        BigInteger sag=0,total=0;
        BigInteger prior=vertex;
        for(int i=1;i<points.Count;i++)
        {
            S.V ray=i==points.Count-1?V(z,one,z):UnitRay(points[i]);
            BigInteger error=M.Norm(points[i]-V(radius*ray.X,radius*ray.Y,h)).Hi;
            BigInteger segmentSag=Sagitta(previous,ray,radius);
            vertex=Max(vertex,error);sag=Max(sag,segmentSag);
            total=Max(total,Max(prior,error)+segmentSag);
            prior=error;previous=ray;
        }
        Check(vertex<=M.Bound,"REFERENCE_ARC_RESIDUAL");
        // Interpolate between actual and corrected chord endpoints, then
        // radially project the corrected chord to the analytic circle. Its
        // angle traverses each subarc exactly once; displacement is bounded
        // by endpoint residual plus local sagitta on the entire chord.
        return new(vertex,sag,total);
    }
    internal static Result Inspect(byte[] manifest,byte[] captured,string sha,MeshSnapshot mesh,IReadOnlyList<string> ids,string content,double chord)
    {
        // Retain source, metric, finite-domain, topology and own-polygon
        // coverage gates. This proof uses no production tessellation layout.
        C.Inspect(manifest,captured,sha,mesh,ids,content);
        var topology=T.InspectWithChains(manifest,captured,sha,mesh,ids,content);
        var s=S.Inspect(captured,sha);
        var z=S.I.N(0);
        var h0=s.LowerHeight;var h1=s.UpperHeight;
        var r0=s.Slope*h0;var r1=s.Slope*h1;
        Check(h0.Lo>0&&h1.Lo>h0.Hi&&r0.Lo>0&&r1.Lo>r0.Hi,"REFERENCE_CONE_DOMAIN");
        S.V[] corners=[V(z,z,h0),V(r0,z,h0),V(z,r0,h0),V(z,z,h1),V(r1,z,h1),V(z,r1,h1)];
        S.V Corner(string id)
        {
            Check(id.StartsWith('#')&&int.TryParse(id[1..],NumberStyles.None,CultureInfo.InvariantCulture,out _),"REFERENCE_CORNER");
            int i=int.Parse(id[1..],CultureInfo.InvariantCulture)-7;
            Check(i>=0&&i<corners.Length,"REFERENCE_CORNER");return corners[i];
        }
        S.V Local(S.V p)=>M.Chart(p,s);
        BigInteger raw=0;
        for(int i=0;i<corners.Length;i++)raw=Max(raw,M.Norm(Local(s.Corners[i])-corners[i]).Hi);
        // Same circle axes; translation plus radius difference bounds the
        // full corresponding raw/reference circle supports, not STEP closure.
        raw=Max(raw,M.Norm(Local(s.LowerCenter)-corners[0]).Hi+(s.LowerRadius-r0).AbsMax);
        raw=Max(raw,M.Norm(Local(s.UpperCenter)-corners[3]).Hi+(s.UpperRadius-r1).AbsMax);
        Check(raw<=M.Bound,"REFERENCE_RAW_RECONCILIATION");
        var budget=M.Binary(chord).Lo;Check(budget>0,"REFERENCE_CHORD_BUDGET");
        var faceBands=topology.Faces.ToDictionary(f=>f.FaceId,_=>BigInteger.Zero,StringComparer.Ordinal);
        int lines=0,arcs=0,segments=0;
        BigInteger line=0,arcVertex=0,arcSag=0,arcTotal=0;
        foreach(var chain in topology.Chains)
        {
            var points=chain.Points.Select(p=>Local(M.World(p))).ToArray();
            segments+=points.Length-1;
            EdgeBound e;
            if(chain.EdgeId=="#27"||chain.EdgeId=="#40")
            {
                bool low=chain.EdgeId=="#27";
                Check(chain.Start==(low?"#8":"#11")&&chain.End==(low?"#9":"#12"),"REFERENCE_ARC_BINDING");
                e=Arc(points,low?r0:r1,low?h0:h1);
                arcVertex=Max(arcVertex,e.Vertex);arcSag=Max(arcSag,e.Sagitta);arcTotal=Max(arcTotal,e.Total);arcs++;
            }
            else
            {
                e=Line(points,Corner(chain.Start),Corner(chain.End));line=Max(line,e.Total);lines++;
            }
            Check(e.Total<=budget,"REFERENCE_CHORD_EXCEEDED");
            foreach(string face in new[]{chain.FirstFace,chain.SecondFace})
            {
                // L-infinity in chart: each coordinate is a unit component
                // except side v-u, whose Lipschitz factor is <=2.
                var bound=face=="#805"?2*e.Total:e.Total;
                faceBands[face]=Max(faceBands[face],bound);
            }
        }
        Check(lines==7&&arcs==2&&segments==topology.Certificate.BoundarySegments&&faceBands.Count==5,"REFERENCE_EDGE_INVENTORY");
        // Continuous corner-consistent boundary pairing for each projected
        // face gives a straight homotopy within the stated band of its
        // closed analytic reference boundary. Winding is invariant outside
        // this band: polygon/reference inside-outside agree there. This
        // bounds coverage discrepancy; it does not assert equality within
        // the band or exact geometry of the inconsistent raw STEP trims.
        return new(faceBands.Count,lines,arcs,segments,raw,line,arcVertex,arcSag,arcTotal,
            faceBands["#801"],faceBands["#802"],faceBands["#803"],faceBands["#804"],faceBands["#805"],budget);
    }
}
