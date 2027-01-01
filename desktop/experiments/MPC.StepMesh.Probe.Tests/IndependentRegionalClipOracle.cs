using System;
using System.Numerics;

namespace MPC.StepMesh.Probe.Tests;

// Independent exact dyadic reference for a float row-vector 4x4 transform.
// Inputs are six floats (high/low) and matrix coefficients, no producer types.
// Float units 2^-149; products/dot sums use integer units of 2^-298.
internal static class IndependentRegionalClipOracle
{
    internal readonly record struct Clip(BigInteger X,BigInteger Y,BigInteger Z,BigInteger W)
    {
        internal Vector4 Rounded()=>new(Round(X),Round(Y),Round(Z),Round(W));
    }

    internal static Clip Evaluate(Vector3 high,Vector3 low,Matrix4x4 m)
    {
        BigInteger x=Units(high.X)+Units(low.X),y=Units(high.Y)+Units(low.Y),z=Units(high.Z)+Units(low.Z);
        BigInteger one=BigInteger.One<<149;
        BigInteger Dot(float a,float b,float c,float d)=>x*Units(a)+y*Units(b)+z*Units(c)+one*Units(d);
        return new(Dot(m.M11,m.M21,m.M31,m.M41),Dot(m.M12,m.M22,m.M32,m.M42),
            Dot(m.M13,m.M23,m.M33,m.M43),Dot(m.M14,m.M24,m.M34,m.M44));
    }

    private static BigInteger Units(float f)
    {
        uint b=unchecked((uint)BitConverter.SingleToInt32Bits(f));
        int e=(int)((b>>23)&255);
        if(e==255) throw new ArgumentException("CLIP_NONFINITE");
        uint mantissa=b&0x7fffff;
        BigInteger n=e==0?new BigInteger(mantissa):new BigInteger(mantissa|0x800000)<<(e-1);
        return (b&0x80000000)!=0?-n:n;
    }

    // Round exact integer times 2^-298 directly to IEEE binary32,
    // ties to even, including subnormal and carry into next exponent.
    internal static float Round(BigInteger exact)
    {
        if(exact.IsZero) return 0;
        uint sign=exact.Sign<0?0x80000000u:0u;
        BigInteger n=BigInteger.Abs(exact);
        int shift=Math.Max(149,checked((int)n.GetBitLength())-24);
        BigInteger sig=n>>shift;
        BigInteger rem=n-(sig<<shift),half=BigInteger.One<<(shift-1);
        if(rem>half||(rem==half&&!sig.IsEven)) sig++;
        if(sig.IsZero) return BitConverter.Int32BitsToSingle(unchecked((int)sign));
        if(sig==(BigInteger.One<<24)) { sig>>=1; shift++; }
        uint bits;
        if(shift==149&&sig<(BigInteger.One<<23)) bits=(uint)sig;
        else
        {
            int exponent=shift-148;
            bits=exponent>=255?0x7f800000u:((uint)exponent<<23)|((uint)sig&0x7fffffu);
        }
        return BitConverter.Int32BitsToSingle(unchecked((int)(sign|bits)));
    }
}
