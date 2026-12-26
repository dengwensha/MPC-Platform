using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Topology;
using MPC.Topology.Primitives;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

// Reference qualification only. Source entity IDs are bound by the reviewed bytes;
// canonical edges have no STEP IDs. Match unique endpoints and shared object identity,
// not a guessed transport ordinal or a producer triangulation.
public sealed class VerificationTrimReferenceTests
{
    private const string Pin = "381199306E4992972DB2A4DF42A1FB61458D76EA622F2741DAF5E741B35B5184";
    private const string SupportPin = "71F893A8DBC325CAC82206D0184B028B67BD472DABCA7AC9D7FA47C22566BF22";
    private const double Eps = 1e-8; // bounded reference reconciliation only; not mesh tolerance
    private readonly ITestOutputHelper output;
    public VerificationTrimReferenceTests(ITestOutputHelper output) => this.output = output;

    private static byte[] Data(string file) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", file));
    private static byte[] ManifestBytes() => Data("VC01-reference-trim.v1.json");
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static void Check(bool ok, string code) { if (!ok) throw new InvalidDataException(code); }
    private static string S(JsonNode n, string name) => n[name]!.GetValue<string>();
    private static bool B(JsonNode n, string name) => n[name]!.GetValue<bool>();
    private static double D(JsonNode n, string name) => n[name]!.GetValue<double>();
    private static JsonNode[] A(JsonNode n, string name) => n[name]!.AsArray().Select(x => x!).ToArray();
    private static JsonNode Read(byte[] bytes)
    {
        Check(Hash(bytes) == Pin, "TRIM_MANIFEST_HASH");
        var root = JsonNode.Parse(bytes)!;
        Check(root["schemaVersion"]!.GetValue<int>() == 1 && S(root, "supportManifestSha256") == SupportPin &&
            Hash(Data("VC01-reference-support.v2.json")) == SupportPin, "TRIM_MANIFEST_SUPPORT");
        var sources = A(root, "sources");
        Check(sources.Length == 4 && sources.Select(x => S(x, "sourceSha256")).Distinct().Count() == 4 &&
            sources.Select(x => S(x, "file")).Distinct().Count() == 4, "TRIM_MANIFEST_INVENTORY");
        return root;
    }
    private static JsonNode Reference(string file) => A(Read(ManifestBytes()), "sources").Single(x => S(x, "file") == file);
    private static StepCanonicalGeometryPreview Import(byte[] captured, JsonNode r)
    {
        Check(captured.Length == r["sourceBytes"]!.GetValue<int>() && Hash(captured) == S(r, "sourceSha256"), "TRIM_SOURCE");
        var imported = StepCanonicalGeometryPreviewService.ImportCaptured(captured);
        Check(imported.Succeeded && imported.Geometry is not null, "TRIM_IMPORT");
        return imported.Geometry!;
    }

    // Bounded lexical reconciliation for these ASCII reviewed files, not a STEP parser.
    // Confirm the raw ID relationships which the canonical API does not expose.
    private static void ConfirmRawIdentity(byte[] captured, JsonNode r)
    {
        var records = Encoding.ASCII.GetString(captured).Split('\n')
            .Select(line => line.TrimEnd('\r')).Where(line => line.StartsWith("#",StringComparison.Ordinal))
            .ToDictionary(line => line[..line.IndexOf('=')],line => line[(line.IndexOf('=')+1)..],StringComparer.Ordinal);
        string Sense(bool value) => value ? ".T." : ".F.";
        string List(IEnumerable<string> ids) => "(" + string.Join(",",ids) + ")";
        void Exact(string id,string value) => Check(records.TryGetValue(id,out var actual) && actual == value,"TRIM_RAW_IDENTITY");
        var faces = A(r,"faces");
        Exact(S(r,"root"), "MANIFOLD_SOLID_BREP('analytic quarter conical frustum'," + S(r,"shell") + ");");
        Exact(S(r,"shell"), "CLOSED_SHELL(''," + List(faces.Select(f => S(f,"id"))) + ");");
        foreach(var e in A(r,"edges"))
        {
            Exact(S(e,"id"),"EDGE_CURVE(''," + S(e,"start") + "," + S(e,"end") + "," +
                S(e,"curveId") + "," + Sense(B(e,"curveSameSense")) + ");");
            Check(records.TryGetValue(S(e,"curveId"),out var curve) && curve.StartsWith(S(e,"kind")+"(",StringComparison.Ordinal),"TRIM_RAW_IDENTITY");
        }
        foreach(var f in faces)
        {
            var uses = A(f,"uses");
            var pattern = @"^ADVANCED_FACE\('',\(" + Regex.Escape(S(f,"boundId")) + "\\),#\\d+," + Regex.Escape(Sense(B(f,"forward"))) + "\\);$";
            Check(records.TryGetValue(S(f,"id"),out var record) && Regex.IsMatch(record,pattern),"TRIM_RAW_IDENTITY");
            Exact(S(f,"boundId"),"FACE_OUTER_BOUND(''," + S(f,"loopId") + "," + Sense(B(f,"boundForward")) + ");");
            Exact(S(f,"loopId"),"EDGE_LOOP(''," + List(uses.Select(u => S(u,"id"))) + ");");
            foreach(var u in uses)
                Exact(S(u,"id"),"ORIENTED_EDGE('',*,*," + S(u,"edgeId") + "," + Sense(B(u,"forward")) + ");");
        }
    }

