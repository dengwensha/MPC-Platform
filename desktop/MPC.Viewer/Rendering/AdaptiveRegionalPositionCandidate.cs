using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using MPC.Mesh.Contract;

namespace MPC.Viewer.Rendering;

// CPU-only proposal. Each local vertex maps to a source index, each local
// index triple maps to the same ordered source triangle. No GPU admission.
internal sealed class RegionalPositionBuffer
{
    internal IReadOnlyList<int> SourceIndices { get; }
    internal IReadOnlyList<RegionalLocalPosition> Positions { get; }
    internal IReadOnlyList<int> TriangleIndices { get; }

    internal RegionalPositionBuffer(int[] source,RegionalLocalPosition[] positions,int[] indices)
    {
        SourceIndices=Array.AsReadOnly(source);
        Positions=Array.AsReadOnly(positions);
        TriangleIndices=Array.AsReadOnly(indices);
    }
}

internal sealed class AdaptiveRegionalPositionCandidate
{
    private const int MaxDepth=17; // ceil(log2(existing 131072-triangle prototype cap))
    internal RegionalCoordinatePlan Plan { get; }
    internal IReadOnlyList<RegionalPositionBuffer> Buffers { get; }

    private AdaptiveRegionalPositionCandidate(RegionalCoordinatePlan plan,RegionalPositionBuffer[] buffers)
    {
        Plan=plan;
        Buffers=Array.AsReadOnly(buffers);
    }

    private sealed record Built(MeshPoint Origin,int[] Ordinals,RegionalPositionBuffer Buffer);

    internal static AdaptiveRegionalPositionCandidate Create(MeshSnapshot source)
    {
        ArgumentNullException.ThrowIfNull(source);
        // Same layout guard as the common partition contract, before allocation.
        if(source.Unit!=MeshLengthUnit.Millimetre || source.Frame!=MeshCoordinateFrame.RightHandedZUp ||
            source.Normals.Count!=source.Positions.Count || source.FaceIndices.Count!=source.TriangleCount)
            throw new ArgumentException("REGION_SOURCE_LAYOUT",nameof(source));

        var leaves=new List<Built>();
        Build(Enumerable.Range(0,source.TriangleCount).ToArray(),0);
        leaves.Sort((a,b)=>a.Ordinals[0].CompareTo(b.Ordinals[0]));
        var plan=new RegionalCoordinatePlan(source,leaves.Select(x=>new RegionalCoordinateRegion(x.Origin,x.Ordinals)).ToArray());
        var buffers=leaves.Select(x=>x.Buffer).ToArray();
        VerifySeams(plan,buffers);
        return new(plan,buffers);

        void Build(int[] ordinals,int depth)
        {
            // Canonical ascending ordinals; distinct source indices in first
            // occurrence order. The whole-region attempt includes unused points
            // as in S03A; later leaves only render referenced vertices.
            int[] vertices=depth==0
                ? Enumerable.Range(0,source.Positions.Count).ToArray()
                : ordinals.SelectMany(t=>new[]{source.TriangleIndices[3*t],
                    source.TriangleIndices[3*t+1],source.TriangleIndices[3*t+2]}).Distinct().ToArray();
            var lo=source.Positions[vertices[0]];
            var hi=lo;
            foreach(int i in vertices)
            {
                var p=source.Positions[i];
                lo=new(Math.Min(lo.X,p.X),Math.Min(lo.Y,p.Y),Math.Min(lo.Z,p.Z));
                hi=new(Math.Max(hi.X,p.X),Math.Max(hi.Y,p.Y),Math.Max(hi.Z,p.Z));
            }
            var anchor=source.Positions[source.TriangleIndices[3*ordinals[0]]];
            var midpoint=new MeshPoint(Mid(lo.X,hi.X),Mid(lo.Y,hi.Y),Mid(lo.Z,hi.Z));
            var aligned=new MeshPoint(Align(anchor.X,lo.X,hi.X),Align(anchor.Y,lo.Y,hi.Y),Align(anchor.Z,lo.Z,hi.Z));
            foreach(var origin in new[]{midpoint,aligned,anchor}.Distinct())
            {
                if(!TryBuild(source,ordinals,vertices,origin,out var buffer)) continue;
                leaves.Add(new(origin,ordinals,buffer!));
                return;
            }
            if(ordinals.Length==1 || depth>=MaxDepth)
                throw new InvalidOperationException("REGION_ADAPTIVE_UNREPRESENTABLE");

            // No clipping or new triangles. Split by median of bounding-box
            // centres along the widest axis (axis ties X,Y,Z; centroid ties ordinal).
            double x=hi.X*0.5-lo.X*0.5,y=hi.Y*0.5-lo.Y*0.5,z=hi.Z*0.5-lo.Z*0.5;
            int axis=x>=y && x>=z ? 0 : y>=z ? 1 : 2;
            var ordered=ordinals.OrderBy(t=>TriangleMiddle(source,t,axis)).ThenBy(t=>t).ToArray();
            int cut=ordered.Length/2;
            var left=ordered[..cut]; var right=ordered[cut..];
            Array.Sort(left); Array.Sort(right);
            Build(left,depth+1); Build(right,depth+1);
        }
    }

