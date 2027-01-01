using System;
using MPC.Mesh.Contract;

namespace MPC.Viewer.Rendering;

// Candidate only: camera and actual render bounds must already share one
// frame. Refuse uncertified intervals; no fallback or camera mutation here.
// Constant work (eight AABB corners), independent of mesh size.
internal static class CameraDepthRangeCandidate
{
    internal readonly record struct Range(double MinimumDepth,double MaximumDepth,float Near,float Far);
    private readonly record struct Interval(double Lo,double Hi);

    private static bool Finite(MeshPoint p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Z);
    private static bool Valid(Interval x)=>double.IsFinite(x.Lo)&&double.IsFinite(x.Hi)&&x.Lo<=x.Hi;
    private static Interval Enclose(double lo,double hi)=>new(Math.BitDecrement(lo),Math.BitIncrement(hi));
    private static Interval Difference(double a,double b)=>Enclose(a-b,a-b);
    private static Interval Add(Interval a,Interval b)=>Enclose(a.Lo+b.Lo,a.Hi+b.Hi);
    private static Interval Scale(Interval a,double s)=>s>=0?Enclose(a.Lo*s,a.Hi*s):Enclose(a.Hi*s,a.Lo*s);
    private static Interval Square(double x)=>Enclose(x*x,x*x);

    internal static bool TryCreate(MeshBounds bounds,MeshPoint eye,MeshPoint look,out Range range)
    {
        range=default;
        var min=bounds.Minimum;var max=bounds.Maximum;
        if(!Finite(min)||!Finite(max)||!Finite(eye)||!Finite(look)||
            min.X>max.X||min.Y>max.Y||min.Z>max.Z) return false;
        var squared=Add(Add(Square(look.X),Square(look.Y)),Square(look.Z));
        if(!Valid(squared)||squared.Lo<=0) return false;
        var norm=Enclose(Math.Sqrt(squared.Lo),Math.Sqrt(squared.Hi));
        if(!Valid(norm)||norm.Lo<=0) return false;
        double lo=double.PositiveInfinity,hi=double.NegativeInfinity;
        for(int i=0;i<8;i++)
        {
            double x=(i&1)==0?min.X:max.X,y=(i&2)==0?min.Y:max.Y,z=(i&4)==0?min.Z:max.Z;
            var dot=Add(Add(Scale(Difference(x,eye.X),look.X),
                Scale(Difference(y,eye.Y),look.Y)),Scale(Difference(z,eye.Z),look.Z));
            if(!Valid(dot)||dot.Lo<=0) return false;
            var depth=Enclose(dot.Lo/norm.Hi,dot.Hi/norm.Lo);
            if(!Valid(depth)||depth.Lo<=0) return false;
            lo=Math.Min(lo,depth.Lo);hi=Math.Max(hi,depth.Hi);
        }
        // Wide relative margins around the outward-enclosed depth extrema.
        // Check the actual float camera-plane values, not just double inputs.
        float near=(float)(lo/2),far=(float)(hi*2);
        if(!float.IsFinite(near)||!float.IsFinite(far)||!(0<near&&near<lo&&hi<far)) return false;
        range=new(lo,hi,near,far);
        return true;
    }
}
