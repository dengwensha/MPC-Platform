using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Face-level experiment only. The caller still owns source binding, solid
// validity, physical units and aggregation. Never publish a partial solid.
public sealed class CanonicalPlanarFaceMesh
{
    public Guid FaceId { get; }
    public MeshSnapshot Mesh { get; }

    internal CanonicalPlanarFaceMesh(Guid faceId, MeshSnapshot mesh)
    {
        FaceId = faceId;
        Mesh = mesh;
    }
}

public static class CanonicalPlanarFaceTessellator
{
    public static CanonicalPlanarFaceMesh Create(Face face, Guid revision, int faceIndex,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(face);
        cancellationToken.ThrowIfCancellationRequested();
        Require(revision != Guid.Empty && face.Id != Guid.Empty && faceIndex >= 0, "FACE3D_ID");
        Require(Enum.IsDefined(face.Orientation), "FACE3D_ORIENTATION");
        if (face.Surface is not Plane3D plane)
            throw new ArgumentException("FACE3D_SURFACE");
        Require(face.InnerLoopUses.Count <= BoundedContourTriangulator.MaxHoles, "FACE3D_HOLE_CAP");
        int count = face.OuterLoopUse.Loop.EdgeUses.Count;
        Require(count >= 3 && count <= BoundedContourTriangulator.MaxVertices, "FACE3D_VERTEX_CAP");
        foreach(var inner in face.InnerLoopUses)
        {
            int innerCount=inner.Loop.EdgeUses.Count;
            Require(innerCount>=3 && innerCount<=BoundedContourTriangulator.MaxVertices-count,"FACE3D_VERTEX_CAP");
            count+=innerCount;
        }

        var origin = Point(plane.Origin);
        Require(Bounded(origin), "FACE3D_COORDINATE");
        var surfaceNormal = Vector(plane.Normal);
        var normal = face.Orientation == FaceOrientation.Forward ? surfaceNormal : Scale(surfaceNormal,-1);
        // Stable right-handed local frame U x V == outward normal. Reuse
        // ORIGINAL 3D vertices on output; do not lift projected approximations.
        double x = Math.Abs(normal.X), y = Math.Abs(normal.Y), z = Math.Abs(normal.Z);
        MeshPoint axis = x <= y && x <= z ? new(1,0,0) : y <= z ? new(0,1,0) : new(0,0,1);
        var u = Cross(axis,normal);
        u = Scale(u,1/Length(u));
        var v = Cross(normal,u);
        MeshPoint[] Read(LoopUse loopUse)
        {
            var uses = loopUse.Loop.EdgeUses;
            var points = new MeshPoint[uses.Count];
            for (int i = 0; i < uses.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var edge = uses[i];
                if (edge.Edge.Curve is not Line3D line)
                    throw new ArgumentException("FACE3D_EDGE_CURVE");
                var a = Point(edge.StartVertex.Position);
                var b = Point(edge.EndVertex.Position);
                var lineOrigin = Point(line.Origin);
                var lineDirection = Vector(line.Direction);
                Require(Bounded(a) && Bounded(b) && Bounded(lineOrigin), "FACE3D_COORDINATE");
                Require(Length(Sub(b,a)) > PlanarFaceTessellator.DistanceTolerance, "FACE3D_DUPLICATE");
                Require(Math.Abs(Dot(Sub(a,origin),surfaceNormal)) <= PlanarFaceTessellator.DistanceTolerance &&
                    Math.Abs(Dot(Sub(b,origin),surfaceNormal)) <= PlanarFaceTessellator.DistanceTolerance, "FACE3D_COPLANAR");
                Require(Length(Cross(Sub(a,lineOrigin),lineDirection)) <= PlanarFaceTessellator.DistanceTolerance &&
                    Length(Cross(Sub(b,lineOrigin),lineDirection)) <= PlanarFaceTessellator.DistanceTolerance, "FACE3D_EDGE_GEOMETRY");
                points[i] = a;
            }
            if (loopUse.Direction == LoopUseDirection.Reversed) Array.Reverse(points);
            return points;
        }

        var outer = Read(face.OuterLoopUse);
        var holes = face.InnerLoopUses.Select(Read).ToArray();
        var positions = outer.Concat(holes.SelectMany(h=>h)).ToArray();
        for (int i=0; i<positions.Length; i++)
            for (int j=i+1; j<positions.Length; j++)
                Require(Length(Sub(positions[i],positions[j])) > PlanarFaceTessellator.DistanceTolerance, "FACE3D_DUPLICATE");
        var anchor = outer[0];
        ContourPoint[] Project(MeshPoint[] points) =>
            points.Select(p => new ContourPoint(Dot(Sub(p,anchor),u),Dot(Sub(p,anchor),v))).ToArray();
        var outer2 = Project(outer);
        var holes2 = holes.Select(Project).ToArray();
        double outerArea = Area2(outer2);
        var holeAreas = holes2.Select(Area2).ToArray();
        // Topology supplies direction: no silently reversing an inconsistent
        // loop. The numerical tessellator itself is winding-independent.
        Require(outerArea > PlanarFaceTessellator.TurnTolerance &&
            holeAreas.All(a=>a < -PlanarFaceTessellator.TurnTolerance), "FACE3D_WINDING");
        int[] indices = BoundedContourTriangulator.CreateWithHoles(outer2,holes2,cancellationToken);
        double actualArea = 0;
        for (int i=0; i<indices.Length; i+=3)
        {
            var a = positions[indices[i]];
            var cross = Cross(Sub(positions[indices[i+1]],a), Sub(positions[indices[i+2]],a));
            double signed = Dot(cross,normal);
            Require(signed > PlanarFaceTessellator.TurnTolerance, "FACE3D_TRIANGLE");
            actualArea += signed;
        }
        double expectedArea = outerArea + holeAreas.Sum();
        Require(expectedArea > PlanarFaceTessellator.TurnTolerance &&
            Math.Abs(actualArea-expectedArea) <= Math.Max(1e-8, expectedArea*1e-10), "FACE3D_COVERAGE");
        cancellationToken.ThrowIfCancellationRequested();
        return new CanonicalPlanarFaceMesh(face.Id, new MeshSnapshot(revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, positions, indices,
            Enumerable.Repeat(normal,positions.Length).ToArray(),
            Enumerable.Repeat(faceIndex,indices.Length/3).ToArray()));
    }

    private static double Area2(ContourPoint[] points)
    {
        double result = 0;
        for (int i=0; i<points.Length; i++)
        {
            var a = points[i]; var b = points[(i+1)%points.Length];
            result += a.X*b.Y-a.Y*b.X;
        }
        return result;
    }

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new ArgumentException(code);
    }
    private static MeshPoint Point(Point3D p) => new(p.X,p.Y,p.Z);
    private static MeshPoint Vector(Vector3D p) => new(p.X,p.Y,p.Z);
    private static bool Bounded(MeshPoint p) => Math.Abs(p.X) <= PlanarFaceTessellator.Limit &&
        Math.Abs(p.Y) <= PlanarFaceTessellator.Limit && Math.Abs(p.Z) <= PlanarFaceTessellator.Limit;
    private static MeshPoint Sub(MeshPoint a, MeshPoint b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint p, double k) => new(p.X*k,p.Y*k,p.Z*k);
    private static double Dot(MeshPoint a, MeshPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint p) => Math.Sqrt(Dot(p,p));
}
