using System.Diagnostics;
using MPC.Geometry.Contracts;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Building;
using MPC.Topology.Primitives;
using MPC.PlanarFace.Probe;

var revision = Guid.Parse("448ec5d1-2f5b-472a-bc1d-c5751e67c494");
Point3D[] triangle = [new(0, 0, 0), new(4, 0, 0), new(0, 3, 0)];
Point3D[] quad = [new(0, 0, 0), new(4, 0, 0), new(4, 3, 0), new(0, 3, 0)];
var xy = new Plane3D(new(0, 0, 0), new(0, 0, 1));
var up = new MeshPoint(0, 0, 1);
var down = new MeshPoint(0, 0, -1);
var rectangleBounds = new MeshBounds(new(0, 0, 0), new(4, 3, 0));
int passed = 0;

Check("triangle", () => Verify(MakeFace(triangle, xy), up, 1, 6, rectangleBounds));
Check("quad", () => Verify(MakeFace(quad, xy), up, 2, 12, rectangleBounds));
Check("reversed edge uses", () => Verify(MakeFace(quad, xy, reverseEdges: true), up, 2, 12, rectangleBounds));
Check("mixed edge uses", () => Verify(MakeFace(quad, xy, mixedEdges: true), up, 2, 12, rectangleBounds));
Check("reverse loop and face", () => Verify(MakeFace(quad, xy, loopDirection: LoopUseDirection.Reversed,
    orientation: FaceOrientation.Reversed), down, 2, 12, rectangleBounds, quad.Reverse().ToArray()));
Check("reverse raw loop and loop use", () => Verify(MakeFace(quad.Reverse().ToArray(), xy,
    loopDirection: LoopUseDirection.Reversed, reverseEdges: true), up, 2, 12, rectangleBounds, quad));
Check("reverse raw loop and face", () => Verify(MakeFace(quad.Reverse().ToArray(), xy,
    orientation: FaceOrientation.Reversed), down, 2, 12, rectangleBounds));
Point3D[] oblique = [new(10, 20, 30), new(14, 20, 30), new(14, 23, 34), new(10, 23, 34)];
Check("translated oblique quad", () => Verify(MakeFace(oblique, new Plane3D(oblique[0], new(0, -0.8, 0.6))),
    new(0, -0.8, 0.6), 2, 20, new(new(10, 20, 30), new(14, 23, 34))));
Check("owned snapshot and provenance", () =>
{
    var face = MakeFace(quad, xy);
    var snapshot = PlanarFaceTessellator.Create(face, revision, 7);
    Require(snapshot.Revision == revision && snapshot.Unit == MeshLengthUnit.UnitlessSynthetic &&
        snapshot.Frame == MeshCoordinateFrame.RightHandedZUp && snapshot.FaceIndices.All(i => i == 7));
    Require(snapshot.Positions is not MeshPoint[] && snapshot.TriangleIndices is not int[]);
    try { ((IList<MeshPoint>)snapshot.Positions)[0] = new(99, 99, 99); }
    catch (NotSupportedException) { return; }
    throw new InvalidOperationException("mutable snapshot");
});

Reject("wrong face orientation", "PLANAR_CONVEX_OR_WINDING",
    () => MakeFace(quad, xy, orientation: FaceOrientation.Reversed));
Reject("wrong loop direction", "PLANAR_CONVEX_OR_WINDING",
    () => MakeFace(quad, xy, loopDirection: LoopUseDirection.Reversed));
Reject("invalid face orientation", "PLANAR_ORIENTATION",
    () => MakeFace(quad, xy, orientation: (FaceOrientation)99));
Reject("nonplane surface", "PLANAR_SURFACE", () => MakeFace(quad, new UnsupportedSurface()));
Reject("hole", "PLANAR_HOLES", () => new FaceBuilder(xy).SetOuterLoop(MakeLoop(quad))
    .AddInnerLoop(MakeLoop([new(1, 1, 0), new(2, 1, 0), new(1, 2, 0)])).Build());
Reject("curved edge", "PLANAR_EDGE_CURVE", () => MakeFace(quad, xy,
    firstCurve: new Circle3D(new(2, 0, 0), new(0, 0, 1), 2)));
Reject("line misses endpoints", "PLANAR_EDGE_GEOMETRY", () => MakeFace(quad, xy,
    firstCurve: new Line3D(new(0, 1, 0), new(1, 0, 0))));
Reject("nonplanar", "PLANAR_COPLANAR", () => MakeFace([quad[0], quad[1], new(4, 3, 1), quad[3]], xy));
Reject("concave", "PLANAR_CONVEX_OR_WINDING", () => MakeFace([quad[0], quad[1], new(1, 1, 0), quad[3]], xy));
Reject("bow tie", "PLANAR_CONVEX_OR_WINDING", () => MakeFace([quad[0], quad[2], quad[1], quad[3]], xy));
Reject("collinear", "PLANAR_CONVEX_OR_WINDING", () => MakeFace([quad[0], new(2, 0, 0), quad[1], quad[3]], xy));
Reject("duplicate", "PLANAR_DUPLICATE", () => MakeFace([quad[0], quad[0], quad[2], quad[3]], xy));
Reject("near degenerate", "PLANAR_DUPLICATE", () => MakeFace([quad[0], new(1e-9, 0, 0), quad[2], quad[3]], xy));
Reject("two edges", "PLANAR_EDGE_COUNT", () => MakeFace([quad[0], quad[1]], xy));
Reject("five edges", "PLANAR_EDGE_COUNT", () => MakeFace([quad[0], quad[1], quad[2], new(2, 4, 0), quad[3]], xy));
Reject("out of envelope", "PLANAR_COORDINATE", () => MakeFace([new(2e6, 0, 0), quad[1], quad[3]], xy));
Reject("nonfinite coordinate", "PLANAR_COORDINATE", () => MakeFace([new(double.NaN, 0, 0), quad[1], quad[3]], xy));
Check("invalid identity", () => Expect("PLANAR_ID", () => PlanarFaceTessellator.Create(MakeFace(quad, xy), Guid.Empty, 7)));
Check("invalid face ordinal", () => Expect("PLANAR_ID", () => PlanarFaceTessellator.Create(MakeFace(quad, xy), revision, -1)));

