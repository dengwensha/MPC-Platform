using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Building;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

internal static class SolidProbeCases
{
    private static readonly Guid Revision = Guid.Parse("fa249096-413e-42ed-8960-17bcabbb389f");
    private static readonly int[][] BoxFaces =
        [[0,3,2,1], [4,5,6,7], [0,1,5,4], [1,2,6,5], [2,3,7,6], [3,0,4,7]];

    internal static void Run()
    {
        int passed = 0;
        var box = Build(BoxPoints(), BoxFaces);
        var tetra = Build([new(0,0,0), new(2,0,0), new(0,3,0), new(0,0,4)],
            [[0,2,1], [0,1,3], [0,3,2], [1,2,3]]);
        Check("box", () => Verify(box, 24, 12, 52, 24, new(new(0,0,0), new(4,3,2))));
        Check("tetrahedron", () => Verify(tetra, 12, 4, 13 + Math.Sqrt(244) / 2, 4,
            new(new(0,0,0), new(2,3,4))));
        Check("translated box", () => Verify(Build(BoxPoints(10), BoxFaces), 24, 12, 52, 24,
            new(new(10,10,10), new(14,13,12))));
        Check("reversed canonical loop use", () => Verify(Build(BoxPoints(), BoxFaces, reverseLoop: true),
            24, 12, 52, 24, new(new(0,0,0), new(4,3,2))));
        Check("snapshot provenance", () =>
        {
            var result = PlanarSolidTessellator.Create(box, Revision);
            Require(result.CanonicalFaceIds.SequenceEqual(box.OuterShell.Faces.Select(face => face.Id)));
            Require(result.Mesh.Revision == Revision && result.Mesh.Unit == MeshLengthUnit.UnitlessSynthetic);
            Require(result.Mesh.Frame == MeshCoordinateFrame.RightHandedZUp);
            Require(result.Mesh.FaceIndices.SequenceEqual(Enumerable.Range(0, 6).SelectMany(i => new[] { i, i })));
            try { ((IList<Guid>)result.CanonicalFaceIds)[0] = Guid.Empty; }
            catch (NotSupportedException) { return; }
            throw new InvalidOperationException("mutable face identity map");
        });
        Reject("open shell", "SOLID_OPEN_SHELL", new Solid(new Shell(box.OuterShell.Faces.Take(5))));
        Reject("duplicate face", "SOLID_DUPLICATE_FACE", new Solid(new Shell(box.OuterShell.Faces.Append(box.OuterShell.Faces[0]))));
        Reject("inner shell", "SOLID_INNER_SHELL", new Solid(box.OuterShell, [tetra.OuterShell]));
        Reject("disconnected shells", "SOLID_DISCONNECTED", new Solid(new Shell(
            box.OuterShell.Faces.Concat(Build(BoxPoints(10), BoxFaces).OuterShell.Faces))));
        Reject("inward shell", "SOLID_OUTWARD", Build(BoxPoints(), BoxFaces.Select(f => f.Reverse().ToArray()).ToArray()));
        Reject("face orientation conflict", "PLANAR_CONVEX_OR_WINDING", Build(BoxPoints(), BoxFaces, flipFirst: true));
        Reject("nonconvex dent", "SOLID_NONCONVEX", Build([..BoxPoints(), new(2,1.5,1.5)],
            [BoxFaces[0], BoxFaces[2], BoxFaces[3], BoxFaces[4], BoxFaces[5],
             [4,5,8], [5,6,8], [6,7,8], [7,4,8]]));
        Reject("face count", "SOLID_FACE_COUNT", new Solid(new Shell([box.OuterShell.Faces[0]])));
        Check("invalid revision", () => Expect("SOLID_REVISION", () => PlanarSolidTessellator.Create(box, Guid.Empty)));

        Console.WriteLine($"MPC_PLANAR_SOLID_PASS {passed}/14");
        Require(passed == 14);

        void Check(string name, Action action)
        {
            action();
            passed++;
            Console.WriteLine($"PASS solid {name}");
        }
        void Reject(string name, string code, Solid solid) =>
            Check(name, () => Expect(code, () => PlanarSolidTessellator.Create(solid, Revision)));
    }

    private static Point3D[] BoxPoints(double d = 0) =>
        [new(d,d,d), new(d+4,d,d), new(d+4,d+3,d), new(d,d+3,d),
         new(d,d,d+2), new(d+4,d,d+2), new(d+4,d+3,d+2), new(d,d+3,d+2)];

