using System.Numerics;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using S=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using A=global::MPC.StepMesh.Probe.Tests.ActualConeChartNumericalAudit;

namespace MPC.StepMesh.Probe.Tests;

// Test-side only. Uniform affine chart perturbation on the existing mesh,
// pointwise support and source edge/corner correspondence at its vertices.
// No exact trim equivalence or continuous curved-boundary coverage is inferred.
internal static class IndependentSourceMeshCorrespondence
{
    internal static readonly BigInteger Bound=S.I.Decimal("0.0000000001").Lo;
    private static readonly BigInteger DyadicQ=BigInteger.One<<1074;
    private static void Check(bool pass,string code){if(!pass)throw new InvalidDataException(code);}
    internal static S.I Binary(double x)
    {
        Check(double.IsFinite(x)&&Math.Abs(x)<=1e6,"SOURCE_MESH_NUMERIC_SCOPE");
        return S.I.Ratio(IndependentPlanarTrimOracle.Exact(x),DyadicQ);
    }
    internal static S.V World(MeshPoint p)=>new(Binary(p.X),Binary(p.Y),Binary(p.Z));
    internal static S.I Square(S.I x)
    {
        var p=x*x;
        return x.Lo<=0&&x.Hi>=0?new(BigInteger.Zero,p.Hi):p;
    }
    internal static S.I Norm(S.V x)=>(Square(x.X)+Square(x.Y)+Square(x.Z)).Sqrt();
    internal static S.I Radius(S.V x)=>(Square(x.X)+Square(x.Y)).Sqrt();
    internal static S.V Chart(S.V p,S.Result s)
    {
        S.V d=p-s.Apex;
        return new(d.Dot(s.U),d.Dot(s.VAxis),d.Dot(s.Axis));
    }
    internal static S.V Nominal(S.V p,bool oblique)
    {
        S.V N(int x,int y,int z,int d)=>new(S.I.Ratio(x,d),S.I.Ratio(y,d),S.I.Ratio(z,d));
        if(!oblique)return p;
        S.V q=p-N(11,-7,19,1);
        return new(q.Dot(N(2,-1,2,3)),q.Dot(N(2,2,-1,3)),q.Dot(N(-1,2,2,3)));
    }
    internal static BigInteger ConeResidual(S.V chart,S.I slope)=>(Radius(chart)-chart.Z*slope).AbsMax;
    internal static BigInteger LineResidual(S.V p,S.V origin,S.V direction)=>Norm((p-origin).Cross(direction)).AbsMax;
    internal static BigInteger RingResidual(S.V p,S.V center,S.Result s,S.I radius)
    {
        S.V q=p-center;
        S.V local=new(q.Dot(s.U),q.Dot(s.VAxis),q.Dot(s.Axis));
        return BigInteger.Max((Radius(local)-radius).AbsMax,local.Z.AbsMax);
    }

