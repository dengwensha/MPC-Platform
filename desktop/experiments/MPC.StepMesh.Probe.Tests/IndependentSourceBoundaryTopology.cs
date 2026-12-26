using System.Security.Cryptography;
using System.Text.Json;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using A=global::MPC.StepMesh.Probe.Tests.ActualConeChartNumericalAudit;

namespace MPC.StepMesh.Probe.Tests;

// Test-only combinatorial certificate, independent of triangulation order.
// Does not certify finite curve domains, embeddedness or metric coverage.
internal static class IndependentSourceBoundaryTopology
{
    private sealed record SourceEdge(string Id,string Start,string End);
    private sealed record SourceUse(string Edge,bool Forward);
    private sealed record SourceFace(string Id,SourceUse[] Uses);
    private sealed record Triangle(int A,int B,int C,string Face);
    private sealed record Use(int From,int To,int Triangle,string Face);
    internal sealed record Result(int Vertices,int Edges,int Triangles,int FaceDisks,int Chains,int Corners,int VertexLinks,int BoundarySegments);
    internal sealed record Chain(string EdgeId,string Start,string End,string FirstFace,string SecondFace,MeshPoint[] Points);
    internal sealed record FaceBoundary(string FaceId,MeshPoint[] Points);
    private static void Check(bool condition,string code){if(!condition)throw new InvalidDataException(code);}
    private static string S(JsonElement e,string p)=>e.GetProperty(p).GetString()!;
    private static string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
    private static (int,int) Key(int a,int b)=>a<b?(a,b):(b,a);
    private static (string,string) Pair(string a,string b)=>string.CompareOrdinal(a,b)<0?(a,b):(b,a);
    private static string OwnerKey(IEnumerable<string> faces)=>string.Join("/",faces.OrderBy(x=>x,StringComparer.Ordinal));
    private static bool Connected(IEnumerable<int> nodes,IEnumerable<(int,int)> links)
    {
        var g=nodes.Distinct().ToDictionary(x=>x,_=>new HashSet<int>());
        if(g.Count==0)return false;
        foreach(var (a,b) in links)
        {
            if(!g.ContainsKey(a)||!g.ContainsKey(b))return false;
            g[a].Add(b);g[b].Add(a);
        }
        var seen=new HashSet<int>();var q=new Queue<int>();
        int start=g.Keys.First();seen.Add(start);q.Enqueue(start);
        while(q.Count>0)foreach(int next in g[q.Dequeue()])if(seen.Add(next))q.Enqueue(next);
        return seen.Count==g.Count;
    }
    // The link of a vertex must be one cycle (interior) or one path (boundary).
    // This excludes pinched vertices even when edge incidence and Euler agree.
    private static void Link(int vertex,IEnumerable<Triangle> incident,bool boundary)
    {
        var edges=new HashSet<(int,int)>();var degree=new Dictionary<int,int>();
        foreach(var t in incident)
        {
            int[] other=new[]{t.A,t.B,t.C}.Where(x=>x!=vertex).ToArray();
            Check(other.Length==2&&edges.Add(Key(other[0],other[1])),"SOURCE_TOPOLOGY_LINK");
            foreach(int x in other){degree.TryGetValue(x,out int d);degree[x]=d+1;}
        }
        Check(degree.Count>0&&degree.Values.All(d=>d==1||d==2)&&
            degree.Values.Count(d=>d==1)==(boundary?2:0)&&Connected(degree.Keys,edges),"SOURCE_TOPOLOGY_LINK");
    }

    internal static Result Inspect(byte[] manifest,byte[] captured,string sha,MeshSnapshot mesh,IReadOnlyList<string> ids,string content)
        =>InspectWithChains(manifest,captured,sha,mesh,ids,content).Certificate;

