using System;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace MPC.Mesh.Contract;

// Separate from legacy MeshProvenance schema 1 and ordered mesh identity.
// Current headless circular-section domain; not a manufacturing declaration.
public sealed class ParametricMeshProfile
{
    public const int SchemaVersion = 2;
    private const int AbsentLength = 25;
    private const int ExplicitLength = 33;

    public double MinimumMachinableRadiusMillimetres { get; }
    public double MaximumChordDeviationMillimetres { get; }
    public double? MaximumFacetNormalDeviationRadians { get; }
    public string ProfileSha256 { get; }

    public ParametricMeshProfile(double minimumMachinableRadiusMillimetres,
        double maximumChordDeviationMillimetres,double? maximumFacetNormalDeviationRadians=null)
    {
        Require(Positive(minimumMachinableRadiusMillimetres),"MESH_PROFILE_RADIUS");
        Require(Positive(maximumChordDeviationMillimetres),"MESH_PROFILE_CHORD");
        if(maximumFacetNormalDeviationRadians is double angle)
            Require(Positive(angle)&&angle<Math.PI/2,"MESH_PROFILE_ANGLE");
        MinimumMachinableRadiusMillimetres=minimumMachinableRadiusMillimetres;
        MaximumChordDeviationMillimetres=maximumChordDeviationMillimetres;
        MaximumFacetNormalDeviationRadians=maximumFacetNormalDeviationRadians;
        ProfileSha256=Convert.ToHexString(SHA256.HashData(EncodeCanonical()));
    }

    // Canonical profile identity (not transport schema): ASCII MPCP, Int32
    // schema LE, two IEEE754 binary64 LE values in mm, one presence byte,
    // then a binary64 LE angle in radians if present. Exactly 25 or 33 bytes.
    // No alternative encodings, no signed-zero normalization (zero is invalid).
    public byte[] EncodeCanonical()
    {
        var bytes=new byte[MaximumFacetNormalDeviationRadians.HasValue?ExplicitLength:AbsentLength];
        "MPCP"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4),SchemaVersion);
        WriteDouble(bytes.AsSpan(8),MinimumMachinableRadiusMillimetres);
        WriteDouble(bytes.AsSpan(16),MaximumChordDeviationMillimetres);
        if(MaximumFacetNormalDeviationRadians is double angle)
        {
            bytes[24]=1;
            WriteDouble(bytes.AsSpan(25),angle);
        }
        return bytes;
    }

    public static ParametricMeshProfile DecodeCanonical(ReadOnlySpan<byte> bytes)
    {
        Require(bytes.Length is AbsentLength or ExplicitLength,"MESH_PROFILE_LENGTH");
        Require(bytes[..4].SequenceEqual("MPCP"u8),"MESH_PROFILE_DOMAIN");
        Require(BinaryPrimitives.ReadInt32LittleEndian(bytes[4..])==SchemaVersion,"MESH_PROFILE_VERSION");
        byte present=bytes[24];
        Require((present==0&&bytes.Length==AbsentLength)||
            (present==1&&bytes.Length==ExplicitLength),"MESH_PROFILE_PRESENCE");
        return new(ReadDouble(bytes[8..]),ReadDouble(bytes[16..]),
            present==1?ReadDouble(bytes[25..]):null);
    }

    // The caller supplies the trusted expected profile. Compare actual values
    // (finite positive values have unique binary64 representation), not an
    // externally supplied digest. Identity is not authentication.
    public bool Matches(ParametricMeshProfile? expected) =>
        expected is not null&&
        MinimumMachinableRadiusMillimetres==expected.MinimumMachinableRadiusMillimetres&&
        MaximumChordDeviationMillimetres==expected.MaximumChordDeviationMillimetres&&
        MaximumFacetNormalDeviationRadians==expected.MaximumFacetNormalDeviationRadians;

    private static bool Positive(double value)=>double.IsFinite(value)&&value>0;
    private static void Require(bool condition,string code)
    {
        if(!condition)throw new ArgumentException(code);
    }
    private static void WriteDouble(Span<byte> bytes,double value)=>
        BinaryPrimitives.WriteInt64LittleEndian(bytes,BitConverter.DoubleToInt64Bits(value));
    private static double ReadDouble(ReadOnlySpan<byte> bytes)=>
        BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(bytes));
}
