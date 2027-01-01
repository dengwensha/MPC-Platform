using System;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Contract;
using RenderGeometry=HelixToolkit.SharpDX.MeshGeometry3D;

namespace MPC.Viewer.Rendering;

// Opt-in prototype binding, one actual published geometry and one camera.
// No geometry work on camera changes; restore legacy fit planes on an
// uncertified view or detach. That fallback is not a clipping guarantee.
internal sealed class CameraDepthBinding : IDisposable
{
    private readonly PerspectiveCamera camera;
    private readonly MeshBounds bounds;
    private readonly double baselineNear,baselineFar;
    private bool updating,disposed;

    internal static MeshBounds RenderBounds(RenderGeometry geometry)
    {
        var positions=geometry.Positions;
        if(positions is null||positions.Count==0)
            throw new InvalidOperationException("VIEWER_DEPTH_EMPTY_BOUNDS");
        var first=positions[0];
        MeshPoint min=new(first.X,first.Y,first.Z),max=min;
        foreach(var point in positions)
        {
            min=new(Math.Min(min.X,point.X),Math.Min(min.Y,point.Y),Math.Min(min.Z,point.Z));
            max=new(Math.Max(max.X,point.X),Math.Max(max.Y,point.Y),Math.Max(max.Z,point.Z));
        }
        return new(min,max);
    }

    internal CameraDepthBinding(PerspectiveCamera camera,RenderGeometry geometry,MeshBounds? renderBounds=null)
    {
        this.camera=camera;
        bounds=renderBounds??RenderBounds(geometry);
        baselineNear=camera.NearPlaneDistance;baselineFar=camera.FarPlaneDistance;
        camera.Changed+=OnCameraChanged;
        try { Refresh(); }
        catch { camera.Changed-=OnCameraChanged; throw; }
    }

    private void OnCameraChanged(object? sender,EventArgs e)=>Refresh();

    private void Refresh()
    {
        if(disposed||updating) return;
        updating=true;
        try
        {
            var eye=camera.Position;var look=camera.LookDirection;
            bool valid=CameraDepthRangeCandidate.TryCreate(bounds,new(eye.X,eye.Y,eye.Z),
                new(look.X,look.Y,look.Z),out var range);
            SetPlanes(valid?range.Near:baselineNear,valid?range.Far:baselineFar);
        }
        finally { updating=false; }
    }

    private void SetPlanes(double near,double far)
    {
        if(near>=camera.FarPlaneDistance&&camera.FarPlaneDistance!=far)
            camera.FarPlaneDistance=far;
        if(camera.NearPlaneDistance!=near) camera.NearPlaneDistance=near;
        if(camera.FarPlaneDistance!=far) camera.FarPlaneDistance=far;
    }

    public void Dispose()
    {
        if(disposed) return;
        disposed=true;
        camera.Changed-=OnCameraChanged;
        SetPlanes(baselineNear,baselineFar);
    }
}
