using System;
using MPC.Mesh.Contract;

namespace MPC.Viewer.Rendering;

// Presentation-only arithmetic candidate. Both eye and geometry use the same
// origin, with no large Float32 model translation. Look and up are directions,
// not world points; their components are not shifted. No projection/GPU claim.
internal static class RegionalCameraFrame
{
    internal static MeshPoint LocalEye(SingleRegionPositionCandidate candidate, MeshPoint worldEye)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var o = candidate.Plan.Regions[0].Origin;
        var local = new MeshPoint(worldEye.X-o.X,worldEye.Y-o.Y,worldEye.Z-o.Z);
        if (!double.IsFinite(local.X) || !double.IsFinite(local.Y) || !double.IsFinite(local.Z))
            throw new InvalidOperationException("REGION_CAMERA_POSITION");
        return local;
    }
}
