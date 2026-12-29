using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

internal static partial class IndependentConicalDeviationOracle
{
    // Numerical validation of supplied UNIT vertex normals; not a machining
    // radius, facet angle default, or a relaxation of the caller's angle.
    private const double NormalLengthSquaredReserve=1e-10,NormalVectorReserve=1e-8;
    private const double NormalRadialFloor=1e-8;
    internal readonly record struct NormalResult(Outcome Status,int Cells,double MinFacetDot,
        double MaxVertexVectorError,double MaxVertexLengthSquaredError);

    // Normal-only certificate for the whole filled triangle. A successful
    // residual proof and trim/source proof are still separate requirements.
    internal static NormalResult CertifyNormals(MeshPoint a,MeshPoint b,MeshPoint c,
        MeshPoint suppliedA,MeshPoint suppliedB,MeshPoint suppliedC,MeshPoint apex,
        MeshPoint axis,double semiAngle,bool forward,double? explicitAngle,
        int maxDepth=HardDepthLimit,int maxCells=HardCellLimit)
    {
        if(!Bounded(a)||!Bounded(b)||!Bounded(c)||!Bounded(apex)||!Bounded(axis)||
            !Bounded(suppliedA)||!Bounded(suppliedB)||!Bounded(suppliedC)||
            !double.IsFinite(semiAngle)||semiAngle<=0||semiAngle>=Math.PI/2||
            (explicitAngle is double angle&&(!double.IsFinite(angle)||angle<=0||angle>=Math.PI/2))||
            maxDepth<0||maxDepth>HardDepthLimit||maxCells<1||maxCells>HardCellLimit||
            (axis.X==0&&axis.Y==0&&axis.Z==0))
            throw new ArgumentException("CONE_NORMAL_INVALID_GEOMETRY");
        int visited=0;
        double maxVector=0,maxLength=0;
        try
        {
            var n=V.From(axis).Unit();var o=V.From(apex);
            var (sin,cos)=Trig(semiAngle);
            if(sin.Lo<=0||cos.Lo<=0)return Unresolved();
            I sign=I.Exact(forward?1:-1);
            I? threshold=explicitAngle is double limit?Trig(limit).Cos:null;
            V x=V.From(a),y=V.From(b),z=V.From(c);
            var winding=(y-x).Cross(z-x);
            if(winding.Norm().Lo<=0)throw new ArgumentException("CONE_NORMAL_DEGENERATE");
            V facet=winding.Unit();
            P Project(V p)
            {
                V q=p-o;I h=q.Dot(n);
                if(h.Lo<=0)throw new ArgumentException("CONE_NORMAL_NAPPE");
                return new(q-n*h,h);
            }
            P[] initial={Project(x),Project(y),Project(z)};
            V[] supplied={V.From(suppliedA),V.From(suppliedB),V.From(suppliedC)};
            V Reference(P p)
            {
                if(p.Radial.Norm().Lo<=NormalRadialFloor)
                    throw new ArithmeticException("CONE_NORMAL_AXIS_AMBIGUITY");
                return(p.Radial.Unit()*cos-n*sin)*sign;
            }
            for(int k=0;k<3;k++)
            {
                var actual=supplied[k];
                I length=actual.X.Square()+actual.Y.Square()+actual.Z.Square()-I.Exact(1);
                I vector=(actual-Reference(initial[k])).Norm();
                maxVector=Math.Max(maxVector,vector.Hi);maxLength=Math.Max(maxLength,length.AbsMax);
                if(vector.Lo>NormalVectorReserve||length.Lo>NormalLengthSquaredReserve||length.Hi< -NormalLengthSquaredReserve)
                    return new(Outcome.Violation,visited,double.NaN,maxVector,maxLength);
                if(vector.Hi>NormalVectorReserve||length.AbsMax>NormalLengthSquaredReserve)return Unresolved();
            }

            I axial=facet.Dot(n)*sin;
            var stack=new Stack<Cell>();stack.Push(new(initial[0],initial[1],initial[2],0));
            double minimum=double.PositiveInfinity;
            bool depthExhausted=false;
            while(stack.Count>0)
            {
                if(visited>=maxCells)return Unresolved();
                Cell cell=stack.Pop();visited++;
                P[] points={cell.A,cell.B,cell.C};
                // A point witness can prove an angle or winding violation, but
                // no vertex-only pass can establish a continuous bound.
                foreach(var p in points)
                {
                    if(p.Radial.Norm().Lo<=NormalRadialFloor)continue;
                    I dot=facet.Dot(Reference(p));
                    if(dot.Hi<=0||(threshold is I t&&dot.Hi<t.Lo))
                        return new(Outcome.Violation,visited,dot.Hi,maxVector,maxLength);
                }

                // w varies affinely over a cell: f·w has exact vertex
                // extrema; ||w|| is bounded by convex-hull support below
                // and maximum vertex norm above. Interval division includes
                // both numerator signs. Thus the entire normal field (not
                // interpolated supplied normals) is enclosed.
                double low=RadialLower(points),high=points.Max(p=>p.Radial.Norm().Hi);
                if(low>NormalRadialFloor)
                {
                    // For the explicit-angle case, certify the coupled
                    // numerator/radius inequality before independent extrema.
                    if(threshold is I target&&CoupledNormalSupport(points,facet,cos,axial,sign,target.Hi))
                    {
                        minimum=Math.Min(minimum,target.Hi);continue;
                    }
                    I[] projected=points.Select(p=>facet.Dot(p.Radial)).ToArray();
                    I dot=(new I(projected.Min(p=>p.Lo),projected.Max(p=>p.Hi))/
                        new I(low,high)*cos-axial)*sign;
                    if(dot.Lo>0&&(threshold is null||dot.Lo>=threshold.Value.Hi))
                    {
                        minimum=Math.Min(minimum,dot.Lo);continue;
                    }
                }
                if(cell.Depth>=maxDepth){depthExhausted=true;continue;}
                var ab=P.Midpoint(cell.A,cell.B);var bc=P.Midpoint(cell.B,cell.C);
                var ca=P.Midpoint(cell.C,cell.A);int depth=cell.Depth+1;
                stack.Push(new(ab,bc,ca,depth));stack.Push(new(ca,bc,cell.C,depth));
                stack.Push(new(ab,cell.B,bc,depth));stack.Push(new(cell.A,ab,ca,depth));
            }
            return depthExhausted?Unresolved():new(Outcome.Certified,visited,minimum,maxVector,maxLength);
        }
        catch(ArithmeticException){return Unresolved();}
        NormalResult Unresolved()=>new(Outcome.Inconclusive,visited,double.NegativeInfinity,maxVector,maxLength);
    }

    // D = sign*(cos(alpha)*f·w/||w||-axial).
    // For positive target t and a proven nonzero radial hull, D>=t iff
    // G=sign*cos(alpha)*f·w-(t+sign*axial)*||w|| >= 0.
    // If K=t+sign*axial >= 0, G is concave: its vertex lower
    // bounds suffice over the entire cell. Otherwise retain subdivision.
    // target is the outward upper endpoint of the requested cosine.
    private static bool CoupledNormalSupport(P[] points,V facet,I cos,I axial,I sign,double target)
    {
        if(!(target>0)||!double.IsFinite(target))return false;
        try
        {
            I k=I.Exact(target)+sign*axial;
            if(k.Lo<0)return false;
            foreach(var p in points)
            {
                I g=sign*cos*facet.Dot(p.Radial)-k*p.Radial.Norm();
                if(g.Lo<0)return false;
            }
            return true;
        }
        catch(ArithmeticException){return false;}
    }
}
