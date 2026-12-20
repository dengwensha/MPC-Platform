using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Headless bounded experiment: topological closure/orientation and mesh
// integrity, NOT a general geometric self-intersection or B-Rep validity proof.
internal static class CanonicalPlanarSolidTessellator
{
    internal static SolidMeshResult Create(Solid solid, Guid revision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solid);
        cancellationToken.ThrowIfCancellationRequested();
        Require(revision != Guid.Empty,"GENERAL3D_REVISION");
        Require(solid.InnerShells.Count==0,"GENERAL3D_INNER_SHELL");
        var shell=solid.OuterShell;
        Require(shell.Count is >=4 and <=PlanarSolidTessellator.MaxFaces,"GENERAL3D_FACE_COUNT");
        Require(shell.IsClosed,"GENERAL3D_OPEN_SHELL");
        Require(shell.Faces.Select(f=>f.Id).Distinct().Count()==shell.Count,"GENERAL3D_DUPLICATE_FACE");

        var positions=new List<MeshPoint>();
        var normals=new List<MeshPoint>();
        var indices=new List<int>();
        var associations=new List<int>();
        var ids=new Guid[shell.Count];
        var vertices=new HashSet<Vertex>(ReferenceEqualityComparer.Instance);
        var edgeUses=new Dictionary<Edge,List<(int Face,int Sign)>>(ReferenceEqualityComparer.Instance);
        var vertexFaces=new Dictionary<Vertex,HashSet<int>>(ReferenceEqualityComparer.Instance);

        for(int i=0;i<shell.Count;i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var face=shell.Faces[i];
            var part=CanonicalPlanarFaceTessellator.Create(face,revision,i,cancellationToken);
            Require(part.FaceId==face.Id && part.Mesh.Revision==revision &&
                part.Mesh.FaceIndices.All(f=>f==i),"GENERAL3D_FACE_BINDING");
            Require(positions.Count+part.Mesh.Positions.Count<=MeshSnapshot.MaxPositions &&
                indices.Count/3+part.Mesh.TriangleCount<=MeshSnapshot.MaxTriangles,"GENERAL3D_MESH_CAP");
            foreach(var loop in new[]{face.OuterLoopUse}.Concat(face.InnerLoopUses))
                foreach(var use in loop.Loop.EdgeUses)
                {
                    int sign=use.Direction==EdgeUseDirection.Forward?1:-1;
                    if(loop.Direction==LoopUseDirection.Reversed) sign=-sign;
                    if(!edgeUses.TryGetValue(use.Edge,out var incidences)) edgeUses.Add(use.Edge,incidences=[]);
                    incidences.Add((i,sign));
                    foreach(var vertex in new[]{use.StartVertex,use.EndVertex})
                    {
                        vertices.Add(vertex);
                        if(!vertexFaces.TryGetValue(vertex,out var faces)) vertexFaces.Add(vertex,faces=[]);
                        faces.Add(i);
                    }
                }
            int offset=positions.Count;
            positions.AddRange(part.Mesh.Positions);
            normals.AddRange(part.Mesh.Normals);
            indices.AddRange(part.Mesh.TriangleIndices.Select(index=>index+offset));
            associations.AddRange(part.Mesh.FaceIndices);
            ids[i]=part.FaceId;
        }