    internal static (Result Certificate,Chain[] Chains,FaceBoundary[] Faces) InspectWithChains(byte[] manifest,byte[] captured,string sha,MeshSnapshot mesh,IReadOnlyList<string> ids,string content)
    {
        Check(Hash(manifest)==A.TrimPin&&Hash(captured)==sha,"SOURCE_TOPOLOGY_SOURCE");
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.FaceIndices.Count==mesh.TriangleCount&&mesh.TriangleCount>0&&
            StepMeshContentFingerprint.Compute(mesh)==content,"SOURCE_TOPOLOGY_CONTENT");
        using var doc=JsonDocument.Parse(manifest);
        var candidates=doc.RootElement.GetProperty("sources").EnumerateArray().Where(x=>S(x,"sourceSha256")==sha).ToArray();
        Check(candidates.Length==1,"SOURCE_TOPOLOGY_SOURCE");
        var reference=candidates[0];
        Check(reference.GetProperty("sourceBytes").GetInt32()==captured.Length,"SOURCE_TOPOLOGY_SOURCE");
        var sourceVertices=reference.GetProperty("vertices").EnumerateArray().Select(x=>S(x,"id")).ToHashSet(StringComparer.Ordinal);
        var sourceEdges=reference.GetProperty("edges").EnumerateArray().Select(x=>new SourceEdge(S(x,"id"),S(x,"start"),S(x,"end"))).ToDictionary(x=>x.Id,StringComparer.Ordinal);
        var sourceFaces=reference.GetProperty("faces").EnumerateArray().Select(x=>{
            Check(x.GetProperty("forward").GetBoolean()&&x.GetProperty("boundForward").GetBoolean(),"SOURCE_TOPOLOGY_SCOPE");
            return new SourceFace(S(x,"id"),x.GetProperty("uses").EnumerateArray().Select(u=>new SourceUse(S(u,"edgeId"),u.GetProperty("forward").GetBoolean())).ToArray());
        }).ToDictionary(x=>x.Id,StringComparer.Ordinal);
        Check(ids.Count==sourceFaces.Count&&sourceFaces.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(ids)&&
            mesh.FaceIndices.All(i=>i>=0&&i<ids.Count),"SOURCE_TOPOLOGY_FACE_MAP");
        var sourceOwners=sourceVertices.ToDictionary(v=>v,_=>new HashSet<string>(StringComparer.Ordinal),StringComparer.Ordinal);
        var sourceUses=sourceEdges.Keys.ToDictionary(e=>e,_=>new List<(string Face,bool Forward)>(),StringComparer.Ordinal);
        foreach(var face in sourceFaces.Values)
        {
            Check(face.Uses.Length>=3&&face.Uses.Select(u=>u.Edge).Distinct().Count()==face.Uses.Length,"SOURCE_TOPOLOGY_REFERENCE");
            var oriented=new List<(string Start,string End)>();
            foreach(var u in face.Uses)
            {
                Check(sourceEdges.ContainsKey(u.Edge),"SOURCE_TOPOLOGY_REFERENCE");
                var e=sourceEdges[u.Edge];
                Check(sourceVertices.Contains(e.Start)&&sourceVertices.Contains(e.End)&&e.Start!=e.End,"SOURCE_TOPOLOGY_REFERENCE");
                sourceOwners[e.Start].Add(face.Id);sourceOwners[e.End].Add(face.Id);
                sourceUses[e.Id].Add((face.Id,u.Forward));
                oriented.Add(u.Forward?(e.Start,e.End):(e.End,e.Start));
            }
            Check(Enumerable.Range(0,oriented.Count).All(i=>oriented[i].End==oriented[(i+1)%oriented.Count].Start),"SOURCE_TOPOLOGY_REFERENCE");
        }
        var byPair=new Dictionary<(string,string),SourceEdge>();
        foreach(var e in sourceEdges.Values)
        {
            var u=sourceUses[e.Id];Check(u.Count==2&&u[0].Face!=u[1].Face&&u[0].Forward!=u[1].Forward,"SOURCE_TOPOLOGY_REFERENCE");
            Check(byPair.TryAdd(Pair(u[0].Face,u[1].Face),e),"SOURCE_TOPOLOGY_SCOPE");
        }
        // Scope: simple solid with distinct triple-face corner identities.
        Check(sourceOwners.Values.All(x=>x.Count==3)&&sourceOwners.Values.Select(OwnerKey).Distinct().Count()==sourceVertices.Count,"SOURCE_TOPOLOGY_SCOPE");