    private static double Mid(double a,double b)=>a*0.5+b*0.5;

    private static double Axis(MeshPoint p,int axis)=>axis==0?p.X:axis==1?p.Y:p.Z;

    private static double TriangleMiddle(MeshSnapshot s,int t,int axis)
    {
        double a=Axis(s.Positions[s.TriangleIndices[3*t]],axis);
        double b=Axis(s.Positions[s.TriangleIndices[3*t+1]],axis);
        double c=Axis(s.Positions[s.TriangleIndices[3*t+2]],axis);
        return Mid(Math.Min(a,Math.Min(b,c)),Math.Max(a,Math.Max(b,c)));
    }

    // Bounded heuristic, not an exhaustive origin search. Align the farthest
    // endpoint's fractional residual relative to an actual source anchor.
    private static double Align(double anchor,double lo,double hi)
    {
        double a=lo-anchor,b=hi-anchor;
        double delta=Math.Abs(a)>=Math.Abs(b)?a:b;
        float rounded=(float)delta;
        double origin=anchor+(delta-(double)rounded);
        return double.IsFinite(origin)?origin:anchor;
    }

    private static bool TryBuild(MeshSnapshot s,int[] ordinals,int[] vertices,MeshPoint origin,
        out RegionalPositionBuffer? result)
    {
        result=null;
        var locals=new RegionalLocalPosition[vertices.Length];
        var byIndex=new Dictionary<int,int>(vertices.Length);
        try
        {
            for(int i=0;i<vertices.Length;i++)
            {
                var p=s.Positions[vertices[i]];
                locals[i]=new(SingleRegionPositionCandidate.ConvertComponent(p.X,origin.X),
                    SingleRegionPositionCandidate.ConvertComponent(p.Y,origin.Y),
                    SingleRegionPositionCandidate.ConvertComponent(p.Z,origin.Z));
                byIndex.Add(vertices[i],i);
            }
        }
        catch(InvalidOperationException e) when(e.Message=="REGION_POSITION_PRECISION") { return false; }

        var indices=new int[checked(ordinals.Length*3)];
        for(int j=0;j<ordinals.Length;j++)
        {
            int at=3*ordinals[j];
            int a=s.TriangleIndices[at],b=s.TriangleIndices[at+1],c=s.TriangleIndices[at+2];
            int i=byIndex[a],k=byIndex[b],l=byIndex[c];
            if(!PreservesOrientation(s.Positions[a],s.Positions[b],s.Positions[c],locals[i],locals[k],locals[l]))
                return false;
            indices[3*j]=i; indices[3*j+1]=k; indices[3*j+2]=l;
        }
        result=new(vertices,locals,indices);
        return true;
    }