    // All adjacent faces share actual Vertex and Edge objects; never infer
    // topology from coordinate coincidence.
    private static Solid Build(Point3D[] points, int[][] faces, bool reverseLoop = false, bool flipFirst = false)
    {
        var vertices = points.Select(p => new Vertex(p)).ToArray();
        var edges = new Dictionary<(int, int), Edge>();
        var result = new List<Face>();
        foreach (int[] face in faces)
        {
            MeshPoint n = Cross(Subtract(ToMesh(points[face[1]]), ToMesh(points[face[0]])),
                Subtract(ToMesh(points[face[2]]), ToMesh(points[face[0]])));
            double len = Length(n);
            var normal = new Vector3D(n.X/len, n.Y/len, n.Z/len);
            int[] ordered = reverseLoop ? face.Reverse().ToArray() : face;
            var uses = new List<EdgeUse>();
            for (int i = 0; i < ordered.Length; i++)
            {
                int a = ordered[i], b = ordered[(i + 1) % ordered.Length];
                var key = (Math.Min(a,b), Math.Max(a,b));
                if (!edges.TryGetValue(key, out var edge))
                {
                    var d = Subtract(ToMesh(points[key.Item2]), ToMesh(points[key.Item1]));
                    double l = Length(d);
                    edge = new Edge(vertices[key.Item1], vertices[key.Item2],
                        new Line3D(points[key.Item1], new(d.X/l,d.Y/l,d.Z/l)));
                    edges.Add(key, edge);
                }
                uses.Add(new EdgeUse(edge, a == key.Item1 ? EdgeUseDirection.Forward : EdgeUseDirection.Reversed));
            }
            var built = new FaceBuilder(new Plane3D(points[face[0]], normal))
                .SetOuterLoop(new Loop(uses), reverseLoop ? LoopUseDirection.Reversed : LoopUseDirection.Forward)
                .SetOrientation(flipFirst && result.Count == 0 ? FaceOrientation.Reversed : FaceOrientation.Forward)
                .Build();
            result.Add(built);
        }
        return new Solid(new Shell(result));
    }

    private static void Verify(Solid solid, int positions, int triangles, double area, double volume, MeshBounds bounds)
    {
        var mesh = PlanarSolidTessellator.Create(solid, Revision).Mesh;
        Require(mesh.Positions.Count == positions && mesh.TriangleCount == triangles && mesh.Bounds == bounds);
        Require(mesh.FaceIndices.Count == triangles && mesh.Normals.Count == positions);
        double totalArea = 0, signedVolume = 0;
        var anchor = mesh.Positions[0];
        for (int i = 0; i < mesh.TriangleIndices.Count; i += 3)
        {
            int ai = mesh.TriangleIndices[i], bi = mesh.TriangleIndices[i+1], ci = mesh.TriangleIndices[i+2];
            var a = mesh.Positions[ai]; var b = mesh.Positions[bi]; var c = mesh.Positions[ci];
            var cross = Cross(Subtract(b,a), Subtract(c,a));
            Require(Dot(cross, mesh.Normals[ai]) > 0);
            Require(mesh.Normals[ai] == mesh.Normals[bi] && mesh.Normals[ai] == mesh.Normals[ci]);
            int faceIndex = mesh.FaceIndices[i/3];
            var plane = (Plane3D)solid.OuterShell.Faces[faceIndex].Surface;
            Require(new MeshPoint(plane.Normal.X,plane.Normal.Y,plane.Normal.Z) == mesh.Normals[ai]);
            totalArea += Length(cross)/2;
            signedVolume += Dot(Subtract(a,anchor), Cross(Subtract(b,anchor),Subtract(c,anchor)))/6;
        }
        Require(Math.Abs(totalArea-area) < 1e-9 && Math.Abs(signedVolume-volume) < 1e-9);
        Console.WriteLine($"SOLID_MESH_OBSERVATION faces={solid.OuterShell.Count} positions={positions} triangles={triangles} area={totalArea:F6} volume={signedVolume:F6}");
    }

    private static void Expect(string code, Func<SolidMeshResult> create)
    {
        try { _ = create(); }
        catch (ArgumentException e) when (e.Message == code) { return; }
        throw new InvalidOperationException($"Expected {code}");
    }
    private static MeshPoint ToMesh(Point3D p) => new(p.X,p.Y,p.Z);
    private static MeshPoint Subtract(MeshPoint a, MeshPoint b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a, MeshPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static double Length(MeshPoint a) => Math.Sqrt(Dot(a,a));
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("PLANAR_SOLID_ASSERTION");
    }
}
