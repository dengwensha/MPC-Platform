using System.Collections.ObjectModel;
using System.Text.Json;
using MPC.Mesh.Contract;

// Reviewed prototype reference data only. No STEP admission, producer call,
// tolerance selection, or product provenance. Consumers must separately compare
// caller-captured source bytes and independent geometry to a selected record.
internal static class ReviewedCylinderReferences
{
    internal const string ResourceName="MPC.ReviewedCylinderReferences.v1.json";
    internal const int MaximumBytes=32768;
    internal sealed record Face(string Role,string SourceId,double AnalyticAreaMm2);
    internal sealed record Reference(string SourceSha256,string Root,string Producer,
        MeshPoint Origin,MeshPoint Axis,MeshPoint Seam,double RadiusMm,double HeightMm,
        IReadOnlyList<Face> Faces);

    private static readonly Lazy<IReadOnlyDictionary<string,Reference>> Registry=new(LoadEmbedded);
    internal static Reference? Find(string sourceSha256)=>Registry.Value.TryGetValue(sourceSha256,out var reference)?reference:null;

    internal static IReadOnlyDictionary<string,Reference> LoadEmbedded()
    {
        using var stream=typeof(ReviewedCylinderReferences).Assembly.GetManifestResourceStream(ResourceName)
            ??throw new InvalidDataException("REFERENCE_MANIFEST_RESOURCE");
        Check(stream.Length is >0 and <=MaximumBytes,"REFERENCE_MANIFEST_LENGTH");
        var bytes=new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        Check(stream.ReadByte()==-1,"REFERENCE_MANIFEST_LENGTH");
        return Read(bytes);
    }

    internal static IReadOnlyDictionary<string,Reference> Read(ReadOnlyMemory<byte> bytes)
    {
        Check(bytes.Length is >0 and <=MaximumBytes,"REFERENCE_MANIFEST_LENGTH");
        try
        {
            using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=12});
            var root=doc.RootElement;
            Object(root,"schemaVersion","references");
            Check(Integer(root.GetProperty("schemaVersion"))==1,"REFERENCE_MANIFEST_SCHEMA");
            var entries=root.GetProperty("references");
            Check(entries.ValueKind==JsonValueKind.Array&&entries.GetArrayLength() is >0 and <=32,"REFERENCE_MANIFEST_COUNT");
            var result=new Dictionary<string,Reference>(StringComparer.Ordinal);
            foreach(var entry in entries.EnumerateArray())
            {
                Object(entry,"sourceSha256","root","family","operation","producer","origin","axis","seam","radiusMm","heightMm","faces");
                string source=String(entry.GetProperty("sourceSha256")),rootId=String(entry.GetProperty("root"));
                Check(source.Length==64&&source.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F'),"REFERENCE_MANIFEST_HASH");
                Check(Id(rootId),"REFERENCE_MANIFEST_ID");
                Check(String(entry.GetProperty("family"))=="finite-cylinder-two-halves"&&Integer(entry.GetProperty("operation"))==2,"REFERENCE_MANIFEST_FAMILY");
                string producer=String(entry.GetProperty("producer"));
                Check(producer is "legacy-z" or "oriented","REFERENCE_MANIFEST_PRODUCER");
                var o=Vector(entry.GetProperty("origin"));var n=Vector(entry.GetProperty("axis"));var u=Vector(entry.GetProperty("seam"));
                Check(Math.Abs(Dot(n,n)-1)<=1e-10&&Math.Abs(Dot(u,u)-1)<=1e-10&&Math.Abs(Dot(n,u))<=1e-10,"REFERENCE_MANIFEST_FRAME");
                Check(producer!="legacy-z"||(n==new MeshPoint(0,0,1)&&u==new MeshPoint(1,0,0)),"REFERENCE_MANIFEST_FRAME");
                double r=Number(entry.GetProperty("radiusMm")),h=Number(entry.GetProperty("heightMm"));
                Check(r>1e-8&&r<=1e6&&h>1e-8&&h<=1e6,"REFERENCE_MANIFEST_DIMENSION");
                var faces=entry.GetProperty("faces");
                Check(faces.ValueKind==JsonValueKind.Array&&faces.GetArrayLength()==4,"REFERENCE_MANIFEST_FACES");
                var ordered=new List<Face>();var ids=new HashSet<string>(StringComparer.Ordinal);
                string[] roles={"half0","half1","bottom","top"};
                foreach(var face in faces.EnumerateArray())
                {
                    Object(face,"role","sourceId","analyticAreaMm2");
                    string role=String(face.GetProperty("role")),id=String(face.GetProperty("sourceId"));
                    Check(role==roles[ordered.Count]&&Id(id)&&id!=rootId&&ids.Add(id),"REFERENCE_MANIFEST_FACE");
                    double area=Number(face.GetProperty("analyticAreaMm2"));
                    double expected=ordered.Count<2?Math.PI*r*h:Math.PI*r*r;
                    Check(area>0&&Math.Abs(area-expected)<=1e-12*expected,"REFERENCE_MANIFEST_AREA");
                    ordered.Add(new(role,id,area));
                }
                Check(result.TryAdd(source,new(source,rootId,producer,o,n,u,r,h,ordered.AsReadOnly())),"REFERENCE_MANIFEST_DUPLICATE");
            }
            return new ReadOnlyDictionary<string,Reference>(result);
        }
        catch(JsonException error){throw new InvalidDataException("REFERENCE_MANIFEST_JSON",error);}
    }

    private static void Object(JsonElement value,params string[] fields)
    {
        Check(value.ValueKind==JsonValueKind.Object,"REFERENCE_MANIFEST_OBJECT");
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var property in value.EnumerateObject())
            Check(fields.Contains(property.Name,StringComparer.Ordinal)&&names.Add(property.Name),"REFERENCE_MANIFEST_FIELD");
        Check(names.Count==fields.Length,"REFERENCE_MANIFEST_FIELD");
    }

    private static string String(JsonElement value)
    {
        Check(value.ValueKind==JsonValueKind.String,"REFERENCE_MANIFEST_TYPE");
        return value.GetString()!;
    }

    private static int Integer(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out int number))
            throw new InvalidDataException("REFERENCE_MANIFEST_TYPE");
        return number;
    }

    private static double Number(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Number||!value.TryGetDouble(out double number)||!double.IsFinite(number))
            throw new InvalidDataException("REFERENCE_MANIFEST_NUMBER");
        return number;
    }

    private static MeshPoint Vector(JsonElement value)
    {
        Check(value.ValueKind==JsonValueKind.Array&&value.GetArrayLength()==3,"REFERENCE_MANIFEST_VECTOR");
        var coordinates=value.EnumerateArray().Select(Number).ToArray();
        Check(coordinates.All(x=>Math.Abs(x)<=1e6),"REFERENCE_MANIFEST_VECTOR");
        return new(coordinates[0],coordinates[1],coordinates[2]);
    }

    private static bool Id(string id)=>id.Length is >=2 and <=10&&id[0]=='#'&&
        id[1] is >= '1' and <= '9'&&id.Skip(2).All(c=>c is >= '0' and <= '9');
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
}
