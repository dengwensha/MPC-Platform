using MPC.Mesh.Contract;
using World=global::MPC.StepMesh.Probe.Tests.IndependentWorldTriangleCompatibility;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentWorldTriangleCompatibilityTests
{
    private static MeshPoint P(double x,double y,double z=0)=>new(x,y,z);
    private static MeshPoint[] A()=>new[]{P(0,0),P(4,0),P(0,4)};
    private static void Accept(int common,params MeshPoint[] b)
    {
        Assert.Equal(common,World.Pair(A(),b));
        Assert.Equal(common,World.Pair(b.Reverse().ToArray(),A().Reverse().ToArray()));
    }
    private static void Reject(params MeshPoint[] b)
    {
        Assert.Equal("WORLD_UNEXPECTED_INTERSECTION",Assert.Throws<InvalidDataException>(()=>World.Pair(A(),b)).Message);
        Assert.Equal("WORLD_UNEXPECTED_INTERSECTION",Assert.Throws<InvalidDataException>(()=>World.Pair(b,A())).Message);
    }

    [Fact]
    public void CoplanarDisjointTrianglesWithOverlappingBoxesAndSubnormalPlaneGap()
    {
        Accept(0,P(3,3),P(5,3),P(3,5));
        Accept(0,P(0,0,double.Epsilon),P(4,0,double.Epsilon),P(0,4,double.Epsilon));
    }
    [Fact]
    public void CoplanarSharedEdgeOppositeSides()=>Accept(2,P(0,0),P(4,0),P(0,-3));
    [Fact]
    public void CoplanarSharedVertexOnly()=>Accept(1,P(0,0),P(-2,0),P(0,-2));
    [Fact]
    public void CoplanarProperCrossingWithoutContainedVertices()
    {
        // Oppositely oriented interlocking triangles; no vertex containment.
        Reject(P(2,-1),P(5,3),P(-1,2));
    }
    [Fact]
    public void CoplanarContainedTriangle()=>Reject(P(1,1),P(2,1),P(1,2));
    [Fact]
    public void CoplanarUnweldedContactAndCollinearOverlap()
    {
        Reject(P(2,0),P(2,-1),P(3,-1));
        Reject(P(1,0),P(3,0),P(2,-1));
    }
    [Fact]
    public void CoplanarSharedEdgeSameSideAndDuplicate()
    {
        Reject(P(0,0),P(4,0),P(1,1));Reject(A());
    }
    [Fact]
    public void NoncoplanarSharedEdgeAndVertex()
    {
        Accept(2,P(0,0),P(4,0),P(0,0,3));
        Accept(1,P(0,0),P(-1,0,1),P(0,-1,1));
    }
    [Fact]
    public void NoncoplanarCrossingAndExtraContactBeyondSharedVertex()
    {
        Reject(P(1,1,-1),P(1,1,1),P(1,3));
        Reject(P(0,0),P(2,1,1),P(2,1,-1));
    }
    [Fact]
    public void NoncoplanarSectionsOnSameLineCanBeDisjointOrTouchUnexpectedly()
    {
        Accept(0,P(2,3,-1),P(2,3,1),P(2,4,0));
        Reject(P(2,2,-1),P(2,2,1),P(2,3,0));
    }
    [Fact]
    public void ExactDegenerateTriangleRejected()
    {
        Assert.Equal("WORLD_TRIANGLE_DEGENERATE",Assert.Throws<InvalidDataException>(()=>
            World.Pair(A(),new[]{P(0,0),P(1,1),P(2,2)})).Message);
    }
}