    internal sealed record Result(int Vertices,int Triangles,int SideVertices,int BoundaryPairs,int Corners,
        BigInteger ChartBound,BigInteger ConeBound,BigInteger PlaneBound,BigInteger LineBound,BigInteger RingBound,BigInteger CornerBound);
    private static string Key(string a,string b)=>string.CompareOrdinal(a,b)<0?a+"/"+b:b+"/"+a;
    internal static Result Inspect(byte[] source,string sha,MeshSnapshot mesh,IReadOnlyList<string> ids,string content)
    {
        var s=S.Inspect(source,sha);
        bool oblique=sha==A.O45||sha==A.O5;
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.TriangleCount>0&&mesh.FaceIndices.Count==mesh.TriangleCount&&
            mesh.TriangleIndices.Count==3*mesh.TriangleCount&&
            StepMeshContentFingerprint.Compute(mesh)==content,"SOURCE_MESH_CONTENT");
        string[] expected=["#801","#802","#803","#804","#805"];
        Check(ids.Count==5&&expected.ToHashSet(StringComparer.Ordinal).SetEquals(ids)&&
            mesh.FaceIndices.All(i=>i>=0&&i<ids.Count)&&
            mesh.TriangleIndices.All(i=>i>=0&&i<mesh.Positions.Count),"SOURCE_MESH_FACE_MAP");
        var own=new Dictionary<MeshPoint,HashSet<string>>();
        for(int t=0;t<mesh.TriangleCount;t++)
        {
            string f=ids[mesh.FaceIndices[t]];
            for(int j=0;j<3;j++)
            {
                var p=mesh.Positions[mesh.TriangleIndices[3*t+j]];
                if(!own.TryGetValue(p,out var faces)){faces=new(StringComparer.Ordinal);own.Add(p,faces);}
                faces.Add(f);
            }
        }
        Check(own.Count==mesh.Positions.Distinct().Count(),"SOURCE_MESH_VERTEX_USE");
        var lines=s.Lines.ToDictionary(l=>Key(l.First,l.Second),StringComparer.Ordinal);
        const string lower="#801/#805",upper="#802/#805";
        var pairCounts=lines.Keys.Append(lower).Append(upper).ToDictionary(x=>x,_=>0,StringComparer.Ordinal);
        string[] cornerKeys=["#801/#803/#804","#801/#803/#805","#801/#804/#805",
            "#802/#803/#804","#802/#803/#805","#802/#804/#805"];
        var corners=new HashSet<string>(StringComparer.Ordinal);
        BigInteger chartMax=0,coneMax=0,planeMax=0,lineMax=0,ringMax=0,cornerMax=0;
        int side=0;
        void Track(ref BigInteger maximum,BigInteger error,string code)
        {
            Check(error<=Bound,code);maximum=BigInteger.Max(maximum,error);
        }
        foreach(var item in own)
        {
            var p=World(item.Key);var local=Chart(p,s);var f=item.Value.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
            // Both chart maps are affine in p. Each component of their
            // difference on every closed triangle is a convex combination
            // of the vertex differences. The maximum vertex enclosure
            // therefore suffices for the entire existing triangle union.
            Track(ref chartMax,(local-Nominal(p,oblique)).AbsMax,"SOURCE_MESH_CHART_BOUND");
            if(f.Contains("#805"))
            {
                side++;Check(local.Z.Lo>0,"SOURCE_MESH_HEIGHT");
                Track(ref coneMax,ConeResidual(local,s.Slope),"SOURCE_MESH_CONE_BOUND");
            }
            foreach(var plane in s.Planes.Where(x=>f.Contains(x.Face)))
                Track(ref planeMax,(p-plane.Origin).Dot(plane.Normal).AbsMax,"SOURCE_MESH_PLANE_BOUND");
            Check(f.Length>=1&&f.Length<=3,"SOURCE_MESH_OWNERSHIP");
            for(int i=0;i<f.Length;i++)for(int j=i+1;j<f.Length;j++)
            {
                string k=Key(f[i],f[j]);
                Check(pairCounts.ContainsKey(k),"SOURCE_MESH_PAIR");
                pairCounts[k]++;
                if(k==lower||k==upper)
                    Track(ref ringMax,RingResidual(p,k==lower?s.LowerCenter:s.UpperCenter,s,
                        k==lower?s.LowerRadius:s.UpperRadius),"SOURCE_MESH_RING_BOUND");
                else
                {
                    var line=lines[k];
                    Track(ref lineMax,LineResidual(p,line.Origin,line.Direction),"SOURCE_MESH_LINE_BOUND");
                }
            }
            if(f.Length==3)
            {
                string k=string.Join("/",f);int index=Array.IndexOf(cornerKeys,k);
                Check(index>=0&&corners.Add(k),"SOURCE_MESH_CORNER_IDENTITY");
                Track(ref cornerMax,(p-s.Corners[index]).AbsMax,"SOURCE_MESH_CORNER_BOUND");
            }
        }
        Check(pairCounts.Values.All(x=>x>=2)&&corners.Count==6&&side>0,"SOURCE_MESH_BOUNDARY_INVENTORY");
        return new(own.Count,mesh.TriangleCount,side,pairCounts.Count,corners.Count,
            chartMax,coneMax,planeMax,lineMax,ringMax,cornerMax);
    }
}
