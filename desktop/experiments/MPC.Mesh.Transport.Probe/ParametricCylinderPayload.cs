using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using MPC.Mesh.Contract;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;

// Isolated v2 envelope with version-3 mesh payload (face inspection). The v1 writer/reader and MeshSnapshot
// provenance field are intentionally untouched.
internal sealed record ParametricFaceInspection(string SourceFaceId,double? ActualRadiusMillimetres,bool BelowSelectedMachinableRadius);

internal sealed record DecodedParametricCylinder(MeshSnapshot Mesh,ParametricMeshProvenance Declaration,
    string SourceRoot,IReadOnlyList<StepMeshFaceLink> Faces,string MeshContentSha256,IReadOnlyList<ParametricFaceInspection> Inspection);

internal sealed record DecodedParametricSphere(MeshSnapshot Mesh,ParametricMeshProvenance Declaration,
    string SourceRoot,IReadOnlyList<StepMeshFaceLink> Faces,string MeshContentSha256,IReadOnlyList<ParametricFaceInspection> Inspection);

internal static class ParametricCylinderPayload
{
    private const int Magic=0x334D504D; // MPM3; old payloads are not silently reinterpreted
    private const int Version=3;
    private static readonly UTF8Encoding Utf8=new(false,true);

    public static byte[] Encode(ExpectedParametricMeshRequest request,MeshSnapshot mesh,
        ParametricMeshProvenance declaration,string root,IReadOnlyList<StepMeshFaceLink> faces,StepCanonicalGeometryPreview reference)
        => EncodeCore(request,mesh,declaration,root,faces,reference,false);

    public static byte[] EncodeSphere(ExpectedParametricMeshRequest request,MeshSnapshot mesh,
        ParametricMeshProvenance declaration,string root,IReadOnlyList<StepMeshFaceLink> faces,StepCanonicalGeometryPreview reference)
        => EncodeCore(request,mesh,declaration,root,faces,reference,true);