        Require(vertices.Select(v=>v.Position).Distinct().Count()==vertices.Count,"GENERAL3D_COINCIDENT_VERTEX");
        var neighbors=Enumerable.Range(0,shell.Count).Select(_=>new List<int>()).ToArray();
        var vertexLinks=new Dictionary<Vertex,List<(int A,int B)>>(ReferenceEqualityComparer.Instance);
        foreach(var pair in edgeUses)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var uses=pair.Value;
            Require(uses.Count==2 && uses[0].Face!=uses[1].Face &&
                uses[0].Sign+uses[1].Sign==0,"GENERAL3D_EDGE_INCIDENCE");
            int a=uses[0].Face,b=uses[1].Face;
            neighbors[a].Add(b);neighbors[b].Add(a);
            foreach(var vertex in new[]{pair.Key.StartVertex,pair.Key.EndVertex})
            {
                if(!vertexLinks.TryGetValue(vertex,out var link)) vertexLinks.Add(vertex,link=[]);
                link.Add((a,b));
            }
        }
        Require(Reach(0,i=>neighbors[i]).Count==shell.Count,"GENERAL3D_DISCONNECTED");
        // Edge incidence alone does not exclude a pinched vertex. At each
        // canonical vertex the incident-face link must be one closed cycle.
        foreach(var pair in vertexFaces)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var links=vertexLinks[pair.Key];
            var local=pair.Value.ToDictionary(i=>i,_=>new List<int>());
            foreach(var (a,b) in links)
            {
                local[a].Add(b);local[b].Add(a);
            }
            Require(local.Count>=3 && local.Values.All(l=>l.Count==2) &&
                Reach(local.Keys.First(),i=>local[i]).Count==local.Count,"GENERAL3D_VERTEX_LINK");
        }

        // Signed volume anchored to a real vertex for translation stability.
        // Positive volume plus directed manifold shell is an orientation check,
        // not a proof of lack of global face crossings.
        var anchor=positions[0];
        double volume6=0;
        for(int i=0;i<indices.Count;i+=3)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var a=Sub(positions[indices[i]],anchor);
            var b=Sub(positions[indices[i+1]],anchor);
            var c=Sub(positions[indices[i+2]],anchor);
            volume6+=Dot(a,Cross(b,c));
        }
        Require(double.IsFinite(volume6)&&volume6>1e-8,"GENERAL3D_OUTWARD");
        cancellationToken.ThrowIfCancellationRequested();
        return new SolidMeshResult(new MeshSnapshot(revision,MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp,positions.ToArray(),indices.ToArray(),normals.ToArray(),
            associations.ToArray()),Array.AsReadOnly(ids));
    }

    // Called ONLY after Create has successfully validated the same canonical
    // shell. Compare the triangles against an independent grid decomposition;
    // no second import, coordinate mutation, or partial mesh publication.
    internal static void VerifyOrthogonal(Solid solid, MeshSnapshot mesh, CancellationToken cancellationToken)
    {
        var audit=OrthogonalShellIntersectionAudit.CheckAfterFaceValidation(solid.OuterShell.Faces.ToArray(),
            cancellationToken);
        var anchor=mesh.Positions[0];
        double area=0,volume=0;
        for(int i=0;i<mesh.TriangleIndices.Count;i+=3)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var a=mesh.Positions[mesh.TriangleIndices[i]];
            var b=mesh.Positions[mesh.TriangleIndices[i+1]];
            var c=mesh.Positions[mesh.TriangleIndices[i+2]];
            var cross=Cross(Sub(b,a),Sub(c,a));
            area+=Math.Sqrt(Dot(cross,cross))/2;
            volume+=Dot(Sub(a,anchor),Cross(Sub(b,anchor),Sub(c,anchor)))/6;
        }
        static bool Agrees(double actual,double expected)=>double.IsFinite(actual)&&double.IsFinite(expected)&&
            Math.Abs(actual-expected)<=Math.Max(1e-7,Math.Abs(expected)*1e-10);
        if(!Agrees(area,audit.Area)||!Agrees(volume,audit.SignedVolume))
            throw new InvalidOperationException("ORTHO_MESH_MEASURE_MISMATCH");
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static HashSet<int> Reach(int start,Func<int,IEnumerable<int>> neighbors)
    {
        var seen=new HashSet<int>{start};var queue=new Queue<int>();queue.Enqueue(start);
        while(queue.TryDequeue(out int current))
            foreach(int next in neighbors(current))
                if(seen.Add(next))queue.Enqueue(next);
        return seen;
    }

    private static void Require(bool condition,string code)
    {
        if(!condition)throw new ArgumentException(code);
    }
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
