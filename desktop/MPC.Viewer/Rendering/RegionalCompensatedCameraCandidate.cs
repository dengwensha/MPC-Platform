using System;
using MPC.Mesh.Contract;

namespace MPC.Viewer.Rendering;

// Exact (high + low) mathematical sum of two finite binary32 numbers.
// Do not prematurely add these in float; that would discard the low part.
internal readonly record struct RegionalFloatPair(float High,float Low);
internal readonly record struct RegionalCompensatedPoint(RegionalFloatPair X,RegionalFloatPair Y,RegionalFloatPair Z);

// CPU reference only. Prepare is per region/anchor, not per vertex; Compose
// models the compensated addition to qualify a future backend. Neither is
// wired into Viewer or the camera hot loop. No rotation, projection or depth.
internal sealed class RegionalCompensatedCameraCandidate
{
    internal RegionalCompensatedPoint Translation { get; }

    private RegionalCompensatedCameraCandidate(RegionalCompensatedPoint translation)
        => Translation=translation;

    internal static RegionalCompensatedCameraCandidate Prepare(MeshPoint origin,MeshPoint anchor)
        => new(new(TranslationComponent(origin.X,anchor.X),
            TranslationComponent(origin.Y,anchor.Y),TranslationComponent(origin.Z,anchor.Z)));

    internal RegionalCompensatedPoint Compose(RegionalLocalPosition p) => new(
        ComposeComponent(Translation.X,p.X),ComposeComponent(Translation.Y,p.Y),ComposeComponent(Translation.Z,p.Z));

    private static InvalidOperationException Unsupported()=>new("REGION_CAMERA_EXPANSION_UNREPRESENTABLE");

    private static RegionalFloatPair TranslationComponent(double origin,double anchor)
    {
        // Exact origin-anchor as a binary64 TwoSum expansion (when finite).
        // Do not silently lose the first subtraction's rounding residual.
        var (sum,tail)=Sum64(origin,-anchor);
        float high=(float)sum;
        if(!float.IsFinite(high)) throw Unsupported();
        // sum-high is exact (Sterbenz for nonzero rounded high; trivial for zero).
        var (residual,remainder)=Sum64(sum-(double)high,tail);
        float low=(float)residual;
        // Strict exact reference: no tolerance spending in camera composition.
        // Some representable cases may be conservatively rejected.
        if(remainder!=0 || !float.IsFinite(low) || (double)low!=residual)
            throw Unsupported();
        return Sum32(high,low);
    }

    private static RegionalFloatPair ComposeComponent(RegionalFloatPair translation,float local)
    {
        // Exact expansion of three input floats using error-free summations.
        // h+l+f equals high+low+local. Merge residuals without discarding bits.
        var s=Sum32(translation.High,local);
        var t=Sum32(s.Low,translation.Low);
        var h=Sum32(s.High,t.High);
        var u=Sum32(h.Low,t.Low);
        if(u.Low!=0) throw Unsupported();
        // Canonical round-to-nearest high plus exact residual. Equal exact
        // common positions yield the same pair (normalize signed zeros).
        return Sum32(h.High,u.High);
    }

    private static (double High,double Low) Sum64(double a,double b)
    {
        if(!double.IsFinite(a)||!double.IsFinite(b)) throw Unsupported();
        double s=a+b;
        double part=s-a;
        double e=(a-(s-part))+(b-part);
        if(!double.IsFinite(s)||!double.IsFinite(e)) throw Unsupported();
        return (s==0?0:s,e==0?0:e);
    }

    private static RegionalFloatPair Sum32(float a,float b)
    {
        if(!float.IsFinite(a)||!float.IsFinite(b)) throw Unsupported();
        float s=a+b;
        float part=s-a;
        float e=(a-(s-part))+(b-part);
        if(!float.IsFinite(s)||!float.IsFinite(e)) throw Unsupported();
        return new(s==0?0:s,e==0?0:e);
    }
}
