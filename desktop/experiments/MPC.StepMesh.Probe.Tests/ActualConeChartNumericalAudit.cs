using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;

namespace MPC.StepMesh.Probe.Tests;

// Numerical correspondence gate only: exact rational nominal chart and exact
// bounds on observed binary64 inputs. No snapping, new acceptance tolerance,
// source-to-chart equivalence or claim of trim coverage from a small residual.
internal static class ActualConeChartNumericalAudit
{
    internal const string TrimPin="381199306E4992972DB2A4DF42A1FB61458D76EA622F2741DAF5E741B35B5184";
    internal const string Z45="56A5E3EE6C44C83026708346467B284E20B7BB553C1AF28152524381014E95A2";
    internal const string O45="71BB757278C22B7D9B116EE15037B7B53EEB8665BC673025514DF3FFC7A87937";
    internal const string Z5="00D90535E2230FA5222C80D5196E70C191EF20AC3C5E709B39B67F73446375D0";
    internal const string O5="504BCF27AA85D1F3A44B7E0114D97D772C18C019812D44AA34288690D1F0983B";
    // Measurement ceilings for this exact-head diagnostic; never mesh budgets.
    internal const double ArithmeticCeiling=1e-12, NominalCeiling=1e-10;
    private static readonly BigInteger Q=BigInteger.One<<1074;
    private static BigInteger E(double x)
    {
        Check(double.IsFinite(x)&&Math.Abs(x)<=1e6,"CONE_CORRESPONDENCE_NUMERIC_SCOPE");
        return IndependentPlanarTrimOracle.Exact(x);
    }
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    internal readonly record struct Local(BigInteger X,BigInteger Y,BigInteger H,int Denominator,bool Rounded)
    {
        internal BigInteger RadialSquared=>X*X+Y*Y;
    }
    internal sealed class Frame
    {
        private readonly MeshPoint origin;
        private readonly int[][] rows;
        internal int D {get;}
        internal Frame(bool oblique)
        {
            origin=oblique?new(11,-7,19):default;
            D=oblique?3:1;
            rows=oblique?new[]{new[]{2,-1,2},new[]{2,2,-1},new[]{-1,2,2}}:
                new[]{new[]{1,0,0},new[]{0,1,0},new[]{0,0,1}};
            int Dot(int[] a,int[] b)=>a.Zip(b,(x,y)=>x*y).Sum();
            Check(Enumerable.Range(0,3).All(i=>Enumerable.Range(0,3).All(j=>Dot(rows[i],rows[j])==(i==j?D*D:0))),
                "CONE_CORRESPONDENCE_FRAME");
            var u=rows[0];var v=rows[1];var n=rows[2];
            Check(u[1]*v[2]-u[2]*v[1]==D*n[0]&&u[2]*v[0]-u[0]*v[2]==D*n[1]&&
                u[0]*v[1]-u[1]*v[0]==D*n[2],"CONE_CORRESPONDENCE_FRAME");
        }
        // Exact projection onto the nominal rational basis (orthonormal
        // over Q); result numerator over D*2^1074. Compare a separate
        // double execution against this exact rational result, not vice versa.
        internal Local Project(MeshPoint p)
        {
            BigInteger[] q=[E(p.X)-E(origin.X),E(p.Y)-E(origin.Y),E(p.Z)-E(origin.Z)];
            double[] f=[p.X-origin.X,p.Y-origin.Y,p.Z-origin.Z];
            var exact=rows.Select(row=>row[0]*q[0]+row[1]*q[1]+row[2]*q[2]).ToArray();
            var rounded=rows.Select(row=>(row[0]*f[0]+row[1]*f[1]+row[2]*f[2])/D).ToArray();
            var errors=exact.Select((x,i)=>BigInteger.Abs(x-D*E(rounded[i]))).ToArray();
            Check(errors.All(x=>x<=D*E(ArithmeticCeiling)),"CONE_CORRESPONDENCE_ARITHMETIC_BOUND");
            return new(exact[0],exact[1],exact[2],D,errors.Any(x=>!x.IsZero));
        }
        internal void Direction(MeshPoint raw,int row)
        {
            BigInteger[] values=[E(raw.X),E(raw.Y),E(raw.Z)];
            Check(Enumerable.Range(0,3).All(i=>BigInteger.Abs(D*values[i]-Q*rows[row][i])<=D*E(ArithmeticCeiling)),
                "CONE_CORRESPONDENCE_DIRECTION");
        }
    }
    internal sealed record ChartAudit(VerificationOutcome Outcome,string Code,int Vertices,int SideVertices,int RoundedVertices,
        int SideOffNominal,int PlaneOffNominal,int RingOffNominal,int OutsideNominal,int RingVertices);

