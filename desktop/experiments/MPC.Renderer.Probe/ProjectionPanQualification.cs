using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using Point3D = System.Windows.Media.Media3D.Point3D;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace MPC.Renderer.Probe;

// H02B02: isolated actual-render A/B, no Viewer publication or input handler.
internal static class ProjectionPanQualification
{
    private const double Offset=10000+1.0/65536;
    private const double EyeDepth=10000;
    private const double OrthoWidth=2*EyeDepth;
    private const int Total=12;
    private static readonly string[] Fixtures=["plane","mixed"];
    private static readonly string[] Projections=["ortho","perspective"];
    private static readonly string[] Poses=["base","pan","reverse"];
    private sealed record Bounds(int MinX,int MinY,int MaxX,int MaxY,int Count)
    {
        public double CenterX=>(MinX+MaxX+1)/2.0;
        public double CenterY=>(MinY+MaxY+1)/2.0;
    }
    private sealed record Image(int Width,int Height,Bounds Left,Bounds Right);

    private static SingleRegionPositionCandidate Build(bool mixed)
    {
        var points=new List<MeshPoint>();
        var normals=new List<MeshPoint>();
        var indices=new List<int>();
        var faces=new List<int>();
        void Patch(double lo,double hi,double z,int face)
        {
            int i=points.Count;
            foreach(var p in new MeshPoint[]{new(lo,-750,z),new(hi,-750,z),new(hi,750,z),new(lo,750,z)})
            {
                points.Add(new(p.X+Offset,p.Y+Offset,p.Z+Offset));
                normals.Add(new(0,0,1));
            }
            indices.AddRange([i,i+1,i+2,i,i+2,i+3]);
            faces.Add(face); faces.Add(face);
        }
        Patch(-2500,-1000,mixed?1250:0,0);
        Patch(1000,2500,mixed?-1250:0,1);
        var mesh=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            points.ToArray(),indices.ToArray(),normals.ToArray(),faces.ToArray(),
            new MeshProvenance("probe.flat","1",MeshNormalPolicy.Flat,MeshSurfaceDeviationPolicy.PlanarNotApplicable));
        var candidate=SingleRegionPositionCandidate.Create(mesh);
        Require(candidate.Plan.Regions[0].Origin==new MeshPoint(Offset,Offset,Offset),"ORIGIN");
        return candidate;
    }

    private static void Require(bool condition,string detail)
    {
        if(!condition) throw new InvalidOperationException("CP01_PROJECTION_PAN_AB_"+detail);
    }

    // One pixel of edge coverage/classification plus half a pixel for sampling
    // the pixel centre. The additional bounded arithmetic term covers up to
    // 32 single-precision roundings at the fixture's normalized screen scale.
    // This is raster observation allowance, not a geometry/production tolerance.
    private static double EdgeBound(Image image)=>1.5+32*Math.ScaleB(1.0,-24)*Math.Max(image.Width,image.Height);

    private static void CheckEdges(Image image,bool mixed,bool ortho,double panX,double panY)
    {
        Require(image.Width==image.Height && image.Width>=300,"SQUARE_VIEWPORT");
        void Patch(Bounds b,double lo,double hi,double z)
        {
            double d=EyeDepth-z;
            double scale=image.Width/(ortho?OrthoWidth:2*d);
            double cx=image.Width/2.0,cy=image.Height/2.0;
            double e=EdgeBound(image);
            Require(b.Count>25 &&
                Math.Abs(b.MinX+0.5-(cx+scale*(lo-panX)))<=e &&
                Math.Abs(b.MaxX+0.5-(cx+scale*(hi-panX)))<=e &&
                Math.Abs(b.MinY+0.5-(cy-scale*(750-panY)))<=e &&
                Math.Abs(b.MaxY+0.5-(cy-scale*(-750-panY)))<=e,
                "PIXEL_REFERENCE "+JsonSerializer.Serialize(new {b,lo,hi,z,panX,panY,scale,e}));
        }
        Patch(image.Left,-2500,-1000,mixed?1250:0);
        Patch(image.Right,1000,2500,mixed?-1250:0);
    }

    private static Image Capture(Viewport3DX viewport,string path)
    {
        var bitmap=HelixToolkit.Wpf.SharpDX.ViewportExtensions.RenderBitmap(viewport) ??
            throw new InvalidOperationException("CP01_PROJECTION_PAN_AB_CAPTURE");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(path)) encoder.Save(stream);
        var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        int w=converted.PixelWidth,h=converted.PixelHeight,stride=checked(w*4);
        var pixels=new byte[checked(stride*h)];
        converted.CopyPixels(pixels,stride,0);
        Bounds Scan(int start,int end)
        {
            int minX=w,minY=h,maxX=-1,maxY=-1,count=0;
            // All analytic projected edges are strictly in the central half.
            // Ignore renderer statistics outside that region.
            for(int y=h/4;y<3*h/4;y++)
            for(int x=start;x<end;x++)
            {
                int i=y*stride+x*4;
                int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
                if(b<45 || b<=r+30 || b<=g+30) continue;
                minX=Math.Min(minX,x); maxX=Math.Max(maxX,x);
                minY=Math.Min(minY,y); maxY=Math.Max(maxY,y); count++;
            }
            return new(minX,minY,maxX,maxY,count);
        }
        return new(w,h,Scan(w/4,w/2),Scan(w/2,3*w/4));
    }

    internal static int Run()
    {
        var directory=Environment.GetEnvironmentVariable("MPC_RENDER_EVIDENCE_DIR") ??
            throw new InvalidOperationException("Missing projection evidence directory.");
        directory=Path.Combine(directory,"projection-pan-ab");
        Directory.CreateDirectory(directory);
        var candidates=new[]{Build(false),Build(true)};
        var geometries=new[]{NeutralMeshAdapter.ConvertRegionalCandidate(candidates[0]),
            NeutralMeshAdapter.ConvertRegionalCandidate(candidates[1])};
        for(int i=0;i<2;i++)
        {
            var positions=geometries[i].Positions ?? throw new InvalidOperationException("Missing regional positions.");
            Require(positions.Count==8,"POSITION_COUNT");
            for(int j=0;j<8;j++)
            {
                double x=j switch {0 or 3=>-2500,1 or 2=>-1000,4 or 7=>1000,_=>2500};
                double y=j%4 is 0 or 1?-750:750;
                double z=i==0?0:j<4?1250:-1250;
                Require(positions[j].X==x && positions[j].Y==y && positions[j].Z==z,"POSITION_REFERENCE");
            }
        }

        var app=new Application();
        using var effects=new DefaultEffectsManager();
        var ortho=new OrthographicCamera {Width=OrthoWidth,NearPlaneDistance=1000,FarPlaneDistance=20000};
        var perspective=new PerspectiveCamera {FieldOfView=90,NearPlaneDistance=1000,FarPlaneDistance=20000};
        using var viewport=new Viewport3DX
        {
            Width=600,Height=600,EffectsManager=effects,Camera=ortho,
            ModelUpDirection=new Vector3D(0,1,0), BackgroundColor=Colors.WhiteSmoke,
            EnableSwapChainRendering=false, ShowViewCube=false, ShowCoordinateSystem=false,
            ShowTriangleCountInfo=true,IsInertiaEnabled=false,InfiniteSpin=false
        };
        var model=new MeshGeometryModel3D {Material=PhongMaterials.Blue};
        viewport.Items.Add(new AmbientLight3D {Color=Colors.DimGray});
        viewport.Items.Add(new DirectionalLight3D {Color=Colors.White,Direction=new Vector3D(0,0,-1)});
        viewport.Items.Add(model);
        var window=new Window {Title="MPC projection pan A/B",SizeToContent=SizeToContent.WidthAndHeight,
            ResizeMode=ResizeMode.NoResize,Content=viewport,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        int state=0,frames=0,requestedFrame=0,comparisons=0;
        bool complete=false;
        Exception? failure=null;
        Image? baseline=null;
        Image? moved=null;
        var elapsed=Stopwatch.StartNew();
        var stateClock=Stopwatch.StartNew();
        viewport.OnRendered+=(_,_)=>Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred+=(_,e)=>{Interlocked.CompareExchange(ref failure,e.Exception,null);e.Handled=true;};

        ProjectionCamera Camera()=>state/3%2==0?ortho:perspective;
        void Apply()
        {
            if(state==Total) model.IsRendering=false;
            else
            {
                int fixture=state/6,pose=state%3;
                var camera=Camera();
                camera.Position=new Point3D(pose==1?500:0,pose==1?1500:0,EyeDepth);
                camera.LookDirection=new Vector3D(0,0,-EyeDepth);
                camera.UpDirection=new Vector3D(0,1,0);
                if(!ReferenceEquals(viewport.Camera,camera)) viewport.Camera=camera;
                if(!ReferenceEquals(model.Geometry,geometries[fixture])) model.Geometry=geometries[fixture];
                model.IsRendering=true;
            }
            requestedFrame=Volatile.Read(ref frames);
            stateClock.Restart();
            viewport.RenderHost?.InvalidateRender();
        }
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(100)};
        timer.Tick+=(_,_) =>
        {
            try
            {
                if(Volatile.Read(ref failure) is {} error) throw error;
                if(elapsed.ElapsedMilliseconds>90000 || stateClock.ElapsedMilliseconds>12000)
                    throw new InvalidOperationException("CP01_PROJECTION_PAN_AB_TIMEOUT state="+state);
                viewport.RenderHost?.InvalidateRender();
                if(Volatile.Read(ref frames)<requestedFrame+2) return;
                var host=viewport.RenderHost;
                if(host is null || host.Device is null) return;
                if(state==Total)
                {
                    if(model.SceneNode.Visible) return;
                    var hidden=Capture(viewport,Path.Combine(directory,"hidden.png"));
                    Require(hidden.Left.Count+hidden.Right.Count==0 && comparisons==4,"HIDDEN");
                    complete=true; timer.Stop(); window.Close(); return;
                }
                int fixture=state/6,projection=state/3%2,pose=state%3;
                bool isOrtho=projection==0;
                var camera=Camera();
                if(!model.SceneNode.IsAttached || !model.SceneNode.IsRenderable ||
                    host.RenderStatistics?.NumTriangles!=4 || !ReferenceEquals(model.Geometry,geometries[fixture])) return;
                Require(ReferenceEquals(viewport.Camera,camera) &&
                    camera.Position==new Point3D(pose==1?500:0,pose==1?1500:0,EyeDepth) &&
                    camera.LookDirection==new Vector3D(0,0,-EyeDepth) &&
                    camera.UpDirection==new Vector3D(0,1,0) && ortho.Width==OrthoWidth &&
                    perspective.FieldOfView==90,"CAMERA_STATE");
                var image=Capture(viewport,Path.Combine(directory,$"{Fixtures[fixture]}-{Projections[projection]}-{Poses[pose]}.png"));
                var matrix=camera.CreateProjectionMatrix((double)image.Width/image.Height);
                float coefficient=isOrtho?(float)(2/OrthoWidth):1f;
                double coefficientBound=4.0*(MathF.BitIncrement(coefficient)-coefficient);
                Require(Math.Abs(matrix.M11-coefficient)<=coefficientBound &&
                    Math.Abs(matrix.M22-coefficient)<=coefficientBound &&
                    (isOrtho?matrix.M34==0 && matrix.M44==1:Math.Abs(matrix.M34)==1 && matrix.M44==0),
                    "PROJECTION_MATRIX");
                // Reconcile the actual D3D depth coefficients for this bounded case.
                // Perspective w is positive in front of the eye; orthographic
                // keeps w=1. Both must map positive forward depth to [0,1].
                double sign=isOrtho?Math.Sign(matrix.M33):Math.Sign(matrix.M34);
                foreach(double d in new[]{1000.0,8750.0,10000.0,11250.0,20000.0})
                {
                    double clipZ=sign*d*matrix.M33+matrix.M43;
                    double clipW=sign*d*matrix.M34+matrix.M44;
                    double expected=isOrtho?(d-1000)/19000:20000*(d-1000)/(19000*d);
                    Require(clipW>0 && Math.Abs(clipZ/clipW-expected)<=32*Math.ScaleB(1.0,-24),"DEPTH_REFERENCE");
                }
                CheckEdges(image,fixture==1,isOrtho,pose==1?500:0,pose==1?1500:0);
                if(pose==0) {baseline=image; moved=null;}
                else if(pose==1)
                {
                    var before=baseline??throw new InvalidOperationException("Missing baseline.");
                    Require(before.Width==image.Width && before.Height==image.Height,"IMAGE_DIMENSIONS");
                    double left=image.Left.CenterY-before.Left.CenterY;
                    double right=image.Right.CenterY-before.Right.CenterY;
                    double limit=4*EdgeBound(image);
                    // Both patches must move. Unequal-depth perspective is a
                    // negative control for equal orthographic translation.
                    Require(left>limit && right>limit,"STALE_FRAME");
                    Require(fixture==1 && !isOrtho?left-right>limit:Math.Abs(left-right)<=limit,"PAN_DIFFERENTIAL");
                    moved=image;
                }
                else
                {
                    var before=baseline??throw new InvalidOperationException("Missing baseline.");
                    Require(moved!=null && before.Width==image.Width && before.Height==image.Height,"REVERSE_STATE");
                    double e=2*EdgeBound(image);
                    Require(Math.Abs(before.Left.CenterX-image.Left.CenterX)<=e &&
                        Math.Abs(before.Left.CenterY-image.Left.CenterY)<=e &&
                        Math.Abs(before.Right.CenterX-image.Right.CenterX)<=e &&
                        Math.Abs(before.Right.CenterY-image.Right.CenterY)<=e,"REVERSE");
                    comparisons++;
                }
                Console.WriteLine("CP01_PROJECTION_PAN_AB_FRAME "+JsonSerializer.Serialize(new
                {
                    fixture=Fixtures[fixture],projection=Projections[projection],pose=Poses[pose],
                    span_mm=5000,origin_mm=Offset,image,edgeBound=EdgeBound(image),
                    matrix.M11,matrix.M22,matrix.M33,matrix.M34,matrix.M43,matrix.M44,
                    frames=Volatile.Read(ref frames),requestedFrame,driver=effects.DriverType.ToString()
                }));
                state++; Apply();
            }
            catch(Exception e)
            {
                Interlocked.CompareExchange(ref failure,e,null); Console.Error.WriteLine(e); timer.Stop(); window.Close();
            }
        };
        window.Closed+=(_,_)=>timer.Stop();
        Apply(); timer.Start(); app.Run(window);
        if(!complete || Volatile.Read(ref failure) is not null) return 1;
        Console.WriteLine("CP01_PROJECTION_PAN_AB_PASS frames=12 comparisons=4 hidden=1");
        return 0;
    }
}
