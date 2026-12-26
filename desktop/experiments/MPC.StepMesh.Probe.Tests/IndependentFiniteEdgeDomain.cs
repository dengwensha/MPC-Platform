using System.Globalization;
using System.Numerics;
using MPC.Mesh.Contract;
using S=global::MPC.StepMesh.Probe.Tests.IndependentSourceConeEnclosure;
using M=global::MPC.StepMesh.Probe.Tests.IndependentSourceMeshCorrespondence;
using T=global::MPC.StepMesh.Probe.Tests.IndependentSourceBoundaryTopology;

namespace MPC.StepMesh.Probe.Tests;

// Test-only projected finite domain certificate. No point is snapped.
// Actual raw STEP endpoints are not assumed to lie exactly on their support.
internal static class IndependentFiniteEdgeDomain
{
    internal sealed record TraceResult(BigInteger EndpointError,BigInteger MinStep);
    internal sealed record Result(int Lines,int Arcs,int Segments,BigInteger LineEndpointError,BigInteger ArcEndpointError,
        BigInteger SourceArcEndpointError,BigInteger MinLineStep,BigInteger MinArcStep);
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}

    // Positive scale converts parameter error into a length upper bound.
    // For line projection scale=1. For arc w=y/(x+y), theta(w)=atan2(w,1-w).
    // |dtheta/dw|=1/((1-w)^2+w^2)<=2, hence scale=2*source radius.
    internal static BigInteger LengthError(S.I diff,S.I scale)
    {
        Check(scale.Lo>0,"FINITE_EDGE_SCALE");
        return (new S.I(BigInteger.Zero,diff.AbsMax)*scale).Hi;
    }

    internal static TraceResult Trace(S.I sourceStart,S.I sourceEnd,IReadOnlyList<S.I> samples,S.I scale)
    {
        Check(sourceEnd.Lo>sourceStart.Hi&&samples.Count>=2,"FINITE_EDGE_SOURCE_SPAN");
        BigInteger? step=null;
        for(int i=1;i<samples.Count;i++)
        {
            // Disjoint enclosures are required; mere approximate monotonicity
            // or a zero/negative lower bound cannot certify forward traversal.
            BigInteger lower=samples[i].Lo-samples[i-1].Hi;
            Check(lower>0,"FINITE_EDGE_ORDER");
            step=step.HasValue?BigInteger.Min(step.Value,lower):lower;
        }
        BigInteger error=BigInteger.Max(LengthError(samples[0]-sourceStart,scale),
            LengthError(samples[^1]-sourceEnd,scale));
        Check(error<=M.Bound,"FINITE_EDGE_ENDPOINT_BOUND");
        // Every continuous segment's projected parameter lies between its
        // endpoint parameters: affine for lines, fractional-linear for arcs
        // with positive denominator. Adjacent pieces meet at shared vertices.
        // Thus the projected parameter interval is fully traversed once, and
        // its endpoint/Hausdorff interval error is bounded above by error.
        return new(error,step!.Value);
    }

    internal static S.I LineParameter(S.V p,S.V origin,S.V direction)=>(p-origin).Dot(direction);

    internal static S.I ArcParameter(S.I x,S.I y)
    {
        S.I denom=x+y;
        Check(denom.Lo>0,"FINITE_EDGE_ARC_CHART");
        return y/denom;
    }
    internal static S.I ArcParameter(S.V p,S.V center,S.V u,S.V v)
    {
        S.V q=p-center;
        return ArcParameter(q.Dot(u),q.Dot(v));
    }

    internal static Result Inspect(byte[] manifest,byte[] captured,string sha,MeshSnapshot mesh,IReadOnlyList<string> ids,string content)
    {
        // The returned ordered chains come directly from exact welded
        // topology, with direction and source endpoints certified by manifest.
        var topology=T.InspectWithChains(manifest,captured,sha,mesh,ids,content);
        var source=S.Inspect(captured,sha);
        // Also bind source support residual and physical corner positions.
        // This is a separate existing diagnostic gate, not trim acceptance.
        M.Inspect(captured,sha,mesh,ids,content);
        S.V Corner(string id)
        {
            Check(id.StartsWith('#')&&int.TryParse(id[1..],NumberStyles.None,CultureInfo.InvariantCulture,out _),"FINITE_EDGE_CORNER");
            int ordinal=int.Parse(id[1..],CultureInfo.InvariantCulture)-7;
            Check(ordinal>=0&&ordinal<source.Corners.Length,"FINITE_EDGE_CORNER");
            return source.Corners[ordinal];
        }
        bool Matches(S.LineSource l,T.Chain c)=>
            (l.First==c.FirstFace&&l.Second==c.SecondFace)||(l.First==c.SecondFace&&l.Second==c.FirstFace);
        int lineCount=0,arcCount=0,segments=0;
        BigInteger lineError=0,arcError=0,sourceArcError=0;
        BigInteger? lineStep=null,arcStep=null;
        foreach(var chain in topology.Chains)
        {
            S.V start=Corner(chain.Start),end=Corner(chain.End);
            var points=chain.Points.Select(M.World).ToArray();
            segments+=points.Length-1;
            if(chain.EdgeId=="#27"||chain.EdgeId=="#40")
            {
                bool lower=chain.EdgeId=="#27";
                S.V center=lower?source.LowerCenter:source.UpperCenter;
                S.I radius=lower?source.LowerRadius:source.UpperRadius;
                S.I scale=S.I.N(2)*radius;
                S.I P(S.V p)=>ArcParameter(p,center,source.U,source.VAxis);
                S.I a=P(start),b=P(end);
                // Raw source corners define the finite projected angular
                // domain. Confirm the reviewed near-quarter branch without
                // replacing the raw endpoint rays by ideal rays.
                BigInteger phase=BigInteger.Max(LengthError(a-S.I.N(0),scale),LengthError(b-S.I.N(1),scale));
                Check(phase<=M.Bound,"FINITE_EDGE_SOURCE_ARC_BRANCH");
                sourceArcError=BigInteger.Max(sourceArcError,phase);
                var trace=Trace(a,b,points.Select(P).ToArray(),scale);
                arcError=BigInteger.Max(arcError,trace.EndpointError);
                arcStep=arcStep.HasValue?BigInteger.Min(arcStep.Value,trace.MinStep):trace.MinStep;
                arcCount++;
            }
            else
            {
                var lines=source.Lines.Where(l=>Matches(l,chain)).ToArray();
                Check(lines.Length==1,"FINITE_EDGE_LINE_BINDING");
                var line=lines[0];
                S.I P(S.V p)=>LineParameter(p,line.Origin,line.Direction);
                var trace=Trace(P(start),P(end),points.Select(P).ToArray(),S.I.N(1));
                lineError=BigInteger.Max(lineError,trace.EndpointError);
                lineStep=lineStep.HasValue?BigInteger.Min(lineStep.Value,trace.MinStep):trace.MinStep;
                lineCount++;
            }
        }
        Check(lineCount==7&&arcCount==2&&segments==topology.Certificate.BoundarySegments&&lineStep.HasValue&&arcStep.HasValue,"FINITE_EDGE_INVENTORY");
        return new(lineCount,arcCount,segments,lineError,arcError,sourceArcError,lineStep!.Value,arcStep!.Value);
    }
}
