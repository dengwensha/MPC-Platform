using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using MPC.Mesh.Contract;

namespace MPC.StepMesh.Evidence;

// Experiment-only ordered mesh fingerprint, NOT a general shape-equivalence
// or persistent CAD identity. Revision, source hash and face GUIDs are excluded.
// Version 1: BinaryWriter little-endian Int32/counts and IEEE754 Double,
// length-prefixed UTF8 domain, unit/frame enum values, then ordered buffers.
// Signed zero is normalized; all other finite double values retain their bits.
internal static class StepMeshContentFingerprint
{
    internal const int Version = 1;

    internal static string Compute(MeshSnapshot mesh)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("MPC.OrderedMeshContent");
            writer.Write(Version);
            writer.Write((int)mesh.Unit);
            writer.Write((int)mesh.Frame);
            WritePoints(writer, mesh.Positions);
            WriteIntegers(writer, mesh.TriangleIndices);
            WritePoints(writer, mesh.Normals);
            WriteIntegers(writer, mesh.FaceIndices);
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    private static void WritePoints(BinaryWriter writer, IReadOnlyList<MeshPoint> points)
    {
        writer.Write(points.Count);
        foreach (var p in points)
        {
            writer.Write(p.X == 0d ? 0d : p.X);
            writer.Write(p.Y == 0d ? 0d : p.Y);
            writer.Write(p.Z == 0d ? 0d : p.Z);
        }
    }

    private static void WriteIntegers(BinaryWriter writer, IReadOnlyList<int> values)
    {
        writer.Write(values.Count);
        foreach (int value in values)
            writer.Write(value);
    }
}
