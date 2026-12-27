using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MPC.StepMesh.Probe.Tests;

// Test-only exact-decimal source parameter enclosure. Not a mesh acceptance policy.
internal static class IndependentSourceConeEnclosure
{
    internal readonly record struct I(BigInteger Lo, BigInteger Hi)
    {
        internal static readonly BigInteger Q=BigInteger.One<<128;
        internal static I N(int n)=>new(n*Q,n*Q);
        private static BigInteger Floor(BigInteger a,BigInteger b)
        {
            if(b.Sign<0){a=-a;b=-b;}
            var q=BigInteger.DivRem(a,b,out var r);
            return r.Sign<0?q-1:q;
        }
        private static BigInteger Ceil(BigInteger a,BigInteger b)=>-Floor(-a,b);
        internal static I Ratio(BigInteger a,BigInteger b)=>new(Floor(a*Q,b),Ceil(a*Q,b));
        internal static I Decimal(string s)
        {
            var m=Regex.Match(s,@"\A([+-]?)([0-9]+)(?:\.([0-9]*))?(?:[Ee]([+-]?[0-9]+))?\z");
            if(!m.Success||s.Length>80)throw new InvalidDataException("SOURCE_DECIMAL");
            string f=m.Groups[3].Value;
            int e=0;
            if(m.Groups[4].Success&&!int.TryParse(m.Groups[4].Value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out e))
                throw new InvalidDataException("SOURCE_DECIMAL");
            if(e< -100||e>100)throw new InvalidDataException("SOURCE_DECIMAL");
            var n=BigInteger.Parse(m.Groups[2].Value+f,CultureInfo.InvariantCulture);
            if(m.Groups[1].Value=="-")n=-n;
            int p=e-f.Length;
            return p>=0?Ratio(n*BigInteger.Pow(10,p),1):Ratio(n,BigInteger.Pow(10,-p));
        }
        public static I operator +(I a,I b)=>new(a.Lo+b.Lo,a.Hi+b.Hi);
        public static I operator -(I a,I b)=>new(a.Lo-b.Hi,a.Hi-b.Lo);
        public static I operator *(I a,I b)
        {
            BigInteger[] p=[a.Lo*b.Lo,a.Lo*b.Hi,a.Hi*b.Lo,a.Hi*b.Hi];
            return new(Floor(p.Min(),Q),Ceil(p.Max(),Q));
        }
        public static I operator /(I a,I b)
        {
            if(b.Lo<=0&&b.Hi>=0)throw new InvalidDataException("SOURCE_ZERO_DIVISOR");
            BigInteger[] x=[a.Lo,a.Hi],y=[b.Lo,b.Hi];
            var pairs=from u in x from v in y select (u,v);
            return new(pairs.Min(p=>Floor(p.u*Q,p.v)),pairs.Max(p=>Ceil(p.u*Q,p.v)));
        }
        private static BigInteger Root(BigInteger n)
        {
            if(n<0)throw new InvalidDataException("SOURCE_NEGATIVE_ROOT");
            if(n.IsZero)return n;
            BigInteger a=n,b=(a+1)/2;
            while(b<a){a=b;b=(a+n/a)/2;}
            return a;
        }
        internal I Sqrt()
        {
            var l=Root(Lo*Q);var h=Root(Hi*Q);
            return new(l,h*h==Hi*Q?h:h+1);
        }
        internal BigInteger AbsMax=>BigInteger.Max(BigInteger.Abs(Lo),BigInteger.Abs(Hi));
        internal bool Within(I radius)=>AbsMax<=radius.Lo;
        internal bool Inside(I lower,I upper)=>Lo>=lower.Hi&&Hi<=upper.Lo;
    }