    private static Vector3 FloatVector(RegionalLocalPosition p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Point(RegionalLocalPosition p)=>new(p.X,p.Y,p.Z);

    // Conservative interval sign of source cross dot local cross. Float32
    // noncollapse is separately required, as in the current renderer adapter.
    private static bool PreservesOrientation(MeshPoint a,MeshPoint b,MeshPoint c,
        RegionalLocalPosition p,RegionalLocalPosition q,RegionalLocalPosition r)
    {
        var cross=Vector3.Cross(FloatVector(q)-FloatVector(p),FloatVector(r)-FloatVector(p));
        float length=cross.Length();
        if(!float.IsFinite(length)||length==0) return false;
        var u=Cross(Difference(b,a),Difference(c,a));
        var v=Cross(Difference(Point(q),Point(p)),Difference(Point(r),Point(p)));
        var dot=Add(Add(Mul(u.X,v.X),Mul(u.Y,v.Y)),Mul(u.Z,v.Z));
        return double.IsFinite(dot.Lo)&&double.IsFinite(dot.Hi)&&dot.Lo>0;
    }

    private readonly record struct Interval(double Lo,double Hi);
    private readonly record struct IntervalVector(Interval X,Interval Y,Interval Z);
    private static Interval Exact(double x)=>new(x,x);
    private static Interval Add(Interval a,Interval b)=>new(Math.BitDecrement(a.Lo+b.Lo),Math.BitIncrement(a.Hi+b.Hi));
    private static Interval Sub(Interval a,Interval b)=>new(Math.BitDecrement(a.Lo-b.Hi),Math.BitIncrement(a.Hi-b.Lo));
    private static Interval Mul(Interval a,Interval b)
    {
        double ac=a.Lo*b.Lo,ad=a.Lo*b.Hi,bc=a.Hi*b.Lo,bd=a.Hi*b.Hi;
        if(!double.IsFinite(ac)||!double.IsFinite(ad)||!double.IsFinite(bc)||!double.IsFinite(bd))
            return new(double.NaN,double.NaN);
        return new(Math.BitDecrement(Math.Min(Math.Min(ac,ad),Math.Min(bc,bd))),
            Math.BitIncrement(Math.Max(Math.Max(ac,ad),Math.Max(bc,bd))));
    }
    private static IntervalVector Difference(MeshPoint a,MeshPoint b)=>new(
        Sub(Exact(a.X),Exact(b.X)),Sub(Exact(a.Y),Exact(b.Y)),Sub(Exact(a.Z),Exact(b.Z)));
    private static IntervalVector Cross(IntervalVector a,IntervalVector b)=>new(
        Sub(Mul(a.Y,b.Z),Mul(a.Z,b.Y)),Sub(Mul(a.Z,b.X),Mul(a.X,b.Z)),Sub(Mul(a.X,b.Y),Mul(a.Y,b.X)));

    // Error-free binary64 TwoSum: equal rounded high AND exact residual
    // imply equality of the mathematical model-frame vertex, no welding.
    private readonly record struct ExactReconstruction(MeshPoint High,MeshPoint Low);
    private static (double High,double Low) Sum(double a,double b)
    {
        double hi=a+b,part=hi-a;
        double lo=(a-(hi-part))+(b-part);
        if(!double.IsFinite(hi)||!double.IsFinite(lo))
            throw new InvalidOperationException("REGION_ADAPTIVE_SEAM");
        return (hi,lo);
    }
    private static ExactReconstruction Reconstruct(MeshPoint o,RegionalLocalPosition p)
    {
        var x=Sum(o.X,p.X); var y=Sum(o.Y,p.Y); var z=Sum(o.Z,p.Z);
        return new(new(x.High,y.High,z.High),new(x.Low,y.Low,z.Low));
    }

    private static void VerifySeams(RegionalCoordinatePlan plan,RegionalPositionBuffer[] buffers)
    {
        // Exact coincidence includes different source indices for hard normals.
        // A failed independently chosen leaf seam rejects the whole proposal;
        // bounded v1 does not backtrack or claim exhaustive feasible partitioning.
        var seen=new Dictionary<MeshPoint,ExactReconstruction>();
        for(int j=0;j<buffers.Length;j++)
        {
            var b=buffers[j];
            var o=plan.Regions[j].Origin;
            for(int i=0;i<b.SourceIndices.Count;i++)
            {
                var source=plan.Source.Positions[b.SourceIndices[i]];
                var reconstructed=Reconstruct(o,b.Positions[i]);
                if(seen.TryGetValue(source,out var prior))
                {
                    if(prior!=reconstructed) throw new InvalidOperationException("REGION_ADAPTIVE_SEAM");
                }
                else seen.Add(source,reconstructed);
            }
        }
    }
}
