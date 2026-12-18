using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

internal sealed record SolidMeshResult(MeshSnapshot Mesh, IReadOnlyList<Guid> CanonicalFaceIds);

// Bounded synthetic convex outer shell only; not a general B-Rep verifier.
internal static class PlanarSolidTessellator
{
    internal const int MaxFaces = 64;

    internal static SolidMeshResult Create(Solid solid, Guid revision)
    {
        ArgumentNullException.ThrowIfNull(solid);
        Require(revision != Guid.Empty, "SOLID_REVISION");
        Require(solid.InnerShells.Count == 0, "SOLID_INNER_SHELL");
        var shell = solid.OuterShell;
        Require(shell.Count is >= 4 and <= MaxFaces, "SOLID_FACE_COUNT");
        Require(shell.Faces.Select(f => f.Id).Distinct().Count() == shell.Count, "SOLID_DUPLICATE_FACE");
        Require(shell.IsClosed, "SOLID_OPEN_SHELL");

        var positions = new List<MeshPoint>();
        var indices = new List<int>();
        var normals = new List<MeshPoint>();
        var associations = new List<int>();
        var vertices = new HashSet<Vertex>(ReferenceEqualityComparer.Instance);
        var incidence = new Dictionary<Edge, List<(int Face, int Sign)>>(ReferenceEqualityComparer.Instance);
        var faceIds = new Guid[shell.Count];

        // Validate each face before aggregating. Failure publishes no snapshot.
        for (int i = 0; i < shell.Count; i++)
        {
            Face face = shell.Faces[i];
            MeshSnapshot part = PlanarFaceTessellator.Create(face, revision, i);
            foreach (EdgeUse use in face.OuterLoop.EdgeUses)
            {
                vertices.Add(use.StartVertex);
                vertices.Add(use.EndVertex);
                int sign = use.Direction == EdgeUseDirection.Forward ? 1 : -1;
                if (face.OuterLoopUse.Direction == LoopUseDirection.Reversed) sign = -sign;
                if (!incidence.TryGetValue(use.Edge, out var entries))
                    incidence.Add(use.Edge, entries = []);
                entries.Add((i, sign));
            }
            int offset = positions.Count;
            positions.AddRange(part.Positions);
            normals.AddRange(part.Normals);
            indices.AddRange(part.TriangleIndices.Select(index => index + offset));
            associations.AddRange(part.FaceIndices);
            faceIds[i] = face.Id;
        }
        Require(positions.Count <= MeshSnapshot.MaxPositions &&
                indices.Count / 3 <= MeshSnapshot.MaxTriangles, "SOLID_MESH_CAP");

        // Every edge reference has two opposing uses by distinct faces.
        // Face orientation has already been checked against the effective loop.
        var neighbors = Enumerable.Range(0, shell.Count).Select(_ => new List<int>()).ToArray();
        foreach (var entries in incidence.Values)
        {
            Require(entries.Count == 2 && entries[0].Face != entries[1].Face &&
                entries[0].Sign + entries[1].Sign == 0, "SOLID_EDGE_INCIDENCE");
            neighbors[entries[0].Face].Add(entries[1].Face);
            neighbors[entries[1].Face].Add(entries[0].Face);
        }
        var visited = new HashSet<int> { 0 };
        var queue = new Queue<int>();
        queue.Enqueue(0);
        while (queue.TryDequeue(out int current))
            foreach (int neighbor in neighbors[current])
                if (visited.Add(neighbor)) queue.Enqueue(neighbor);
        Require(visited.Count == shell.Count, "SOLID_DISCONNECTED");

        Point3D[] points = vertices.Select(v => v.Position).ToArray();
        Require(points.Distinct().Count() == points.Length, "SOLID_COINCIDENT_VERTEX");
        var center = new Point3D(points.Average(p => p.X), points.Average(p => p.Y), points.Average(p => p.Z));
        foreach (Face face in shell.Faces)
        {
            var plane = (Plane3D)face.Surface; // validated above
            double sign = face.Orientation == FaceOrientation.Forward ? 1 : -1;
            double SignedDistance(Point3D p) => sign * (
                (p.X - plane.Origin.X) * plane.Normal.X +
                (p.Y - plane.Origin.Y) * plane.Normal.Y +
                (p.Z - plane.Origin.Z) * plane.Normal.Z);
            // Conservative convex restriction: centroid strictly inside, all
            // shell vertices on or behind each oriented supporting plane.
            Require(SignedDistance(center) < -PlanarFaceTessellator.DistanceTolerance,
                "SOLID_OUTWARD");
            Require(points.All(p => SignedDistance(p) <= PlanarFaceTessellator.DistanceTolerance),
                "SOLID_NONCONVEX");
        }
        return new SolidMeshResult(new MeshSnapshot(revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, positions.ToArray(), indices.ToArray(),
            normals.ToArray(), associations.ToArray()), Array.AsReadOnly(faceIds));
    }

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new ArgumentException(code);
    }
}
