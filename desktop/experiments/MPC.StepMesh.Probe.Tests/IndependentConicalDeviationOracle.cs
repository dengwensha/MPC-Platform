using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Independent positive-nappe supporting-surface proof. No producer, STEP,
// trim, admission or normal oracle. Only Certified authorizes a chord claim.
internal static partial class IndependentConicalDeviationOracle
{
    internal enum Outcome { Certified, Violation, Inconclusive }
    internal readonly record struct Result(Outcome Status,int Cells,double Lower,double Upper);
    private const double CoordinateLimit=1_000_000;
    private const int HardCellLimit=100_000,HardDepthLimit=18;

    // Closed outward-rounded binary64 intervals. Exact supplied doubles are
    // point intervals; every arithmetic endpoint is widened by one representable
    // value. No geometric tolerance is added to the caller's budget.
    private readonly record struct I(double Lo,double Hi)
    {
        internal static I Exact(double x)=>new(x,x);
        private static I Out(double lo,double hi)
        {
            if(!double.IsFinite(lo)||!double.IsFinite(hi)||lo>hi)
                throw new ArithmeticException("CONE_ORACLE_NUMERIC");
            return new(Math.BitDecrement(lo),Math.BitIncrement(hi));
        }
        public static I operator +(I a,I b)=>Out(a.Lo+b.Lo,a.Hi+b.Hi);
        public static I operator -(I a,I b)=>Out(a.Lo-b.Hi,a.Hi-b.Lo);
        public static I operator *(I a,I b)
        {
            double x=a.Lo*b.Lo,y=a.Lo*b.Hi,z=a.Hi*b.Lo,w=a.Hi*b.Hi;
            return Out(Math.Min(Math.Min(x,y),Math.Min(z,w)),Math.Max(Math.Max(x,y),Math.Max(z,w)));
        }
        public static I operator /(I a,I b)
        {
            if(b.Lo<=0&&b.Hi>=0)throw new ArithmeticException("CONE_ORACLE_ZERO");
            return a*Out(1/b.Hi,1/b.Lo);
        }
        internal I Square()
        {
            double lo=Lo<=0&&Hi>=0?0:Math.Min(Lo*Lo,Hi*Hi);
            double hi=Math.Max(Lo*Lo,Hi*Hi);
            var r=Out(lo,hi);return new(Math.Max(0,r.Lo),r.Hi);
        }
        internal I Root()
        {
            if(Hi<0)throw new ArithmeticException("CONE_ORACLE_ROOT");
            var r=Out(Math.Sqrt(Math.Max(0,Lo)),Math.Sqrt(Hi));
            return new(Math.Max(0,r.Lo),r.Hi);
        }
        internal double Mid=>Lo+(Hi-Lo)/2;
        internal double AbsMax=>Math.Max(Math.Abs(Lo),Math.Abs(Hi));
        internal static I Symmetric(double radius)=>Out(-radius,radius);
    }

    private readonly record struct V(I X,I Y,I Z)
    {
        internal static V From(MeshPoint p)=>new(I.Exact(p.X),I.Exact(p.Y),I.Exact(p.Z));
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,I b)=>new(a.X*b,a.Y*b,a.Z*b);
        internal I Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
        internal I Norm()=>(X.Square()+Y.Square()+Z.Square()).Root();
        internal V Cross(V b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
        internal V Unit()
        {
            I norm=Norm();
            if(norm.Lo<=0)throw new ArithmeticException("CONE_ORACLE_DIRECTION");
            return new(X/norm,Y/norm,Z/norm);
        }
        internal MeshPoint Mid=>new(X.Mid,Y.Mid,Z.Mid);
    }
    private readonly record struct P(V Radial,I Height)
    {
        internal static P Midpoint(P a,P b)=>new((a.Radial+b.Radial)*I.Exact(0.5),
            (a.Height+b.Height)*I.Exact(0.5));
    }
    private readonly record struct Cell(P A,P B,P C,int Depth);

    // sin/cos on the bounded positive semi-angle: 16 Taylor terms plus an
    // interval enclosing the first omitted term. Alternating terms decrease
    // after the first recurrence; the remainder magnitude is bounded by that
    // omitted term. No unqualified platform trigonometric error assumption.
    private static (I Sin,I Cos) Trig(double alpha)
    {
        var x=I.Exact(alpha);var minusSquare=I.Exact(0)-x.Square();
        I Series(bool sine)
        {
            I term=sine?x:I.Exact(1),sum=term;
            int offset=sine?1:0;
            for(int k=1;k<16;k++)
            {
                term=term*minusSquare/I.Exact((2*k+offset-1)*(2*k+offset));
                sum+=term;
            }
            term=term*minusSquare/I.Exact((32+offset-1)*(32+offset));
            return sum+I.Symmetric(term.AbsMax);
        }
        return(Series(true),Series(false));
    }
    private static bool Bounded(MeshPoint p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Z)&&
        Math.Abs(p.X)<=CoordinateLimit&&Math.Abs(p.Y)<=CoordinateLimit&&Math.Abs(p.Z)<=CoordinateLimit;