    private readonly record struct V(double X, double Y, double Z)
    {
        public static V operator -(V a, V b) => new(a.X-b.X, a.Y-b.Y, a.Z-b.Z);
        public static V operator /(V a, double d) => new(a.X/d, a.Y/d, a.Z/d);
        public double Norm => Math.Sqrt(Dot(this, this));
    }
    private static V P(Point3D p) => new(p.X, p.Y, p.Z);
    private static V Q(Vector3D p) => new(p.X, p.Y, p.Z);
    private static V Vec(JsonNode n, string name)
    {
        var x = A(n, name).Select(y => y.GetValue<double>()).ToArray();
        Check(x.Length == 3 && x.All(double.IsFinite), "TRIM_VECTOR");
        return new(x[0], x[1], x[2]);
    }
    private static double Dot(V a, V b) => a.X*b.X + a.Y*b.Y + a.Z*b.Z;
    private static V Cross(V a, V b) => new(a.Y*b.Z-a.Z*b.Y, a.Z*b.X-a.X*b.Z, a.X*b.Y-a.Y*b.X);
    private static bool Near(V a, V b) => (a-b).Norm <= Eps;
    private static bool Near(double a, double b) => double.IsFinite(a) && double.IsFinite(b) && Math.Abs(a-b) <= Eps;
    private static V Unit(V a) { Check(a.Norm > Eps, "TRIM_VECTOR"); return a/a.Norm; }

