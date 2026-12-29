using System;
using MPC.Mesh.Contract;

namespace MPC.Mesh.Fixtures;

// Shared synthetic input, compiled into the test harness and isolated viewer.
internal static class ReferenceCube
{
    internal static readonly Guid Revision = new("8b252a01-e110-418b-ae36-25112583244a");
    internal static MeshPoint[] CubePoints() =>
    [
        new(-1, -1, -1), new(1, -1, -1), new(1, 1, -1), new(-1, 1, -1),
        new(-1, -1, 1), new(1, -1, 1), new(1, 1, 1), new(-1, 1, 1)
    ];
    internal static int[] CubeIndices() =>
    [
        0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7,
        0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5,
        2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7
    ];
    internal static int[] CubeFaces() => [0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5];

    internal static MeshSnapshot Create() => new(
        Revision, MeshLengthUnit.UnitlessSynthetic, MeshCoordinateFrame.RightHandedZUp,
        CubePoints(), CubeIndices(), faceIndices: CubeFaces());
}