    private static byte[] EncodeCore(ExpectedParametricMeshRequest request,MeshSnapshot mesh,
        ParametricMeshProvenance declaration,string root,IReadOnlyList<StepMeshFaceLink> faces,StepCanonicalGeometryPreview reference,bool sphere)
    {
        CheckFamily(request,sphere);
        Check(declaration.ProducerId==(sphere?ParametricMeshProvenance.SpherePrototypeProducerId:
            ParametricMeshProvenance.PrototypeProducerId),"V2_MESH_PROVENANCE");
        int maxPositions=sphere?MeshSnapshot.DensePrototypeMaxPositions:MeshSnapshot.MaxPositions;
        int maxTriangles=sphere?MeshSnapshot.DensePrototypeMaxTriangles:MeshSnapshot.MaxTriangles;
        declaration.VerifyExpectedProfile(request.Profile);
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.Provenance is null,"V2_MESH_UNIT");
        Check(mesh.Positions.Count<=maxPositions&&mesh.TriangleCount<=maxTriangles&&
            mesh.Normals.Count==mesh.Positions.Count&&mesh.FaceIndices.Count==mesh.TriangleCount,"V2_MESH_COUNTS");
        Check(faces.Count==(sphere?2:4),"V2_MESH_FACE_COUNT");
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream,Utf8,true);
        w.Write(Magic);w.Write(Version);w.Write(MeshSnapshot.FormatVersion);w.Write(StepMeshContentFingerprint.Version);
        w.Write(SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(request)));
        w.Write(mesh.Revision.ToByteArray());
        w.Write(Convert.FromHexString(StepMeshContentFingerprint.Compute(mesh)));
        w.Write((int)mesh.Unit);w.Write((int)mesh.Frame);
        Text(w,root);w.Write(ParametricMeshProvenance.SchemaVersion);
        Text(w,declaration.ProducerId);Text(w,declaration.ProducerVersion);
        w.Write((int)declaration.NormalPolicy);w.Write((int)declaration.SurfaceDeviationPolicy);
        w.Write(declaration.MaximumChordalDeviationMillimetres);
        var profile=declaration.RequestedProfile.EncodeCanonical();
        w.Write(profile.Length);w.Write(profile);
        Points(w,mesh.Positions);Points(w,mesh.Normals);Ints(w,mesh.TriangleIndices);Ints(w,mesh.FaceIndices);
        w.Write(faces.Count);
        foreach(var f in faces){w.Write(f.Ordinal);w.Write(f.CanonicalFaceId.ToByteArray());Text(w,f.SourceFaceId);}
        Check(root==reference.Root&&reference.Fingerprint==request.SourceSha256,"V2_MESH_INSPECTION_SOURCE");
        foreach(var item in Inspect(reference,faces,request.Profile))
        {
            w.Write(item.ActualRadiusMillimetres??0d);
            w.Write(item.BelowSelectedMachinableRadius?1:0);
        }
        w.Flush();
        Check(stream.Length<=request.MaxPayloadBytes,"V2_MESH_LENGTH");
        return stream.ToArray();
    }

    // Parent supplies expected root and exact source-face IDs from its canonical
    // reference. Envelope integrity is necessary, not sufficient for admission.
    public static DecodedParametricCylinder Decode(VerifiedParametricOpaquePayload packet,
        ExpectedParametricMeshRequest expected,string expectedRoot,IReadOnlyCollection<string> expectedSourceFaces)
    {
        var d=DecodeCore(packet,expected,expectedRoot,expectedSourceFaces,false);
        return new(d.Mesh,d.Declaration,d.SourceRoot,d.Faces,d.MeshContentSha256,d.Inspection);
    }

    public static DecodedParametricSphere DecodeSphere(VerifiedParametricOpaquePayload packet,
        ExpectedParametricMeshRequest expected,string expectedRoot,IReadOnlyCollection<string> expectedSourceFaces)
    {
        var d=DecodeCore(packet,expected,expectedRoot,expectedSourceFaces,true);
        return new(d.Mesh,d.Declaration,d.SourceRoot,d.Faces,d.MeshContentSha256,d.Inspection);
    }

    private static (MeshSnapshot Mesh,ParametricMeshProvenance Declaration,string SourceRoot,
        IReadOnlyList<StepMeshFaceLink> Faces,string MeshContentSha256,IReadOnlyList<ParametricFaceInspection> Inspection) DecodeCore(
        VerifiedParametricOpaquePayload packet,ExpectedParametricMeshRequest expected,string expectedRoot,
        IReadOnlyCollection<string> expectedSourceFaces,bool sphere)
    {
        CheckFamily(expected,sphere);
        int faceCount=sphere?2:4;
        int maxPositions=sphere?MeshSnapshot.DensePrototypeMaxPositions:MeshSnapshot.MaxPositions;
        int maxTriangles=sphere?MeshSnapshot.DensePrototypeMaxTriangles:MeshSnapshot.MaxTriangles;
        Check(ReferenceEquals(packet.Request,expected),"V2_MESH_EXPECTED");
        Check(packet.Bytes.Length>0&&packet.Bytes.Length<=expected.MaxPayloadBytes,"V2_MESH_LENGTH");
        var r=new Cursor(packet.Bytes);
        Check(r.Int()==Magic&&r.Int()==Version&&r.Int()==MeshSnapshot.FormatVersion&&
            r.Int()==StepMeshContentFingerprint.Version,"V2_MESH_VERSION");
        Check(r.Take(32).SequenceEqual(SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(expected))),"V2_MESH_REQUEST");
        Guid revision=new(r.Take(16));Check(revision!=Guid.Empty,"V2_MESH_REVISION");
        string hash=Convert.ToHexString(r.Take(32));
        Check(r.Int()==(int)MeshLengthUnit.Millimetre&&r.Int()==(int)MeshCoordinateFrame.RightHandedZUp,"V2_MESH_UNIT");
        string root=r.Text();Check(root==expectedRoot,"V2_MESH_ROOT");
        Check(r.Int()==ParametricMeshProvenance.SchemaVersion,"V2_MESH_VERSION");
        string producer=r.Text(),version=r.Text();
        Check(r.Int()==(int)MeshNormalPolicy.Smooth&&r.Int()==(int)MeshSurfaceDeviationPolicy.BoundedChordal,"V2_MESH_POLICY");
        double chord=r.Double();
        int n=r.Int();Check(n is 25 or 33,"V2_MESH_PROFILE_LENGTH");
        ParametricMeshProvenance declaration;
        try
        {
            var profile=ParametricMeshProfile.DecodeCanonical(r.Take(n));
            declaration=sphere?ParametricMeshProvenance.CreateSphere(producer,version,profile,chord):new(producer,version,profile,chord);
        }
        catch(ArgumentException){throw new InvalidDataException("V2_MESH_PROVENANCE");}
        Check(declaration.RequestedProfile.Matches(expected.Profile),"V2_MESH_PROFILE_MISMATCH");
        var positions=r.Points(3,maxPositions);
        var normals=r.Points(positions.Length,positions.Length);
        var indices=r.Ints(3,maxTriangles*3,3);
        var associations=r.Ints(indices.Length/3,indices.Length/3);
        Check(r.Int()==faceCount&&expectedSourceFaces.Count==faceCount,"V2_MESH_FACE_COUNT");
        var faces=new StepMeshFaceLink[faceCount];
        var canonicalIds=new HashSet<Guid>();var sourceIds=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<faces.Length;i++)
        {
            int ordinal=r.Int();Guid id=new(r.Take(16));string source=r.Text();
            Check(ordinal==i&&id!=Guid.Empty&&canonicalIds.Add(id)&&sourceIds.Add(source),"V2_MESH_FACE_ID");
            faces[i]=new(ordinal,id,source);
        }
        var inspection=new ParametricFaceInspection[faceCount];
        for(int i=0;i<faceCount;i++)
        {
            double value=r.Double();int flag=r.Int();
            Check(double.IsFinite(value)&&value>=0&&(flag is 0 or 1)&&
                (flag==1)==(value>0&&value<expected.Profile.MinimumMachinableRadiusMillimetres),"V2_MESH_INSPECTION");
            inspection[i]=new(faces[i].SourceFaceId,value==0?null:value,flag==1);
        }
        Check(r.Remaining==0,"V2_MESH_TRAILING");
        Check(sourceIds.SetEquals(expectedSourceFaces),"V2_MESH_SOURCE_FACES");
        Check(associations.All(x=>x>=0&&x<faceCount)&&associations.Distinct().Count()==faceCount,"V2_MESH_COVERAGE");
        MeshSnapshot mesh;
        try{mesh=sphere?MeshSnapshot.CreateDensePrototype(revision,MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            positions,indices,normals,associations):new(revision,MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            positions,indices,normals,associations);}
        catch(ArgumentException){throw new InvalidDataException("V2_MESH_INVALID");}
        Check(StepMeshContentFingerprint.Compute(mesh)==hash,"V2_MESH_CONTENT_HASH");
        return (mesh,declaration,root,Array.AsReadOnly(faces),hash,Array.AsReadOnly(inspection));
    }

    // Independent of tessellation and producer provenance; derive only from canonical face surfaces.
    internal static ParametricFaceInspection[] Inspect(StepCanonicalGeometryPreview reference,
        IReadOnlyList<StepMeshFaceLink> faces,ParametricMeshProfile profile)
    {
        return faces.Select(f =>
        {
            double? radius=reference.SourceFaces[f.SourceFaceId].Surface switch
            {
                Cylinder3D cylinder=>cylinder.Radius,
                Sphere3D sphere=>sphere.Radius,
                Plane3D=>null,
                _=>throw new InvalidDataException("V2_MESH_INSPECTION_SURFACE")
            };
            Check(radius is null||(double.IsFinite(radius.Value)&&radius.Value>0),"V2_MESH_INSPECTION_RADIUS");
            return new ParametricFaceInspection(f.SourceFaceId,radius,
                radius.HasValue&&radius.Value<profile.MinimumMachinableRadiusMillimetres);
        }).ToArray();
    }

    internal static void VerifyInspection(StepCanonicalGeometryPreview reference,
        IReadOnlyList<StepMeshFaceLink> faces,ParametricMeshProfile profile,IReadOnlyList<ParametricFaceInspection> actual)
        => Check(actual.SequenceEqual(Inspect(reference,faces,profile)),"V2_MESH_INSPECTION_REFERENCE");

    private static void CheckFamily(ExpectedParametricMeshRequest request,bool sphere)
    {
        Check(request.Operation==(sphere?3:2),"V2_MESH_OPERATION");
        if(sphere)Check(request.SourceSha256==StepMeshPreviewService.ReviewedSphereSourceFingerprint,"V2_MESH_SPHERE_SOURCE");
    }

    private static void Text(BinaryWriter w,string s)
    {
        byte[] bytes=Utf8.GetBytes(s);Check(bytes.Length is >0 and <=64&&!s.Any(char.IsControl)&&!string.IsNullOrWhiteSpace(s),"V2_MESH_TEXT");
        w.Write(bytes.Length);w.Write(bytes);
    }
    private static void Points(BinaryWriter w,IReadOnlyList<MeshPoint> a)
    {
        w.Write(a.Count);foreach(var p in a){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
    }
    private static void Ints(BinaryWriter w,IReadOnlyList<int> a)
    {
        w.Write(a.Count);foreach(int x in a)w.Write(x);
    }
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}

    private ref struct Cursor
    {
        private ReadOnlySpan<byte> rest;
        public Cursor(ReadOnlySpan<byte> bytes)=>rest=bytes;
        public int Remaining=>rest.Length;
        public ReadOnlySpan<byte> Take(int n)
        {
            Check(n>=0&&n<=rest.Length,"V2_MESH_TRUNCATED");
            var part=rest[..n];rest=rest[n..];return part;
        }
        public int Int()=>BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public double Double()=>BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(Take(8)));
        public string Text()
        {
            int len=Int();Check(len is >0 and <=64,"V2_MESH_TEXT");
            string s;try{s=Utf8.GetString(Take(len));}
            catch(DecoderFallbackException){throw new InvalidDataException("V2_MESH_TEXT");}
            Check(!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl),"V2_MESH_TEXT");return s;
        }
        private int Count(int min,int max,int width,int multiple=1)
        {
            int count=Int();Check(count>=min&&count<=max&&count%multiple==0,"V2_MESH_COUNTS");
            Check((long)count*width<=rest.Length,"V2_MESH_TRUNCATED");return count;
        }
        public MeshPoint[] Points(int min,int max)
        {
            var a=new MeshPoint[Count(min,max,24)];for(int i=0;i<a.Length;i++)a[i]=new(Double(),Double(),Double());return a;
        }
        public int[] Ints(int min,int max,int multiple=1)
        {
            var a=new int[Count(min,max,4,multiple)];for(int i=0;i<a.Length;i++)a[i]=Int();return a;
        }
    }
}