    private static string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
    private static MeshPoint Point(JsonElement element)
    {
        var a=element.EnumerateArray().Select(x=>x.GetDouble()).ToArray();
        Check(a.Length==3,"CONE_CORRESPONDENCE_REFERENCE");return new(a[0],a[1],a[2]);
    }
    private static string S(JsonElement x,string p)=>x.GetProperty(p).GetString()!;
    private static BigInteger Sq(BigInteger x)=>x*x;
    private static bool WithinRadial(BigInteger squared,BigInteger target,BigInteger margin)
    {
        BigInteger lo=BigInteger.Max(0,target-margin),hi=target+margin;
        return squared>=lo*lo&&squared<=hi*hi;
    }
    internal static bool SideWithin(Local p,double slope,double bound)
    {
        // p=(X,Y,H)/(D*Q), slope=E(slope)/Q, bound=E(bound)/Q.
        // Squared comparison with (slope*h +/- bound) at scale D*Q².
        Check(double.IsFinite(slope)&&slope>0&&double.IsFinite(bound)&&bound>=0,"CONE_CORRESPONDENCE_BOUND");
        return WithinRadial(p.RadialSquared<<2148,E(slope)*p.H,(E(bound)*p.Denominator)<<1074);
    }

    internal static ChartAudit Inspect(byte[] trimManifest,byte[] captured,string hash,MeshSnapshot mesh,
        IReadOnlyList<string> ids,ParametricMeshProfile profile,string claimedContent)
    {
        Check(Hash(trimManifest)==TrimPin,"CONE_CORRESPONDENCE_MANIFEST");
        Check(Hash(captured)==hash,"CONE_CORRESPONDENCE_SOURCE");
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.FaceIndices.Count==mesh.TriangleCount&&mesh.FaceIndices.All(i=>i>=0&&i<ids.Count)&&
            StepMeshContentFingerprint.Compute(mesh)==claimedContent,"CONE_CORRESPONDENCE_CONTENT");
        // Caller first executes legacy independent parent audit against this
        // source/profile/content/identity mapping. That remains a separate gate.
        Check(profile.MaximumChordDeviationMillimetres>NominalCeiling,"CONE_CORRESPONDENCE_PROFILE");
        var frame=new Frame(hash switch{Z45 or Z5=>false,O45 or O5=>true,_=>throw new InvalidDataException("CONE_CORRESPONDENCE_SOURCE")});
        using var doc=JsonDocument.Parse(trimManifest);
        var r=doc.RootElement.GetProperty("sources").EnumerateArray().Single(x=>S(x,"sourceSha256")==hash);
        Check(r.GetProperty("sourceBytes").GetInt32()==captured.Length&&S(r,"root")=="#1000","CONE_CORRESPONDENCE_SOURCE");
        var faces=r.GetProperty("faces").EnumerateArray().Select(f=>S(f,"id")).ToHashSet(StringComparer.Ordinal);
        Check(ids.Count==5&&faces.SetEquals(ids),"CONE_CORRESPONDENCE_FACE_MAP");
        var rawEdges=r.GetProperty("edges").EnumerateArray().ToArray();
        var lower=rawEdges.Single(x=>S(x,"id")=="#27");var upper=rawEdges.Single(x=>S(x,"id")=="#40");
        double radius=lower.GetProperty("radius").GetDouble(),r1=upper.GetProperty("radius").GetDouble();
        Check(radius>0&&E(r1)==2*E(radius)&&S(lower,"kind")=="CIRCLE"&&S(upper,"kind")=="CIRCLE","CONE_CORRESPONDENCE_REFERENCE");
        foreach(var arc in new[]{lower,upper})
        {
            frame.Direction(Point(arc.GetProperty("direction")),2);
            frame.Direction(Point(arc.GetProperty("referenceDirection")),0);
        }
        int d=frame.D;BigInteger margin=d*E(NominalCeiling),bottom=d*Q,top=2*bottom;
        BigInteger lowR=d*E(radius),highR=d*E(r1);
        // Source corner positions directly in the independently pinned trim
        // reference. Nominal frame is NOT asserted equal to imported geometry.
        var corners=r.GetProperty("vertices").EnumerateArray().ToDictionary(x=>S(x,"id"),x=>Point(x.GetProperty("point")));
        var expected=new Dictionary<string,(BigInteger X,BigInteger Y,BigInteger H)>{
            ["#7"]=(0,0,bottom),["#8"]=(lowR,0,bottom),["#9"]=(0,lowR,bottom),
            ["#10"]=(0,0,top),["#11"]=(highR,0,top),["#12"]=(0,highR,top)};
        Check(corners.Count==6,"CONE_CORRESPONDENCE_REFERENCE");
        foreach(var c in expected)
        {
            var p=frame.Project(corners[c.Key]);var a=c.Value;
            Check(BigInteger.Abs(p.X-a.X)<=margin&&BigInteger.Abs(p.Y-a.Y)<=margin&&
                BigInteger.Abs(p.H-a.H)<=margin,"CONE_CORRESPONDENCE_SOURCE_CORNER");
        }

