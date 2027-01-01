using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;

namespace MPC.StepMesh.Probe.Tests;

public sealed class RegionalCoordinateContractTests
{
    private static MeshSnapshot Source(MeshLengthUnit unit = MeshLengthUnit.Millimetre,
        bool normals = true, bool faces = true)
    {
        MeshPoint[] points = [new(0,0,0), new(1,0,0), new(1,1,0), new(0,1,0)];
        MeshPoint[] ns = normals ? [new(0,0,1), new(0,0,1), new(0,0,1), new(0,0,1)] : [];
        int[] ids = faces ? [4,7] : [];
        return new MeshSnapshot(Guid.NewGuid(), unit, MeshCoordinateFrame.RightHandedZUp,
            points, [0,1,2,0,2,3], ns, ids);
    }

    [Fact]
    public void SingleRegionIsACompleteSourceBoundPlan()
    {
        var source = Source();
        var plan = new RegionalCoordinatePlan(source, [new(new(0.5,0.5,0), [0,1])]);
        Assert.Same(source, plan.Source);
        Assert.Equal(new[] {0,1}, plan.Regions[0].TriangleOrdinals.ToArray());
        Assert.Equal(new[] {4,7}, plan.Source.FaceIndices.ToArray());
    }

    [Fact]
    public void MultipleRegionsPreserveSourceTriangleAndFaceOrdinals()
    {
        var source = Source();
        var plan = new RegionalCoordinatePlan(source, [new(new(0,0,0), [0]), new(new(1,1,0), [1])]);
        Assert.Same(source, plan.Source);
        Assert.Equal(2, plan.Regions.Count);
        Assert.Equal(4, source.FaceIndices[plan.Regions[0].TriangleOrdinals[0]]);
        Assert.Equal(7, source.FaceIndices[plan.Regions[1].TriangleOrdinals[0]]);
        Assert.Equal(source.TriangleIndices[0], source.TriangleIndices[3]);
        Assert.Equal(source.TriangleIndices[2], source.TriangleIndices[4]);
    }

    [Fact]
    public void OwnedCollectionsDoNotChangeWithCallerArrays()
    {
        int[] ordinals = [0,1];
        var region = new RegionalCoordinateRegion(new(0,0,0), ordinals);
        RegionalCoordinateRegion[] regions = [region];
        var plan = new RegionalCoordinatePlan(Source(), regions);
        ordinals[0] = 1;
        regions[0] = new(new(9,9,9), [0,1]);
        Assert.Same(region, plan.Regions[0]);
        Assert.Equal(new[] {0,1}, region.TriangleOrdinals.ToArray());
        Assert.Throws<NotSupportedException>(() => ((IList<int>)region.TriangleOrdinals)[0] = 1);
        Assert.Throws<NotSupportedException>(() => ((IList<RegionalCoordinateRegion>)plan.Regions)[0] = regions[0]);
    }

    [Fact]
    public void InvalidOriginsAndEmptyRegionsFailClosed()
    {
        foreach (double bad in new[] {double.NaN,double.PositiveInfinity,double.NegativeInfinity})
        {
            Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(new(bad,0,0), [0]));
            Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(new(0,bad,0), [0]));
            Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(new(0,0,bad), [0]));
        }
        Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(default, []));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(default, new int[MeshSnapshot.DensePrototypeMaxTriangles+1]));
    }

    [Fact]
    public void UnsupportedSourceLayoutsFailClosed()
    {
        var region = new RegionalCoordinateRegion(default, [0,1]);
        Assert.Throws<ArgumentNullException>(() => new RegionalCoordinatePlan(null!, [region]));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(Source(MeshLengthUnit.Metre), [region]));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(Source(normals:false), [region]));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(Source(faces:false), [region]));
    }

    [Fact]
    public void MissingDuplicateAndOutOfRangeAssignmentsFailClosed()
    {
        var source = Source();
        Assert.StartsWith("REGION_TRIANGLE_COVERAGE", Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(source, [new(default,[0])])).Message);
        Assert.StartsWith("REGION_TRIANGLE_DUPLICATE", Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(source, [new(default,[0,1]),new(default,[1])])).Message);
        Assert.StartsWith("REGION_TRIANGLE_RANGE", Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(source, [new(default,[0,2])])).Message);
    }

    [Fact]
    public void CanonicalOrderAndNonnegativeOrdinalsAreRequired()
    {
        Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(default, [-1]));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(default, [1,0]));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinateRegion(default, [0,0]));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(Source(), [new(default,[1]),new(default,[0])]));
    }

    [Fact]
    public void EmptyNullAndExcessRegionListsFailClosed()
    {
        var source = Source();
        var a = new RegionalCoordinateRegion(default,[0]);
        Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(source, []));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(source, [null!,a]));
        Assert.Throws<ArgumentException>(() => new RegionalCoordinatePlan(source, [a,a,a]));
    }
}