        var weld=new Dictionary<MeshPoint,int>();
        int Index(MeshPoint p){if(!weld.TryGetValue(p,out int i)){i=weld.Count;weld.Add(p,i);}return i;}
        var triangles=new List<Triangle>();
        var incidence=new Dictionary<(int,int),List<Use>>();
        var triples=new HashSet<(int,int,int)>();
        var owners=new Dictionary<int,HashSet<string>>();
        for(int ti=0;ti<mesh.TriangleCount;ti++)
        {
            int a=Index(mesh.Positions[mesh.TriangleIndices[3*ti]]),b=Index(mesh.Positions[mesh.TriangleIndices[3*ti+1]]),c=Index(mesh.Positions[mesh.TriangleIndices[3*ti+2]]);
            string face=ids[mesh.FaceIndices[ti]];
            int[] sorted=[a,b,c];Array.Sort(sorted);
            Check(a!=b&&a!=c&&b!=c&&triples.Add((sorted[0],sorted[1],sorted[2])),"SOURCE_TOPOLOGY_TRIANGLE");
            triangles.Add(new(a,b,c,face));
            foreach(int v in sorted)
            {
                if(!owners.TryGetValue(v,out var o)){o=new(StringComparer.Ordinal);owners.Add(v,o);}
                o.Add(face);
            }
            foreach(var (from,to) in new[]{(a,b),(b,c),(c,a)})
            {
                var k=Key(from,to);
                if(!incidence.TryGetValue(k,out var es)){es=new();incidence.Add(k,es);}
                es.Add(new(from,to,ti,face));
            }
        }
        Check(weld.Count==mesh.Positions.Distinct().Count(),"SOURCE_TOPOLOGY_UNUSED_VERTEX");
        Check(incidence.Values.All(e=>e.Count==2&&e[0].From==e[1].To&&e[0].To==e[1].From),"SOURCE_TOPOLOGY_WINDING");
        Check(weld.Count-incidence.Count+triangles.Count==2&&
            Connected(Enumerable.Range(0,triangles.Count),incidence.Values.Select(e=>(e[0].Triangle,e[1].Triangle))),"SOURCE_TOPOLOGY_SHELL");
        var vertexTriangles=Enumerable.Range(0,weld.Count).Select(_=>new List<Triangle>()).ToArray();
        foreach(var t in triangles){vertexTriangles[t.A].Add(t);vertexTriangles[t.B].Add(t);vertexTriangles[t.C].Add(t);}
        for(int v=0;v<weld.Count;v++)Link(v,vertexTriangles[v],false);
        var cross=incidence.Values.Where(e=>e[0].Face!=e[1].Face).ToArray();
        var boundaryByFace=sourceFaces.Keys.ToDictionary(f=>f,_=>new List<Use>(),StringComparer.Ordinal);
        foreach(var e in cross){boundaryByFace[e[0].Face].Add(e[0]);boundaryByFace[e[1].Face].Add(e[1]);}
        var points=new MeshPoint[weld.Count];
        foreach(var entry in weld)points[entry.Value]=entry.Key;
        var faceBoundaries=new List<FaceBoundary>();
        foreach(string face in sourceFaces.Keys)
        {
            var ts=Enumerable.Range(0,triangles.Count).Where(i=>triangles[i].Face==face).ToArray();
            var vs=ts.SelectMany(i=>new[]{triangles[i].A,triangles[i].B,triangles[i].C}).ToHashSet();
            var es=incidence.Values.Where(e=>e.Any(u=>u.Face==face)).ToArray();
            var boundary=boundaryByFace[face];
            Check(ts.Length>0&&vs.Count-es.Length+ts.Length==1&&
                Connected(ts,es.Where(e=>e.All(u=>u.Face==face)).Select(e=>(e[0].Triangle,e[1].Triangle))),"SOURCE_TOPOLOGY_FACE_DISK");
            var next=new Dictionary<int,int>();var incoming=new HashSet<int>();
            foreach(var u in boundary)Check(next.TryAdd(u.From,u.To)&&incoming.Add(u.To),"SOURCE_TOPOLOGY_FACE_BOUNDARY");
            Check(next.Count>=3&&next.Keys.ToHashSet().SetEquals(incoming),"SOURCE_TOPOLOGY_FACE_BOUNDARY");
            int first=next.Keys.First(),at=first;var seen=new HashSet<int>();var orderedFace=new List<int>();
            do{Check(seen.Add(at)&&next.ContainsKey(at),"SOURCE_TOPOLOGY_FACE_BOUNDARY");orderedFace.Add(at);at=next[at];}while(at!=first);
            Check(seen.Count==next.Count,"SOURCE_TOPOLOGY_FACE_BOUNDARY");
            faceBoundaries.Add(new(face,orderedFace.Select(v=>points[v]).ToArray()));
            foreach(int v in vs)Link(v,vertexTriangles[v].Where(t=>t.Face==face),next.ContainsKey(v));
        }