        // Exact world-coordinate identity only; associate vertices with the
        // source-local faces incident via actual mesh triangles. No producer
        // indices, fan center, angular sampling or presumed vertex ordering.
        var ownership=new Dictionary<MeshPoint,HashSet<string>>();
        for(int t=0;t<mesh.TriangleCount;t++)
        {
            string face=ids[mesh.FaceIndices[t]];
            for(int j=0;j<3;j++)
            {
                var p=mesh.Positions[mesh.TriangleIndices[3*t+j]];
                if(!ownership.TryGetValue(p,out var own)){own=new(StringComparer.Ordinal);ownership.Add(p,own);}
                own.Add(face);
            }
        }
        Check(ownership.Count==mesh.Positions.Distinct().Count(),"CONE_CORRESPONDENCE_VERTEX_USE");
        int sideVertices=0,rounded=0,sideOff=0,planeOff=0,ringOff=0,outside=0,ringVertices=0,lowCount=0,highCount=0;
        foreach(var pair in ownership)
        {
            Local p=frame.Project(pair.Key);var own=pair.Value;
            if(p.Rounded)rounded++;
            if(p.X<0||p.Y<0||p.H<bottom||p.H>top)outside++;
            Check(p.X>=-margin&&p.Y>=-margin&&p.H>=bottom-margin&&p.H<=top+margin,"CONE_CORRESPONDENCE_DOMAIN_BOUND");
            if(own.Contains("#805"))
            {
                sideVertices++;
                Check(SideWithin(p,radius,NominalCeiling),"CONE_CORRESPONDENCE_SIDE_BOUND");
                if(!SideWithin(p,radius,0))sideOff++;
                if(own.Contains("#801")||own.Contains("#802"))
                {
                    bool isLow=own.Contains("#801");
                    Check(!own.Contains("#801")||!own.Contains("#802"),"CONE_CORRESPONDENCE_RING_OWNER");
                    ringVertices++;if(isLow)lowCount++;else highCount++;
                    BigInteger target=isLow?lowR:highR;
                    Check(WithinRadial(p.RadialSquared,target,margin),"CONE_CORRESPONDENCE_RING_BOUND");
                    if(p.RadialSquared!=Sq(target))ringOff++;
                }
            }
            foreach(string face in own.Where(x=>x!="#805"))
            {
                BigInteger residual=face switch{"#801"=>p.H-bottom,"#802"=>p.H-top,"#803"=>p.Y,"#804"=>p.X,
                    _=>throw new InvalidDataException("CONE_CORRESPONDENCE_FACE_MAP")};
                Check(BigInteger.Abs(residual)<=margin,"CONE_CORRESPONDENCE_PLANE_BOUND");
                if(!residual.IsZero)planeOff++;
            }
        }
        Check(sideVertices>0&&lowCount>=2&&highCount>=2,"CONE_CORRESPONDENCE_INVENTORY");
        // A bounded nonzero residual is NOT exact local support. Even a zero
        // observed residual here would not establish actual STEP frame/trim
        // equivalence or continuous projected coverage.
        return new(VerificationOutcome.Inconclusive,"CONE_CORRESPONDENCE_PENDING",ownership.Count,sideVertices,
            rounded,sideOff,planeOff,ringOff,outside,ringVertices);
    }
}