    // Alternating Taylor series for 0 < x < 1; the omitted term is a
    // rigorous remainder bound. All arithmetic (including the remainder)
    // is outward-rounded, and the denominator must exclude zero.
    internal static I Tan(I x)
    {
        if(x.Lo<=0||x.Hi>=I.Q)throw new InvalidDataException("SOURCE_ANGLE_SCOPE");
        var xx=x*x;
        I sin=x,cos=I.N(1),s=x,c=I.N(1);
        for(int n=1;n<=18;n++)
        {
            s=s*xx/I.N((2*n)*(2*n+1));
            c=c*xx/I.N((2*n-1)*(2*n));
            sin=n%2==0?sin+s:sin-s;
            cos=n%2==0?cos+c:cos-c;
        }
        var sr=(s*xx/I.N(38*39)).AbsMax;
        var cr=(c*xx/I.N(37*38)).AbsMax;
        return new I(sin.Lo-sr,sin.Hi+sr)/new I(cos.Lo-cr,cos.Hi+cr);
    }
    internal readonly record struct V(I X,I Y,I Z)
    {
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,I b)=>new(a.X*b,a.Y*b,a.Z*b);
        internal I Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
        internal V Cross(V b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
        internal V Unit()=>this*(I.N(1)/Dot(this).Sqrt());
        internal BigInteger AbsMax=>BigInteger.Max(X.AbsMax,BigInteger.Max(Y.AbsMax,Z.AbsMax));
    }
    internal sealed record PlaneSource(string Face,V Origin,V Normal);
    internal sealed record LineSource(string First,string Second,V Origin,V Direction,int EdgeId,int Start,int End);
    internal sealed record Result(I Slope,I LowerHeight,I UpperHeight,V Apex,V U,V VAxis,V Axis,
        BigInteger FrameError,BigInteger ApexError,BigInteger HeightError,BigInteger RingError,BigInteger CenterError,
        BigInteger SlopeError,V LowerCenter,V UpperCenter,I LowerRadius,I UpperRadius,
        PlaneSource[] Planes,LineSource[] Lines,V[] Corners);