    private static void Verify(StepCanonicalGeometryPreview g, JsonNode r)
    {
        var verts = A(r, "vertices"); var edges = A(r, "edges"); var faces = A(r, "faces");
        var t = g.Assembly.Topology;
        Check(g.Fingerprint == S(r, "sourceSha256") && g.Root == S(r, "root") &&
            verts.Length == 6 && edges.Length == 9 && faces.Length == 5 &&
            t.Vertices.Count == 6 && t.Edges.Count == 9 && t.Faces.Count == 5 &&
            g.SourceFaces.Count == 5 && g.SourceFaces.Values.Select(f => f.Id).Distinct().Count() == 5 &&
            g.Assembly.Solid.OuterShell.IsClosed && g.Assembly.Solid.InnerShells.Count == 0, "TRIM_INVENTORY");
        var positions = verts.ToDictionary(v => S(v, "id"), v => Vec(v, "point"), StringComparer.Ordinal);
        string Id(Vertex v)
        {
            var ids = positions.Where(k => Near(k.Value, P(v.Position))).Select(k => k.Key).ToArray();
            Check(ids.Length == 1, "TRIM_VERTEX");
            return ids[0];
        }
        Check(t.Vertices.Select(Id).Distinct().Count() == 6, "TRIM_VERTEX");
        var actualVertices = t.Vertices.ToDictionary(Id, v => v, StringComparer.Ordinal);
        var actualEdges = new Dictionary<string, Edge>(StringComparer.Ordinal);
        var used = new HashSet<Edge>(ReferenceEqualityComparer.Instance);
        foreach (var e in edges)
        {
            string start = S(e, "start"), end = S(e, "end");
            Check(B(e, "curveSameSense") && start != end, "TRIM_EDGE_SENSE"); // initial reference scope
            var matches = t.Edges.Where(x => Id(x.StartVertex) == start && Id(x.EndVertex) == end).ToArray();
            Check(matches.Length == 1, "TRIM_EDGE_MATCH");
            var edge = matches[0];
            Check(ReferenceEquals(edge.StartVertex, actualVertices[start]) &&
                ReferenceEquals(edge.EndVertex, actualVertices[end]) && used.Add(edge), "TRIM_EDGE_IDENTITY");
            actualEdges.Add(S(e, "id"), edge);
            V a = positions[start], b = positions[end], o = Vec(e, "origin"), d = Unit(Vec(e, "direction"));
            if (S(e, "kind") == "LINE")
            {
                Check(edge.Curve is Line3D, "TRIM_LINE");
                var line = (Line3D)edge.Curve;
                Check(Dot(Unit(b-a), d) > 1-Eps && Cross(a-o,d).Norm <= Eps && Cross(b-o,d).Norm <= Eps &&
                    Cross(Q(line.Direction),d).Norm <= Eps && Cross(P(line.Origin)-o,d).Norm <= Eps, "TRIM_LINE");
            }
            else
            {
                Check(S(e, "kind") == "CIRCLE" && edge.Curve is Circle3D, "TRIM_ARC");
                var circle = (Circle3D)edge.Curve;
                double radius = D(e, "radius"), sweep = D(e, "sweepRadians");
                V x = a-o, y = b-o;
                Check(radius > Eps && Near(circle.Radius,radius) && Near(P(circle.Center),o) && Near(Q(circle.Normal),d) &&
                    Near(x.Norm,radius) && Near(y.Norm,radius) && Near(Dot(x,d),0) && Near(Dot(y,d),0) &&
                    Near(Unit(x),Unit(Vec(e,"referenceDirection"))), "TRIM_ARC");
                // Signed minor sweep from source EDGE_CURVE endpoints and circle axis.
                // Circle3D has no bounded sweep field: this reconciles endpoints/axis,
                // while source pin binds the raw circle placement and SameSense.
                V cx = P(edge.StartVertex.Position)-P(circle.Center), cy = P(edge.EndVertex.Position)-P(circle.Center);
                double actual = Math.Atan2(Dot(Q(circle.Normal),Cross(Unit(cx),Unit(cy))),Dot(Unit(cx),Unit(cy)));
                Check(Near(sweep,Math.PI/2) && Near(actual,sweep), "TRIM_SWEEP");
            }
        }
        Check(actualEdges.Count == 9 && t.Edges.All(used.Contains), "TRIM_EDGE_INVENTORY");
        var incidence = new Dictionary<string,List<bool>>(StringComparer.Ordinal);
        var seenUseIds = new HashSet<string>(StringComparer.Ordinal);
        var seenFaceIds = new HashSet<string>(StringComparer.Ordinal);
        int nUses = 0;
        foreach(var f in faces)
        {
            string id = S(f,"id");
            Check(seenFaceIds.Add(id) && g.SourceFaces.ContainsKey(id), "TRIM_FACE_IDENTITY");
            var face = g.SourceFaces[id];
            Check((face.Orientation == FaceOrientation.Forward) == B(f,"forward") &&
                (face.OuterLoopUse.Direction == LoopUseDirection.Forward) == B(f,"boundForward") &&
                B(f,"forward") && B(f,"boundForward") && face.InnerLoopUses.Count == 0, "TRIM_FACE_SENSE");
            var expected = A(f,"uses");
            var actual = face.OuterLoopUse.Loop.EdgeUses.ToArray();
            Check(actual.Length == expected.Length && actual.Length >= 3, "TRIM_LOOP");
            bool Match(int i, int j)
            {
                var u = expected[i]; string edgeId = S(u,"edgeId");
                return actualEdges.TryGetValue(edgeId,out var edge) && ReferenceEquals(actual[j].Edge,edge) &&
                    (actual[j].Direction == EdgeUseDirection.Forward) == B(u,"forward");
            }
            Check(Enumerable.Range(0,actual.Length).Any(shift => Enumerable.Range(0,actual.Length)
                .All(i => Match(i,(i+shift)%actual.Length))), "TRIM_LOOP");
            Check(Enumerable.Range(0,actual.Length).All(i => ReferenceEquals(actual[i].EndVertex,actual[(i+1)%actual.Length].StartVertex)), "TRIM_LOOP_CONNECTIVITY");
            foreach(var u in expected)
            {
                Check(seenUseIds.Add(S(u,"id")), "TRIM_USE_IDENTITY");
                string edgeId = S(u,"edgeId");
                if(!incidence.TryGetValue(edgeId,out var uses)) { uses = new List<bool>(); incidence.Add(edgeId,uses); }
                uses.Add(B(u,"forward")); nUses++;
            }
        }
        Check(seenFaceIds.Count == 5 && nUses == 18 && incidence.Count == 9 &&
            incidence.Values.All(x => x.Count == 2 && x[0] != x[1]), "TRIM_INCIDENCE");
    }