var repeated = MakeFace(quad, xy);
var sw = Stopwatch.StartNew();
for (int i = 0; i < 1000; i++)
    Require(PlanarFaceTessellator.Create(repeated, revision, 7).TriangleCount == 2);
sw.Stop();
Console.WriteLine($"PLANAR_FACE_OBSERVATION repetitions=1000 elapsed_ms={sw.Elapsed.TotalMilliseconds:F3}");
Console.WriteLine($"MPC_PLANAR_FACE_PASS {passed}/28");
Require(passed == 28);
SolidProbeCases.Run();

void Check(string name, Action test)
{
    test();
    passed++;
    Console.WriteLine($"PASS {name}");
}
void Reject(string name, string code, Func<Face> make) =>
    Check(name, () => Expect(code, () => PlanarFaceTessellator.Create(make(), revision, 7)));

static void Expect(string code, Func<MeshSnapshot> create)
{
    try { _ = create(); }
    catch (ArgumentException ex) when (ex.Message == code) { return; }
    throw new InvalidOperationException($"Expected {code}");
}

void Verify(Face face, MeshPoint expectedNormal, int triangleCount, double expectedArea,
    MeshBounds bounds, Point3D[]? expectedOrder = null)
{
    var mesh = PlanarFaceTessellator.Create(face, revision, 7);
    Require(mesh.TriangleCount == triangleCount && mesh.Positions.Count == triangleCount + 2 &&
        mesh.TriangleIndices.Count == 3 * triangleCount && mesh.Bounds == bounds);
    Require(mesh.FaceIndices.SequenceEqual(Enumerable.Repeat(7, triangleCount)));
    Require(mesh.Normals.Count == mesh.Positions.Count && mesh.Normals.All(n => n == expectedNormal));
    if (expectedOrder is not null)
        Require(mesh.Positions.SequenceEqual(expectedOrder.Select(p => new MeshPoint(p.X, p.Y, p.Z))));
    double area = 0;
    for (int i = 0; i < mesh.TriangleIndices.Count; i += 3)
    {
        var a = mesh.Positions[mesh.TriangleIndices[i]];
        var b = mesh.Positions[mesh.TriangleIndices[i + 1]];
        var c = mesh.Positions[mesh.TriangleIndices[i + 2]];
        double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
        double vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
        Require(x * expectedNormal.X + y * expectedNormal.Y + z * expectedNormal.Z > 0);
        area += Math.Sqrt(x * x + y * y + z * z) / 2;
    }
    Require(Math.Abs(area - expectedArea) < 1e-9);
}

static Face MakeFace(Point3D[] points, ISurface3D surface,
    bool reverseEdges = false, bool mixedEdges = false,
    LoopUseDirection loopDirection = LoopUseDirection.Forward,
    FaceOrientation orientation = FaceOrientation.Forward, ICurve3D? firstCurve = null) =>
    new FaceBuilder(surface).SetOuterLoop(MakeLoop(points, reverseEdges, mixedEdges, firstCurve), loopDirection)
        .SetOrientation(orientation).Build();

static Loop MakeLoop(Point3D[] points, bool reverseEdges = false, bool mixedEdges = false, ICurve3D? firstCurve = null)
{
    var vertices = points.Select(p => new Vertex(p)).ToArray();
    var uses = new List<EdgeUse>();
    for (int i = 0; i < vertices.Length; i++)
    {
        var a = vertices[i];
        var b = vertices[(i + 1) % vertices.Length];
        var p = a.Position;
        var q = b.Position;
        double x = q.X - p.X, y = q.Y - p.Y, z = q.Z - p.Z;
        double length = Math.Sqrt(x * x + y * y + z * z);
        // For invalid-coordinate fixtures use a valid placeholder line so the
        // producer, not the Line3D constructor, rejects the face.
        var direction = double.IsFinite(length) && length > 0
            ? new Vector3D(x / length, y / length, z / length) : new(1, 0, 0);
        var origin = double.IsFinite(length) && length > 0
            ? new Point3D(p.X + 1.5 * direction.X, p.Y + 1.5 * direction.Y, p.Z + 1.5 * direction.Z) : new(0, 0, 0);
        var curve = i == 0 && firstCurve is not null ? firstCurve : new Line3D(origin, direction);
        bool reverse = reverseEdges || (mixedEdges && i % 2 == 0);
        uses.Add(reverse ? new EdgeUse(new Edge(b, a, curve), EdgeUseDirection.Reversed)
            : new EdgeUse(new Edge(a, b, curve)));
    }
    return new Loop(uses);
}
static void Require(bool condition)
{
    if (!condition) throw new InvalidOperationException("PLANAR_FACE_ASSERTION");
}

sealed class UnsupportedSurface : ISurface3D { }
