using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Contract;
using MPC.Viewer;
using Point3D=System.Windows.Media.Media3D.Point3D;
using Vector3D=System.Windows.Media.Media3D.Vector3D;

namespace MPC.Viewer.Worker.Integration.Probe;

// Real ViewerWindow, explicit diagnostic opt-in, synthetic exact planar mesh.
// This does not impersonate STEP or Worker material.
internal static class CameraDepthBindingSmoke
{
    private static MeshSnapshot Plane(double span)
    {
        double h=span/2;
        return new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(-h,-h,0),new(h,-h,0),new(h,h,0),new(-h,h,0)],
            [0,1,2,0,2,3],[new(0,0,1),new(0,0,1),new(0,0,1),new(0,0,1)],[3,3],
            new MeshProvenance("probe.flat","1",MeshNormalPolicy.Flat,MeshSurfaceDeviationPolicy.PlanarNotApplicable));
    }

    private static void Require(bool condition,string label)
    {
        if(!condition) throw new InvalidOperationException("CP01_DEPTH_BINDING_"+label);
    }

    internal static int Run()
    {
        var app=new System.Windows.Application();
        using var effects=new DefaultEffectsManager();
        var camera=new PerspectiveCamera
        {
            Position=new Point3D(4,3,5),LookDirection=new Vector3D(-4,-3,-5),
            UpDirection=new Vector3D(0,0,1),FieldOfView=45
        };
        using var viewport=new Viewport3DX
        {
            EffectsManager=effects,Camera=camera,ModelUpDirection=new Vector3D(0,0,1),
            BackgroundColor=Colors.WhiteSmoke,EnableSwapChainRendering=false,
            ShowViewCube=false,ShowCoordinateSystem=false,ShowTriangleCountInfo=true
        };
        int reads=0,admissions=0,publications=0,frames=0,checkpoints=0;
        var window=ViewerWindow.WithWorkerReader(viewport,(_,_)=>{reads++;throw new InvalidOperationException("UNEXPECTED_READ");},
            ()=>admissions++,()=>publications++,probeCameraDepth:true);
        bool complete=false,closed=false,failed=false;
        window.Closed+=(_,_)=>closed=true;
        viewport.OnRendered+=(_,_)=>Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred+=(_,e)=>{failed=true;e.Handled=true;};
        window.Loaded+=async (_,_) =>
        {
            try
            {
                await IntegrationProgram.WaitUntil(()=>viewport.RenderHost?.Device is not null);
                var mesh=Plane(5000);
                window.ShowMesh(mesh,"synthetic-v1-depth-5000");
                var model=viewport.Items.OfType<MeshGeometryModel3D>().Single();
                var geometry=model.Geometry;
                Require(geometry is not null,"GEOMETRY");
                double aspect=viewport.ActualHeight>0?viewport.ActualWidth/viewport.ActualHeight:1;
                double distance=Math.Sqrt(2)*2500*3.5/Math.Max(0.1,Math.Min(1,aspect));
                double baselineNear=distance/1000,baselineFar=distance*10;
                async Task VerifyFrame(string label)
                {
                    var direction=camera.LookDirection;direction.Normalize();
                    foreach(var point in mesh.Positions)
                    {
                        var delta=new Vector3D(point.X-camera.Position.X,point.Y-camera.Position.Y,point.Z-camera.Position.Z);
                        double depth=Vector3D.DotProduct(delta,direction);
                        Require(camera.NearPlaneDistance<depth&&depth<camera.FarPlaneDistance,"CONTAINMENT_"+label);
                    }
                    int before=Volatile.Read(ref frames);
                    viewport.RenderHost?.InvalidateRender();
                    await IntegrationProgram.WaitUntil(()=>
                    {
                        viewport.RenderHost?.InvalidateRender();
                        return Volatile.Read(ref frames)>=before+2&&viewport.RenderHost?.RenderStatistics?.NumTriangles==2&&window.IsMeshRenderable;
                    });
                    Require(!failed&&ReferenceEquals(geometry,model.Geometry)&&window.LastSourceFingerprint=="synthetic-v1-depth-5000"&&
                        reads==0&&admissions==1&&publications==1,"IDENTITY_"+label);
                    checkpoints++;
                    Console.WriteLine(FormattableString.Invariant($"CP01_DEPTH_BINDING_FRAME label={label} near={camera.NearPlaneDistance:R} far={camera.FarPlaneDistance:R} frames={Volatile.Read(ref frames)}"));
                }
                Require(camera.NearPlaneDistance>baselineNear,"FIT_TIGHT");
                await VerifyFrame("fit");
                camera.UpDirection=new Vector3D(0,1,0);
                camera.Position=new Point3D(0,0,10000);camera.LookDirection=new Vector3D(0,0,-10000);
                await VerifyFrame("top");
                camera.Position=new Point3D(500,0,10000);
                await VerifyFrame("pan");
                double oldNear=camera.NearPlaneDistance;
                camera.Position=new Point3D(0,0,1250);camera.LookDirection=new Vector3D(0,0,-1250);
                Require(camera.NearPlaneDistance<oldNear,"ZOOM_CHANGED");
                await VerifyFrame("zoom");
                camera.Position=new Point3D(5000,5000,5000);camera.LookDirection=new Vector3D(-5000,-5000,-5000);
                camera.UpDirection=new Vector3D(0,0,1);
                await VerifyFrame("orbit");
                camera.UpDirection=new Vector3D(0,1,0);
                camera.Position=new Point3D(0,0,0);camera.LookDirection=new Vector3D(0,0,-1);
                Require(Math.Abs(camera.NearPlaneDistance-baselineNear)<1e-7&&
                    Math.Abs(camera.FarPlaneDistance-baselineFar)<1e-5,"LEGACY_INSIDE_FALLBACK");
                camera.Position=new Point3D(0,0,10000);camera.LookDirection=new Vector3D(0,0,-10000);
                await VerifyFrame("recovered");
                window.ClearMesh();
                double clearNear=camera.NearPlaneDistance,clearFar=camera.FarPlaneDistance;
                camera.Position=new Point3D(0,0,1000);camera.LookDirection=new Vector3D(0,0,-1000);
                Require(camera.NearPlaneDistance==clearNear&&camera.FarPlaneDistance==clearFar&&!window.IsMeshVisible,"DETACHED_CLEAR");
                var replacement=Plane(100);
                window.ShowMesh(replacement,"synthetic-v1-depth-100");
                Require(window.IsMeshVisible&&window.LastSourceFingerprint=="synthetic-v1-depth-100"&&
                    !ReferenceEquals(geometry,model.Geometry)&&admissions==2&&publications==2&&reads==0,"REPLACEMENT");
                var newGeometry=model.Geometry;
                camera.Position=new Point3D(0,0,100);camera.LookDirection=new Vector3D(0,0,-100);
                Require(camera.NearPlaneDistance>49&&camera.NearPlaneDistance<51&&
                    camera.FarPlaneDistance>199&&camera.FarPlaneDistance<201,"REPLACEMENT_DEPTH");
                int last=Volatile.Read(ref frames);
                viewport.RenderHost?.InvalidateRender();
                await IntegrationProgram.WaitUntil(()=>
                {
                    viewport.RenderHost?.InvalidateRender();
                    return Volatile.Read(ref frames)>=last+2&&viewport.RenderHost?.RenderStatistics?.NumTriangles==2&&window.IsMeshRenderable;
                });
                Require(checkpoints==6&&!failed&&ReferenceEquals(newGeometry,model.Geometry),"COMPLETE");
                complete=true;
            }
            catch(Exception e){failed=true;Console.Error.WriteLine(e);}
            finally {window.Close();}
        };
        app.Run(window);
        if(!complete||failed||!closed) return 1;
        double closeNear=camera.NearPlaneDistance,closeFar=camera.FarPlaneDistance;
        camera.Position=new Point3D(0,0,500);camera.LookDirection=new Vector3D(0,0,-500);
        Require(camera.NearPlaneDistance==closeNear&&camera.FarPlaneDistance==closeFar,"DETACHED_CLOSE");
        Console.WriteLine("CP01_DEPTH_BINDING_PASS checkpoints=6 inside_fallback=1 clear_detach=1 reload=1 close_detach=1 reads=0 admissions=2 publications=2");
        return 0;
    }
}
