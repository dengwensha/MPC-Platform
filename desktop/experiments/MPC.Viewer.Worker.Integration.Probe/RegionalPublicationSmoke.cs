using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Contract;
using MPC.Renderer.Probe;
using MPC.Viewer;
using MPC.Viewer.Presentation;
using Point3D=System.Windows.Media.Media3D.Point3D;
using Vector3D=System.Windows.Media.Media3D.Vector3D;
using RenderGeometry=HelixToolkit.SharpDX.MeshGeometry3D;

namespace MPC.Viewer.Worker.Integration.Probe;

// Real Viewer publication gate, synthetic reader only, no physical GPU or STEP claim.
internal static class RegionalPublicationSmoke
{
    private static MeshSnapshot Plane(double span,double origin,bool bad=false)
    {
        double h=span/2;
        return new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(origin-h,origin-h,origin),new(origin+h,origin-h,origin),
             new(origin+h-(bad?1.0/32768:0),origin+h,origin),new(origin-h,origin+h,origin)],
            [0,1,2,0,2,3],[new(0,0,1),new(0,0,1),new(0,0,1),new(0,0,1)],[3,3],
            new MeshProvenance("probe.flat","1",MeshNormalPolicy.Flat,MeshSurfaceDeviationPolicy.PlanarNotApplicable));
    }

    private static void Require(bool ok,string label)
    {
        if(!ok) throw new InvalidOperationException("CP01_REGIONAL_PUBLICATION_"+label);
    }

    internal static int Run(bool manual=false,bool autoCloseManual=false)
    {
        const double origin=10000+1.0/65536;
        var first=Plane(5000,origin);
        var bad=Plane(5000,origin,true);
        var second=Plane(100,-origin);
        bool legacyRejected=false;
        try { _=NeutralMeshAdapter.Convert(first,out _); }
        catch(InvalidOperationException e) when(e.Message=="STEP_ADAPTER_PRECISION"){legacyRejected=true;}
        Require(legacyRejected,"LEGACY_NEGATIVE");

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
        int reads=0,admissions=0,publications=0,frames=0;
        var window=ViewerWindow.WithWorkerReader(viewport,(path,token)=>
        {
            token.ThrowIfCancellationRequested();
            Interlocked.Increment(ref reads);
            return new ViewerLoadResult(path switch
            {
                "first"=>first,"bad"=>bad,"second"=>second,_=>throw new InvalidOperationException("UNEXPECTED_READ")
            },path,null);
        },()=>admissions++,()=>publications++,probeCameraDepth:true,probeRegionalFrame:true);
        bool complete=false,failed=false,closed=false;
        window.Closed+=(_,_)=>closed=true;
        viewport.OnRendered+=(_,_)=>Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred+=(_,e)=>{failed=true;e.Handled=true;};
        window.Loaded+=async (_,_) =>
        {
            try
            {
                await IntegrationProgram.WaitUntil(()=>viewport.RenderHost?.Device is not null);
                window.ViewModel.UpdateState(ViewerState.Ready);
                Console.WriteLine($"CP01_REGIONAL_PLANE_ENV driver={effects.DriverType} runtime={Environment.Version}");
                var model=viewport.Items.OfType<MeshGeometryModel3D>().Single();
                async Task Observe(string label,MeshSnapshot source,double center,double span,
                    RenderGeometry? expectedGeometry=null)
                {
                    var candidate=window.PublishedRegionalCandidate??throw new InvalidOperationException("NO_REGION");
                    var geometry=model.Geometry as RenderGeometry??throw new InvalidOperationException("NO_GEOMETRY");
                    var positions=geometry.Positions??throw new InvalidOperationException("NO_POSITIONS");
                    var indices=geometry.Indices??throw new InvalidOperationException("NO_INDICES");
                    var normals=geometry.Normals??throw new InvalidOperationException("NO_NORMALS");
                    Require(ReferenceEquals(candidate.Plan.Source,source)&&candidate.Plan.Regions.Count==1&&
                        candidate.Plan.Regions[0].Origin==new MeshPoint(center,center,center)&&
                        candidate.Plan.Regions[0].TriangleOrdinals.SequenceEqual(new[]{0,1})&&
                        source.FaceIndices.SequenceEqual(new[]{3,3})&&indices.SequenceEqual(source.TriangleIndices)&&
                        positions.Count==4&&normals.Count==4,"SOURCE_"+label);
                    for(int i=0;i<positions.Count;i++)
                    {
                        var local=positions[i];var original=source.Positions[i];var normal=normals[i];
                        Require((double)local.X==original.X-center&&(double)local.Y==original.Y-center&&
                            (double)local.Z==original.Z-center&&normal.X==0&&normal.Y==0&&normal.Z==1,"BUFFERS_"+label);
                    }
                    Require(positions[0].X==-span/2&&positions[2].X==span/2&&
                        window.LastSourceFingerprint==(ReferenceEquals(source,first)?"first":"second"),"IDENTITY_"+label);
                    if(expectedGeometry is null)
                    {
                        var target=camera.Position+camera.LookDirection;
                        Require((target-new Point3D()).Length<1e-8,"LOCAL_FIT_"+label);
                    }
                    else Require(ReferenceEquals(geometry,expectedGeometry),"CAMERA_GEOMETRY_"+label);
                    var direction=camera.LookDirection;direction.Normalize();
                    foreach(var point in positions)
                    {
                        var delta=new Vector3D(point.X-camera.Position.X,point.Y-camera.Position.Y,point.Z-camera.Position.Z);
                        double depth=Vector3D.DotProduct(delta,direction);
                        Require(camera.NearPlaneDistance<depth&&depth<camera.FarPlaneDistance,"DEPTH_"+label);
                    }
                    int before=Volatile.Read(ref frames);
                    await IntegrationProgram.WaitUntil(()=>
                    {
                        viewport.RenderHost?.InvalidateRender();
                        return Volatile.Read(ref frames)>=before+2&&viewport.RenderHost?.RenderStatistics?.NumTriangles==2&&window.IsMeshRenderable;
                    });
                    Require(!failed&&ReferenceEquals(geometry,model.Geometry)&&ReferenceEquals(candidate,window.PublishedRegionalCandidate),"FRAME_"+label);
                    Console.WriteLine(FormattableString.Invariant($"CP01_REGIONAL_PUBLICATION_FRAME label={label} span={span:R} origin={center:R} near={camera.NearPlaneDistance:R} far={camera.FarPlaneDistance:R}"));
                }
                await window.LoadStepAsync("first");
                await Observe("fit",first,origin,5000);
                var initial=model.Geometry as RenderGeometry??throw new InvalidOperationException("NO_INITIAL");
                var initialCandidate=window.PublishedRegionalCandidate;
                camera.UpDirection=new Vector3D(0,1,0);
                camera.Position=new Point3D(0,0,10000);camera.LookDirection=new Vector3D(0,0,-10000);
                await Observe("top",first,origin,5000,initial);
                Require(reads==1&&admissions==1&&publications==1&&ReferenceEquals(initialCandidate,window.PublishedRegionalCandidate),"CAMERA_COUNTERS");
                if(manual)
                {
                    if(!autoCloseManual) IntegrationProgram.ObservePhysicalPan(viewport);
                    Console.WriteLine("CP01_REGIONAL_PLANE_MANUAL_READY span=5000 owner_visual_review=REQUIRED");
                    complete=true;
                    return;
                }
                await window.LoadStepAsync("bad");
                Require(window.LastDiagnosticCode=="REGION_POSITION_PRECISION"&&!window.IsMeshVisible&&model.Geometry is null&&
                    window.PublishedRegionalCandidate is null&&window.LastSourceFingerprint is null&&publications==1,"REGIONAL_NEGATIVE");
                await window.LoadStepAsync("second");
                await Observe("reload",second,-origin,100);
                Require(!ReferenceEquals(initial,model.Geometry)&&reads==3&&admissions==3&&publications==2,"RELOAD");
                window.ClearMesh();
                Require(!window.IsMeshVisible&&window.PublishedRegionalCandidate is null&&window.LastSourceFingerprint is null,"CLEAR");
                complete=true;
            }
            catch(Exception e){failed=true;Console.Error.WriteLine(e);}
            finally {if(!manual||autoCloseManual||failed) window.Close();}
        };
        app.Run(window);
        if(!complete||failed||!closed) return 1;
        if(manual)
        {
            Require(reads==1&&admissions==1&&publications==1&&window.PublishedRegionalCandidate is null&&window.OutstandingLoads==0,"MANUAL_CLOSE");
            Console.WriteLine("CP01_REGIONAL_PLANE_MANUAL_CLOSE_PASS reads=1 admissions=1 publications=1 outstanding=0");
            return 0;
        }
        Console.WriteLine("CP01_REGIONAL_PUBLICATION_PASS reads=3 admissions=3 publications=2 legacy_reject=1 regional_reject=1 frames=3 clear=1");
        return 0;
    }
}
