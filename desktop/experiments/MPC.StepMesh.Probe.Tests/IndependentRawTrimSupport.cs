using System.Numerics;
using S=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using M=global::MPC.StepMesh.Probe.Tests.IndependentSourceMeshCorrespondence;
using F=global::MPC.StepMesh.Probe.Tests.IndependentFiniteEdgeDomain;

namespace MPC.StepMesh.Probe.Tests;

// Source-only reconciliation. A small certified support mismatch is not
// exact B-Rep closure and cannot authorize a production healing tolerance.
internal static class IndependentRawTrimSupport
{
    internal static readonly BigInteger DirectionBound=S.I.Decimal("0.000000000001").Lo;
    internal sealed record PlaneBound(BigInteger Distance,BigInteger Direction);
    internal sealed record LineBound(BigInteger Distance,BigInteger RawCorner,BigInteger Direction);
    internal sealed record ArcBound(BigInteger Distance,BigInteger RawCorner,BigInteger Phase);
    internal sealed record Result(int Planes,int Lines,int Arcs,BigInteger PlaneDistance,BigInteger PlaneDirection,
        BigInteger LineDistance,BigInteger LineCorner,BigInteger LineDirection,BigInteger ArcDistance,BigInteger ArcCorner,
        BigInteger ArcPhase,BigInteger RadiusGapLower,BigInteger RadiusGapUpper);
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    private static BigInteger Max(BigInteger a,BigInteger b)=>BigInteger.Max(a,b);
    private static S.V V(S.I x,S.I y,S.I z)=>new(x,y,z);
    internal static BigInteger AbsLower(S.I x)=>x.Lo>0?x.Lo:x.Hi<0?-x.Hi:BigInteger.Zero;

    // All points of the bounded ideal cap/seam are in the convex hull of
    // these extremes. Signed distance to the raw plane is affine. For the
    // cap, use an enclosing rectangle (not a polygon approximation).
    internal static PlaneBound Plane(IReadOnlyList<S.V> extremes,S.V origin,S.V normal,S.V idealNormal)
    {
        Check(extremes.Count>=3&&normal.Dot(idealNormal).Lo>0,"RAW_PLANE_ORIENTATION");
        BigInteger direction=M.Norm(normal-idealNormal).Hi;
        BigInteger distance=extremes.Max(p=>(p-origin).Dot(normal).AbsMax);
        Check(direction<=DirectionBound,"RAW_PLANE_DIRECTION");
        Check(distance<=M.Bound,"RAW_PLANE_DISTANCE");
        // Orthogonal projection onto the raw plane has positive Jacobian
        // on the ideal plane because their exact normal dot is positive.
        return new(distance,direction);
    }
    internal static LineBound Line(S.V rawA,S.V rawB,S.V idealA,S.V idealB,S.V origin,S.V direction)
    {
        S.I a=(rawA-origin).Dot(direction),b=(rawB-origin).Dot(direction);
        Check(b.Lo>a.Hi,"RAW_LINE_DIRECTION");
        S.V d=idealB-idealA;
        var norm=M.Norm(d);Check(norm.Lo>0,"RAW_LINE_SPAN");
        S.V idealDir=d*(S.I.N(1)/norm);
        Check(direction.Dot(idealDir).Lo>0,"RAW_LINE_DIRECTION");
        var dirError=M.Norm(direction-idealDir).Hi;
        Check(dirError<=DirectionBound,"RAW_LINE_DIRECTION");
        S.V pa=origin+direction*a,pb=origin+direction*b;
        BigInteger raw=Max(M.Norm(rawA-pa).Hi,M.Norm(rawB-pb).Hi);
        BigInteger distance=Max(M.Norm(idealA-pa).Hi,M.Norm(idealB-pb).Hi);
        Check(raw<=M.Bound&&distance<=M.Bound,"RAW_LINE_DISTANCE");
        // Corresponding affine interpolation covers both finite intervals
        // exactly once; endpoint max bounds the full paired segments.
        return new(distance,raw,dirError);
    }
    internal static ArcBound Arc(S.V rawA,S.V rawB,S.V center,S.I radius,S.V idealCenter,S.I idealRadius)
    {
        Check(radius.Lo>0&&idealRadius.Lo>0,"RAW_ARC_RADIUS");
        S.V a=rawA-center,b=rawB-center;
        var wa=F.ArcParameter(a.X,a.Y);var wb=F.ArcParameter(b.X,b.Y);
        Check(wb.Lo>wa.Hi,"RAW_ARC_DIRECTION");
        S.I scale=S.I.N(2)*radius;
        BigInteger phase=Max(F.LengthError(wa,scale),F.LengthError(wb-S.I.N(1),scale));
        BigInteger raw=Max(a.Z.AbsMax+(M.Radius(a)-radius).AbsMax,b.Z.AbsMax+(M.Radius(b)-radius).AbsMax);
        BigInteger distance=M.Norm(center-idealCenter).Hi+(radius-idealRadius).AbsMax+phase;
        Check(raw<=M.Bound&&distance<=M.Bound,"RAW_ARC_DISTANCE");
        // Interpolate the endpoint ray parameters w through the complete
        // positive-sum angular chart. |theta'(w)|<=2, so the phase bound
        // holds for the entire raw finite projected arc, not only corners.
        return new(distance,raw,phase);
    }