    internal static Result Certify(MeshPoint a,MeshPoint b,MeshPoint c,MeshPoint apex,MeshPoint axis,
        double semiAngle,double chord,int maxDepth=HardDepthLimit,int maxCells=HardCellLimit)
    {
        if(!Bounded(a)||!Bounded(b)||!Bounded(c)||!Bounded(apex)||!Bounded(axis)||
            !double.IsFinite(semiAngle)||semiAngle<=0||semiAngle>=Math.PI/2||
            !double.IsFinite(chord)||chord<=0||chord>CoordinateLimit||
            maxDepth<0||maxDepth>HardDepthLimit||maxCells<1||maxCells>HardCellLimit||
            (axis.X==0&&axis.Y==0&&axis.Z==0))
            throw new ArgumentException("CONE_ORACLE_INVALID_GEOMETRY");
        int visited=0;
        try
        {
            var n=V.From(axis).Unit();var o=V.From(apex);
            var (sin,cos)=Trig(semiAngle);
            if(sin.Lo<=0||cos.Lo<=0)return Unresolved();
            V x=V.From(a),y=V.From(b),z=V.From(c);
            if((y-x).Cross(z-x).Norm().Lo<=0)
                throw new ArgumentException("CONE_ORACLE_DEGENERATE");
            P Project(V p)
            {
                V q=p-o;I h=q.Dot(n);
                if(h.Lo<=0)throw new ArgumentException("CONE_ORACLE_NAPPE");
                return new(q-n*h,h);
            }
            var stack=new Stack<Cell>();stack.Push(new(Project(x),Project(y),Project(z),0));
            double lower=double.PositiveInfinity,upper=double.NegativeInfinity;
            bool depthExhausted=false;
            while(stack.Count>0)
            {
                if(visited>=maxCells)return Unresolved();
                Cell cell=stack.Pop();visited++;
                P[] points={cell.A,cell.B,cell.C};
                I[] residual=points.Select(p=>p.Radial.Norm()*cos-p.Height*sin).ToArray();
                foreach(I d in residual)
                    if(d.Lo>chord||d.Hi< -chord)return new(Outcome.Violation,visited,d.Lo,d.Hi);
                // Convex residual gives the maximum at a vertex. For the
                // minimum use the radial convex-hull lower bound and h maximum.
                double radialLower=RadialLower(points);
                double heightUpper=points.Max(p=>p.Height.Hi);
                double lo=(I.Exact(radialLower)*cos-I.Exact(heightUpper)*sin).Lo;
                double hi=residual.Max(d=>d.Hi);
                if(lo< -chord&&hi<=chord)lo=CoupledLower(points,sin,cos,lo,chord);
                if(lo>= -chord&&hi<=chord)
                {
                    lower=Math.Min(lower,lo);upper=Math.Max(upper,hi);continue;
                }
                if(cell.Depth>=maxDepth){depthExhausted=true;continue;}
                var ab=P.Midpoint(cell.A,cell.B);var bc=P.Midpoint(cell.B,cell.C);
                var ca=P.Midpoint(cell.C,cell.A);int depth=cell.Depth+1;
                stack.Push(new(ab,bc,ca,depth));stack.Push(new(ca,bc,cell.C,depth));
                stack.Push(new(ab,cell.B,bc,depth));stack.Push(new(cell.A,ab,ca,depth));
            }
            return depthExhausted?Unresolved():new(Outcome.Certified,visited,lower,upper);
        }
        catch(ArithmeticException){return Unresolved();}
        Result Unresolved()=>new(Outcome.Inconclusive,visited,double.NegativeInfinity,double.PositiveInfinity);
    }

    // For every fixed exact unit direction d, ||w|| >= w·d.
    // Hence cos(alpha)*(w·d)-sin(alpha)*h is an affine lower
    // support of the residual; its minimum is at a cell vertex.
    // Pair bisectors of nominal radial directions only select candidates.
    // Interval normalization and all-vertex evaluation certify the bound.
    // An unusable candidate leaves the original lower bound intact.
    private static double CoupledLower(P[] points,I sin,I cos,double lower,double chord)
    {
        var rays=new MeshPoint[3];
        var usable=new bool[3];
        for(int i=0;i<3;i++)
        {
            var v=points[i].Radial.Mid;
            double norm=Math.Sqrt(Dot(v,v));
            if(!(norm>0)||!double.IsFinite(norm))continue;
            rays[i]=new(v.X/norm,v.Y/norm,v.Z/norm);
            usable[i]=true;
        }
        for(int i=0;i<3;i++)
        {
            int j=(i+1)%3;
            if(!usable[i]||!usable[j])continue;
            var a=rays[i];var b=rays[j];
            var candidate=new MeshPoint(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
            try
            {
                var direction=V.From(candidate).Unit();
                double bound=points.Min(p=>(p.Radial.Dot(direction)*cos-p.Height*sin).Lo);
                lower=Math.Max(lower,bound);
                if(lower>= -chord)break;
            }
            catch(ArithmeticException){/* no certificate from this candidate */}
        }
        return lower;
    }

    // A closest point of the projected convex hull is either the origin
    // (zero minimum) or a segment/vertex minimizer. Nominal segment candidates
    // merely choose a supporting direction; the lower certificate uses
    // independently outward-rounded dot products against ALL three vertices.
    // Even a poor candidate can only reduce the bound, never falsely certify.
    private static double RadialLower(P[] p)
    {
        MeshPoint[] v=p.Select(x=>x.Radial.Mid).ToArray();
        var best=v[0];double best2=Dot(best,best);
        for(int i=0;i<3;i++)
        {
            var a=v[i];var b=v[(i+1)%3];var d=Sub(b,a);double dd=Dot(d,d);
            double t=dd>0?Math.Clamp(-Dot(a,d)/dd,0,1):0;
            var q=new MeshPoint(a.X+t*d.X,a.Y+t*d.Y,a.Z+t*d.Z);
            double q2=Dot(q,q);if(q2<best2){best=q;best2=q2;}
        }
        if(!(best2>1e-24))return 0;
        var direction=V.From(best).Unit();
        return Math.Max(0,p.Min(x=>x.Radial.Dot(direction).Lo));
    }
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
}