        var corners=new Dictionary<string,int>(StringComparer.Ordinal);
        var cornerByOwners=sourceOwners.ToDictionary(x=>OwnerKey(x.Value),x=>x.Key,StringComparer.Ordinal);
        foreach(var o in owners)
        {
            Check(o.Value.Count>=1&&o.Value.Count<=3,"SOURCE_TOPOLOGY_CORNER");
            if(o.Value.Count==3){Check(cornerByOwners.TryGetValue(OwnerKey(o.Value),out var id),"SOURCE_TOPOLOGY_CORNER");Check(corners.TryAdd(id!,o.Key),"SOURCE_TOPOLOGY_CORNER");}
        }
        Check(corners.Count==sourceVertices.Count,"SOURCE_TOPOLOGY_CORNER");
        var groups=cross.GroupBy(e=>Pair(e[0].Face,e[1].Face)).ToDictionary(g=>g.Key,g=>g.ToArray());
        Check(groups.Keys.ToHashSet().SetEquals(byPair.Keys),"SOURCE_TOPOLOGY_SHARED_PAIR");
        var certifiedChains=new List<Chain>();
        foreach(var pair in byPair)
        {
            var e=pair.Value;
            string forward=sourceUses[e.Id].Single(u=>u.Forward).Face;
            var directed=groups[pair.Key].Select(x=>x.Single(u=>u.Face==forward)).ToArray();
            var next=new Dictionary<int,int>();var incoming=new HashSet<int>();
            foreach(var u in directed)Check(next.TryAdd(u.From,u.To)&&incoming.Add(u.To),"SOURCE_TOPOLOGY_CHAIN");
            int start=corners[e.Start],end=corners[e.End];
            Check(next.ContainsKey(start)&&!incoming.Contains(start)&&incoming.Contains(end)&&!next.ContainsKey(end),"SOURCE_TOPOLOGY_CHAIN_DIRECTION");
            var seen=new HashSet<int>();var ordered=new List<int>();int at=start;
            while(at!=end){Check(seen.Add(at)&&next.ContainsKey(at),"SOURCE_TOPOLOGY_CHAIN");ordered.Add(at);at=next[at];}
            ordered.Add(end);
            Check(seen.Count==directed.Length&&seen.Add(end),"SOURCE_TOPOLOGY_CHAIN");
            // No disconnected shared points or hidden third-face junctions.
            var first=pair.Key.Item1;var second=pair.Key.Item2;
            Check(seen.SetEquals(owners.Where(o=>o.Value.Contains(first)&&o.Value.Contains(second)).Select(o=>o.Key))&&
                seen.Where(v=>v!=start&&v!=end).All(v=>owners[v].Count==2),"SOURCE_TOPOLOGY_CHAIN_CONTACT");
            certifiedChains.Add(new(e.Id,e.Start,e.End,first,second,ordered.Select(v=>points[v]).ToArray()));
        }
        return (new Result(weld.Count,incidence.Count,triangles.Count,sourceFaces.Count,groups.Count,corners.Count,weld.Count,cross.Length),certifiedChains.ToArray(),faceBoundaries.ToArray());
    }
}