    internal static Result Inspect(byte[] captured,string sha)
    {
        var s=S.Inspect(captured,sha);
        var z=S.I.N(0);var one=S.I.N(1);var minus=S.I.N(-1);
        var h0=s.LowerHeight;var h1=s.UpperHeight;var r0=s.Slope*h0;var r1=s.Slope*h1;
        Check(h0.Lo>0&&h1.Lo>h0.Hi&&r0.Lo>0&&r1.Lo>r0.Hi,"RAW_REFERENCE_DOMAIN");
        S.V[] ideal=[V(z,z,h0),V(r0,z,h0),V(z,r0,h0),V(z,z,h1),V(r1,z,h1),V(z,r1,h1)];
        S.V Local(S.V p)=>M.Chart(p,s);
        S.V Direction(S.V p)=>V(p.Dot(s.U),p.Dot(s.VAxis),p.Dot(s.Axis));
        S.V[] raw=s.Corners.Select(Local).ToArray();
        Check(raw.Length==6&&s.Planes.Length==4&&s.Lines.Length==7,"RAW_REFERENCE_INVENTORY");
        BigInteger planeDistance=0,planeDir=0,lineDistance=0,lineCorner=0,lineDir=0;
        foreach(var p in s.Planes)
        {
            (S.V[] Extreme,S.V Normal) q=p.Face switch
            {
                "#801"=>(new[]{ideal[0],ideal[1],ideal[2],V(r0,r0,h0)},V(z,z,minus)),
                "#802"=>(new[]{ideal[3],ideal[4],ideal[5],V(r1,r1,h1)},V(z,z,one)),
                "#803"=>(new[]{ideal[0],ideal[1],ideal[3],ideal[4]},V(z,minus,z)),
                "#804"=>(new[]{ideal[0],ideal[2],ideal[3],ideal[5]},V(minus,z,z)),
                _=>throw new InvalidDataException("RAW_PLANE_SCOPE")
            };
            var e=Plane(q.Extreme,Local(p.Origin),Direction(p.Normal),q.Normal);
            planeDistance=Max(planeDistance,e.Distance);planeDir=Max(planeDir,e.Direction);
        }
        Check(s.Lines.Select(l=>l.EdgeId).ToHashSet().SetEquals(new[]{26,31,35,39,44,48,52}),"RAW_LINE_INVENTORY");
        foreach(var l in s.Lines)
        {
            int a=l.Start-7,b=l.End-7;
            Check(a>=0&&a<6&&b>=0&&b<6&&a!=b,"RAW_LINE_CORNER");
            var e=Line(raw[a],raw[b],ideal[a],ideal[b],Local(l.Origin),Direction(l.Direction));
            lineDistance=Max(lineDistance,e.Distance);lineCorner=Max(lineCorner,e.RawCorner);lineDir=Max(lineDir,e.Direction);
        }
        var low=Arc(raw[1],raw[2],Local(s.LowerCenter),s.LowerRadius,ideal[0],r0);
        var high=Arc(raw[4],raw[5],Local(s.UpperCenter),s.UpperRadius,ideal[3],r1);
        // Both raw circle and cone section have the same perpendicular
        // plane direction. The upper circle is in the plane h=h1. If
        // radii differ, even allowing a lateral center offset the two
        // circles cannot coincide on any open portion of the trim arc.
        // This is an exact-real nonidentity witness, NOT a tolerance test.
        var gap=s.UpperRadius-r1;
        return new(4,7,2,planeDistance,planeDir,lineDistance,lineCorner,lineDir,
            Max(low.Distance,high.Distance),Max(low.RawCorner,high.RawCorner),Max(low.Phase,high.Phase),
            AbsLower(gap),gap.AbsMax);
    }
}
