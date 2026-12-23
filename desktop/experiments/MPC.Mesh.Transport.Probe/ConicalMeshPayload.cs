using System.Buffers.Binary;
using System.Security.Cryptography;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;

// Operation 4 / MPC4 is distinct from cylinder/sphere MPM3. Five face ordinals
// are the embedded reference's ordered roles. No constant-radius inspection or
// producer quality declaration is carried; independent parent audit is mandatory.
internal static class ConicalMeshPayload
{
    private const int Magic=0x3443504D;
    internal sealed record Decoded(MeshSnapshot Mesh,string ContentSha256,string[] SourceByOrdinal);
    internal static byte[] Encode(ExpectedParametricMeshRequest request,MeshSnapshot mesh)
    {
        Check(request.Operation==4&&ReviewedConicalReferences.Find(request.SourceSha256) is not null,"CONE_WIRE_OPERATION");
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&mesh.Provenance is null&&
            mesh.Normals.Count==mesh.Positions.Count&&mesh.FaceIndices.Count==mesh.TriangleCount&&
            mesh.FaceIndices.All(x=>x>=0&&x<5)&&mesh.FaceIndices.Distinct().Count()==5,"CONE_WIRE_MESH");
        long length=104L+48L*mesh.Positions.Count+16L*mesh.TriangleCount;
        Check(length<=request.MaxPayloadBytes,"CONE_WIRE_LENGTH");
        using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
        w.Write(Magic);w.Write(1);w.Write(MeshSnapshot.FormatVersion);w.Write(StepMeshContentFingerprint.Version);
        w.Write(SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(request)));
        w.Write(mesh.Revision.ToByteArray());w.Write(Convert.FromHexString(StepMeshContentFingerprint.Compute(mesh)));
        w.Write(mesh.Positions.Count);w.Write(mesh.TriangleCount);
        foreach(var a in new[]{mesh.Positions,mesh.Normals})foreach(var p in a){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
        foreach(int i in mesh.TriangleIndices)w.Write(i);
        foreach(int i in mesh.FaceIndices)w.Write(i);
        w.Flush();Check(stream.Length==length,"CONE_WIRE_LENGTH");return stream.ToArray();
    }
    internal static Decoded Decode(VerifiedParametricOpaquePayload packet,ExpectedParametricMeshRequest expected)
    {
        var r=ReviewedConicalReferences.Find(expected.SourceSha256);
        Check(expected.Operation==4&&r is not null&&ReferenceEquals(packet.Request,expected),"CONE_WIRE_OPERATION");
        byte[] b=packet.Bytes;
        Check(b.Length>=104&&b.Length<=expected.MaxPayloadBytes,"CONE_WIRE_LENGTH");
        int at=0;
        int Int(){int a=BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at,4));at+=4;return a;}
        double Double(){double a=BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(at,8)));at+=8;return a;}
        Check(Int()==Magic&&Int()==1&&Int()==MeshSnapshot.FormatVersion&&Int()==StepMeshContentFingerprint.Version,"CONE_WIRE_VERSION");
        Check(b.AsSpan(at,32).SequenceEqual(SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(expected))),"CONE_WIRE_REQUEST");at+=32;
        Guid revision=new(b.AsSpan(at,16));at+=16;
        string hash=Convert.ToHexString(b.AsSpan(at,32));at+=32;
        int n=Int(),t=Int();
        Check(revision!=Guid.Empty&&n>=3&&n<=MeshSnapshot.MaxPositions&&t>=5&&t<=MeshSnapshot.MaxTriangles&&104L+48L*n+16L*t==b.Length,"CONE_WIRE_COUNTS");
        var positions=new MeshPoint[n];var normals=new MeshPoint[n];var indices=new int[t*3];var faces=new int[t];
        foreach(var a in new[]{positions,normals})for(int i=0;i<a.Length;i++)a[i]=new(Double(),Double(),Double());
        for(int i=0;i<indices.Length;i++)indices[i]=Int();
        for(int i=0;i<faces.Length;i++)faces[i]=Int();
        Check(at==b.Length&&faces.All(i=>i>=0&&i<5)&&faces.Distinct().Count()==5,"CONE_WIRE_FACES");
        MeshSnapshot mesh;
        try{mesh=new(revision,MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,positions,indices,normals,faces);}
        catch(ArgumentException){throw new InvalidDataException("CONE_WIRE_MESH");}
        Check(StepMeshContentFingerprint.Compute(mesh)==hash,"CONE_WIRE_CONTENT");
        return new(mesh,hash,r!.Faces.Select(f=>f.SourceId).ToArray());
    }
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
}