    [Theory]
    [InlineData("RU-QuarterCone.step")]
    [InlineData("RU-QuarterCone-45-Oblique.step")]
    [InlineData("RU-QuarterCone-5-Z.step")]
    [InlineData("RU-QuarterCone-5-Oblique.step")]
    public void ActualDirectedTrimMatchesCanonicalImport(string file)
    {
        var r = Reference(file);
        var captured = Data(file);
        var g = Import(captured,r);
        ConfirmRawIdentity(captured,r);
        Verify(g,r);
        var sha = g.Fingerprint;
        string record = $"VC01_TRIM_REFERENCE_PASS source_sha256={sha} bytes={captured.Length} root={g.Root} faces=5 edges=9 vertices=6 uses=18 arcs=2 manifest_sha256={Pin}";
        output.WriteLine(record);
        var dir = Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,$"vc01-trim-{sha}.txt"),record+Environment.NewLine);
        }
    }

    [Fact]
    public void ManifestMutationAndWrongSourceReject()
    {
        byte[] bytes = ManifestBytes();
        Assert.Equal("TRIM_MANIFEST_HASH", Assert.Throws<InvalidDataException>(() => Read(bytes.Append((byte)10).ToArray())).Message);
        var r = Reference("RU-QuarterCone.step");
        Assert.Equal("TRIM_SOURCE", Assert.Throws<InvalidDataException>(() => Import(Data("RU-QuarterCone-5-Z.step"),r)).Message);
    }

    // Alter reviewed reference only, bypassing digest deliberately to isolate
    // canonical reconciliation rather than merely exercise the hash rejection.
    [Theory]
    [InlineData("line", "TRIM_LINE")]
    [InlineData("radius", "TRIM_ARC")]
    [InlineData("sweep", "TRIM_SWEEP")]
    [InlineData("sense", "TRIM_FACE_SENSE")]
    [InlineData("owner", "TRIM_LOOP")]
    public void WrongReferenceRejectsEvenAfterSourcePin(string mutation, string expected)
    {
        var r = Reference("RU-QuarterCone.step");
        var g = Import(Data("RU-QuarterCone.step"),r);
        var edges = A(r,"edges"); var faces = A(r,"faces");
        switch(mutation)
        {
            case "line": edges.First(e => S(e,"kind") == "LINE")["direction"] = new JsonArray(0d,0d,1d); break;
            case "radius": edges.First(e => S(e,"kind") == "CIRCLE")["radius"] = 99d; break;
            case "sweep": edges.First(e => S(e,"kind") == "CIRCLE")["sweepRadians"] = 3*Math.PI/2; break;
            case "sense": faces[0]["forward"] = false; break;
            case "owner": A(faces[0],"uses")[0]["edgeId"] = "#48"; break;
            default: throw new ArgumentException(nameof(mutation));
        }
        Assert.Equal(expected,Assert.Throws<InvalidDataException>(() => Verify(g,r)).Message);
    }
}
