using System.Collections.ObjectModel;
using System.Text.Json;
using MPC.Mesh.Contract;

// Reviewed exact-source registry shared by operation 4 admission and independent parent audit.
// The parent independently recomputes geometry; registry membership alone is not proof.
internal static class ReviewedConicalReferences
{
    internal const string ResourceName="MPC.ReviewedConicalReferences.v1.json";
    private const int MaximumBytes=32768;
    internal sealed record Face(string Role,string SourceId);
    internal sealed record Reference(string File,string SourceSha256,int SourceBytes,string Root,
        MeshPoint Apex,MeshPoint Axis,MeshPoint Seam,double SemiAngleRadians,double H0Mm,double H1Mm,IReadOnlyList<Face> Faces)
    {
        internal double MinimumSectionRadiusMm=>H0Mm*Math.Tan(SemiAngleRadians);
        internal double MaximumSectionRadiusMm=>H1Mm*Math.Tan(SemiAngleRadians);
    }

    private static readonly Lazy<IReadOnlyDictionary<string,Reference>> Registry=new(LoadEmbedded);
    internal static Reference? Find(string sha)=>Registry.Value.TryGetValue(sha,out var r)?r:null;
    internal static IReadOnlyDictionary<string,Reference> LoadEmbedded()
    {
        using var stream=typeof(ReviewedConicalReferences).Assembly.GetManifestResourceStream(ResourceName)
            ??throw new InvalidDataException("CONE_REGISTRY_RESOURCE");
        Check(stream.Length is >0 and <=MaximumBytes,"CONE_REGISTRY_LENGTH");
        byte[] bytes=new byte[checked((int)stream.Length)];stream.ReadExactly(bytes);
        Check(stream.ReadByte()==-1,"CONE_REGISTRY_LENGTH");return Read(bytes);
    }
    internal static IReadOnlyDictionary<string,Reference> Read(ReadOnlyMemory<byte> bytes)
    {
        Check(bytes.Length is >0 and <=MaximumBytes,"CONE_REGISTRY_LENGTH");
        try
        {
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=12});
            var root=doc.RootElement;Object(root,"schemaVersion","references");
            Check(Integer(root.GetProperty("schemaVersion"))==1,"CONE_REGISTRY_SCHEMA");
            var entries=root.GetProperty("references");
            Check(entries.ValueKind==JsonValueKind.Array&&entries.GetArrayLength() is >0 and <=32,"CONE_REGISTRY_COUNT");
            var result=new Dictionary<string,Reference>(StringComparer.Ordinal);var names=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in entries.EnumerateArray())
            {
                Object(entry,"file","sourceSha256","sourceBytes","root","family","apex","axis","seam","semiAngleRadians","h0Mm","h1Mm","faces");
                string file=String(entry.GetProperty("file")),hash=String(entry.GetProperty("sourceSha256")),rootId=String(entry.GetProperty("root"));
                int size=Integer(entry.GetProperty("sourceBytes"));
                Check(file.Length is >5 and <=80&&file.EndsWith(".step",StringComparison.Ordinal)&&
                    file.All(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.')&&
                    !file.Contains("..",StringComparison.Ordinal)&&names.Add(file),"CONE_REGISTRY_FILE");
                Check(hash.Length==64&&hash.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F')&&size is >0 and <=1048576,"CONE_REGISTRY_HASH");
                Check(Id(rootId)&&String(entry.GetProperty("family"))=="positive-quarter-frustum","CONE_REGISTRY_FAMILY");
                var apex=Vector(entry.GetProperty("apex"));var n=Vector(entry.GetProperty("axis"));var u=Vector(entry.GetProperty("seam"));
                Check(Math.Abs(Dot(n,n)-1)<=1e-10&&Math.Abs(Dot(u,u)-1)<=1e-10&&Math.Abs(Dot(n,u))<=1e-10,"CONE_REGISTRY_FRAME");
                double alpha=Number(entry.GetProperty("semiAngleRadians")),h0=Number(entry.GetProperty("h0Mm")),h1=Number(entry.GetProperty("h1Mm"));
                Check(alpha>0&&alpha<Math.PI/2&&h0>1e-8&&h1>h0+1e-8&&h1<=1e6&&
                    h0*Math.Tan(alpha)>1e-8&&h1*Math.Tan(alpha)<=1e6,"CONE_REGISTRY_DIMENSION");
                var faces=entry.GetProperty("faces");
                Check(faces.ValueKind==JsonValueKind.Array&&faces.GetArrayLength()==5,"CONE_REGISTRY_FACES");
                string[] roles={"lateral","bottom","top","radial0","radial90"};
                var ordered=new List<Face>();var ids=new HashSet<string>(StringComparer.Ordinal);
                foreach(var face in faces.EnumerateArray())
                {
                    Object(face,"role","sourceId");
                    string role=String(face.GetProperty("role")),id=String(face.GetProperty("sourceId"));
                    Check(role==roles[ordered.Count]&&Id(id)&&id!=rootId&&ids.Add(id),"CONE_REGISTRY_FACE");
                    ordered.Add(new(role,id));
                }
                Check(result.TryAdd(hash,new(file,hash,size,rootId,apex,n,u,alpha,h0,h1,ordered.AsReadOnly())),"CONE_REGISTRY_DUPLICATE");
            }
            return new ReadOnlyDictionary<string,Reference>(result);
        }
        catch(JsonException e){throw new InvalidDataException("CONE_REGISTRY_JSON",e);}
    }
    private static void Object(JsonElement value,params string[] fields)
    {
        Check(value.ValueKind==JsonValueKind.Object,"CONE_REGISTRY_OBJECT");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var property in value.EnumerateObject())Check(fields.Contains(property.Name,StringComparer.Ordinal)&&seen.Add(property.Name),"CONE_REGISTRY_FIELD");
        Check(seen.Count==fields.Length,"CONE_REGISTRY_FIELD");
    }
    private static string String(JsonElement e){Check(e.ValueKind==JsonValueKind.String,"CONE_REGISTRY_TYPE");return e.GetString()!;}
    private static int Integer(JsonElement e)
    {if(e.ValueKind!=JsonValueKind.Number||!e.TryGetInt32(out int n))throw new InvalidDataException("CONE_REGISTRY_TYPE");return n;}
    private static double Number(JsonElement e)
    {if(e.ValueKind!=JsonValueKind.Number||!e.TryGetDouble(out double n)||!double.IsFinite(n))throw new InvalidDataException("CONE_REGISTRY_NUMBER");return n;}
    private static MeshPoint Vector(JsonElement e)
    {
        Check(e.ValueKind==JsonValueKind.Array&&e.GetArrayLength()==3,"CONE_REGISTRY_VECTOR");
        var c=e.EnumerateArray().Select(Number).ToArray();Check(c.All(x=>Math.Abs(x)<=1e6),"CONE_REGISTRY_VECTOR");return new(c[0],c[1],c[2]);
    }
    private static bool Id(string s)=>s.Length is >=2 and <=10&&s[0]=='#'&&s[1] is >= '1' and <= '9'&&s.Skip(2).All(c=>c is >= '0' and <= '9');
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
}