    internal static Result Inspect(byte[] bytes,string sha)
    {
        bool oblique=sha==ActualConeChartNumericalAudit.O45||sha==ActualConeChartNumericalAudit.O5;
        bool small=sha==ActualConeChartNumericalAudit.Z5||sha==ActualConeChartNumericalAudit.O5;
        if((!oblique&&!small&&sha!=ActualConeChartNumericalAudit.Z45)||
            Convert.ToHexString(SHA256.HashData(bytes))!=sha)throw new InvalidDataException("SOURCE_HASH");
        string raw=Encoding.ASCII.GetString(bytes);
        string Entity(int id,string kind)
        {
            var matches=Regex.Matches(raw,@"(?m)^#"+id+@"="+kind+@"\('',([^\r\n]*)\);\r?$");
            if(matches.Count!=1)throw new InvalidDataException("SOURCE_ENTITY");
            return matches[0].Groups[1].Value;
        }
        V Vector(int id,string kind)
        {
            string t=Entity(id,kind);
            if(!t.StartsWith('(')||!t.EndsWith(')'))throw new InvalidDataException("SOURCE_VECTOR");
            var a=t[1..^1].Split(',').Select(I.Decimal).ToArray();
            if(a.Length!=3)throw new InvalidDataException("SOURCE_VECTOR");
            return new(a[0],a[1],a[2]);
        }
        if(Entity(19,"AXIS2_PLACEMENT_3D")!="#1,#13,#14"||Entity(20,"AXIS2_PLACEMENT_3D")!="#4,#13,#14")
            throw new InvalidDataException("SOURCE_PLACEMENT");
        var cone=Entity(60,"CONICAL_SURFACE").Split(',');
        var lower=Entity(21,"CIRCLE").Split(',');
        var upper=Entity(22,"CIRCLE").Split(',');
        if(cone.Length!=3||cone[0]!="#19"||lower.Length!=2||lower[0]!="#19"||upper.Length!=2||upper[0]!="#20")
            throw new InvalidDataException("SOURCE_BINDING");
        I r=I.Decimal(cone[1]),r0=I.Decimal(lower[1]),r1=I.Decimal(upper[1]),k=Tan(I.Decimal(cone[2]));
        if(r.Lo<=0||r0.Lo<=0||r1.Lo<=0||k.Lo<=0)throw new InvalidDataException("SOURCE_RADIUS");
        V p=Vector(1,"CARTESIAN_POINT"),top=Vector(4,"CARTESIAN_POINT");
        V n=Vector(13,"DIRECTION").Unit(),refU=Vector(14,"DIRECTION");
        V u=(refU-n*refU.Dot(n)).Unit(),v=n.Cross(u);
        I h0=r/k,delta=(top-p).Dot(n),h1=h0+delta;
        V apex=p-n*h0;
        V Nom(int x,int y,int z,int d)=>new(I.Ratio(x,d),I.Ratio(y,d),I.Ratio(z,d));
        V nu=oblique?Nom(2,-1,2,3):Nom(1,0,0,1);
        V nv=oblique?Nom(2,2,-1,3):Nom(0,1,0,1);
        V nn=oblique?Nom(-1,2,2,3):Nom(0,0,1,1);
        V na=oblique?Nom(11,-7,19,1):Nom(0,0,0,1);
        BigInteger Max(params BigInteger[] errors)=>errors.Max();
        var frame=Max((n-nn).AbsMax,(u-nu).AbsMax,(v-nv).AbsMax,(Vector(15,"DIRECTION").Unit()-v).AbsMax);
        var center=(top-p-n*delta).AbsMax;
        var rings=Max((r0-r).AbsMax,(r1-k*h1).AbsMax);
        var slope=(k-(small?I.Decimal("0.087488663525924007"):I.N(1))).AbsMax;
        // Exact-hash source topology, independently bound by the previously
        // audited trim manifest. Resolve raw support-plane and line records.
        PlaneSource Plane(string face,int surface,int placement,int point,int direction,int reference,int loop)
        {
            if(Entity(int.Parse(face[1..],CultureInfo.InvariantCulture),"ADVANCED_FACE")!=$"(#{loop}),#{surface},.T."||
                Entity(surface,"PLANE")!=$"#{placement}"||
                Entity(placement,"AXIS2_PLACEMENT_3D")!=$"#{point},#{direction},#{reference}")
                throw new InvalidDataException("SOURCE_PLANE_BINDING");
            return new(face,Vector(point,"CARTESIAN_POINT"),Vector(direction,"DIRECTION").Unit());
        }
        LineSource Line(string first,string second,int edge,int start,int end,int line,int point,int vector,int direction)
        {
            if(Entity(edge,"EDGE_CURVE")!=$"#{start},#{end},#{line},.T."||
                Entity(line,"LINE")!=$"#{point},#{vector}")
                throw new InvalidDataException("SOURCE_LINE_BINDING");
            var a=Entity(vector,"VECTOR").Split(',');
            if(a.Length!=2||a[0]!=$"#{direction}"||I.Decimal(a[1]).Lo<=0)
                throw new InvalidDataException("SOURCE_LINE_BINDING");
            return new(first,second,Vector(point,"CARTESIAN_POINT"),Vector(direction,"DIRECTION").Unit(),edge,start,end);
        }
        PlaneSource[] planes=[
            Plane("#801",54,53,1,16,14,65),Plane("#802",55,20,4,13,14,70),
            Plane("#803",57,56,1,18,14,76),Plane("#804",59,58,1,17,15,82)];
        LineSource[] lines=[
            Line("#801","#803",26,7,8,25,1,24,23),Line("#801","#804",31,9,7,30,3,29,28),
            Line("#803","#804",35,7,10,34,1,33,32),Line("#802","#803",39,10,11,38,4,37,36),
            Line("#802","#804",44,12,10,43,6,42,41),Line("#803","#805",48,8,11,47,2,46,45),
            Line("#804","#805",52,9,12,51,3,50,49)];
        if(Entity(27,"EDGE_CURVE")!="#8,#9,#21,.T."||Entity(40,"EDGE_CURVE")!="#11,#12,#22,.T."||
            Entity(805,"ADVANCED_FACE")!="(#88),#60,.T.")
            throw new InvalidDataException("SOURCE_RING_BINDING");
        V[] corners=Enumerable.Range(1,6).Select(i=>{
            if(Entity(i+6,"VERTEX_POINT")!=$"#{i}")throw new InvalidDataException("SOURCE_CORNER_BINDING");
            return Vector(i,"CARTESIAN_POINT");
        }).ToArray();
        return new(k,h0,h1,apex,u,v,n,frame,(apex-na).AbsMax,
            Max((h0-I.N(1)).AbsMax,(h1-I.N(2)).AbsMax),rings,center,slope,p,top,r0,r1,planes,lines,corners);
    }
}
