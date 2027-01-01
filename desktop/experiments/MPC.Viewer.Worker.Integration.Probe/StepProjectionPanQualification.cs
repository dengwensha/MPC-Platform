using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Contract;
using MPC.Renderer.Probe;
using MPC.Viewer;
using MPC.Viewer.Rendering;
using Point3D=System.Windows.Media.Media3D.Point3D;
using Vector3D=System.Windows.Media.Media3D.Vector3D;

namespace MPC.Viewer.Worker.Integration.Probe;

// H02B03: an isolated viewport consumes one independently audited real
// Worker result. No ViewerWindow admission, publishing or camera default.
internal static class StepProjectionPanQualification
{
    private sealed record Mask(int Width,int Height,bool[] Pixels,int Count);
    private readonly record struct Pixel(double X,double Y);
    private static void Require(bool pass,string detail)
    {
        if(!pass) throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_"+detail);
    }

    // Independent CPU silhouette reference from the immutable original double
    // positions and original triangle connectivity. No Helix matrices or
    // float render buffers enter this calculation.
    private static Mask Reference(MeshSnapshot mesh,MeshPoint origin,int w,int h,
        double distance,bool ortho,double panX,double panY)
    {
        var projected=new Pixel[mesh.Positions.Count];
        for(int i=0;i<projected.Length;i++)
        {
            var p=mesh.Positions[i];
            double depth=distance-(p.Z-origin.Z);
            Require(depth>distance/4 && depth<2*distance,"REFERENCE_DEPTH");
            double scale=w/(2*(ortho?distance:depth));
            var q=new Pixel(w/2.0+(p.X-origin.X-panX)*scale,h/2.0-(p.Y-origin.Y-panY)*scale);
            Require(q.X>w/6.0+3 && q.X<5*w/6.0-3 && q.Y>h/6.0+3 && q.Y<5*h/6.0-3,"REFERENCE_CROP");
            projected[i]=q;
        }
        var mask=new bool[checked(w*h)];
        static double Cross(Pixel a,Pixel b,Pixel p)=>(b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
        for(int i=0;i<mesh.TriangleIndices.Count;i+=3)
        {
            var a=projected[mesh.TriangleIndices[i]];
            var b=projected[mesh.TriangleIndices[i+1]];
            var c=projected[mesh.TriangleIndices[i+2]];
            double area=Cross(a,b,c);
            if(area==0) continue;
            int x0=Math.Max(0,(int)Math.Floor(Math.Min(a.X,Math.Min(b.X,c.X))));
            int x1=Math.Min(w-1,(int)Math.Ceiling(Math.Max(a.X,Math.Max(b.X,c.X))));
            int y0=Math.Max(0,(int)Math.Floor(Math.Min(a.Y,Math.Min(b.Y,c.Y))));
            int y1=Math.Min(h-1,(int)Math.Ceiling(Math.Max(a.Y,Math.Max(b.Y,c.Y))));
            for(int y=y0;y<=y1;y++)
            for(int x=x0;x<=x1;x++)
            {
                var p=new Pixel(x+0.5,y+0.5);
                double ab=Cross(a,b,p),bc=Cross(b,c,p),ca=Cross(c,a,p);
                if((ab>=0&&bc>=0&&ca>=0)||(ab<=0&&bc<=0&&ca<=0)) mask[y*w+x]=true;
            }
        }
        return new(w,h,mask,mask.Count(x=>x));
    }

    private static Mask Capture(Viewport3DX viewport,string path)
    {
        var bitmap=HelixToolkit.Wpf.SharpDX.ViewportExtensions.RenderBitmap(viewport) ??
            throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_CAPTURE");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(path)) encoder.Save(stream);
        var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        int w=converted.PixelWidth,h=converted.PixelHeight,stride=checked(w*4);
        Require(w==h && w>=300 && w<=2000,"VIEWPORT");
        var pixels=new byte[checked(stride*h)];
        converted.CopyPixels(pixels,stride,0);
        var mask=new bool[w*h];
        for(int y=h/6;y<5*h/6;y++)
        for(int x=w/6;x<5*w/6;x++)
        {
            int i=y*stride+x*4;
            // WhiteSmoke background; retain dark and colored surfaces, not
            // merely blue highlights. Hidden control independently checks ROI.
            mask[y*w+x]=Math.Min(pixels[i],Math.Min(pixels[i+1],pixels[i+2]))<220;
        }
        return new(w,h,mask,mask.Count(x=>x));
    }

    // The synthetic A/B qualified 1.5 pixel edge coverage/sampling plus a
    // bounded binary32 screen term. Here conservatively round up to integral
    // pixels and compare silhouette only outside that boundary neighborhood.
    // This is not a geometric tolerance or a performance budget.
    private static (int Core,int Band) Compare(Mask actual,Mask expected)
    {
        Require(actual.Width==expected.Width&&actual.Height==expected.Height,"MASK_SIZE");
        int w=actual.Width,h=actual.Height;
        int radius=(int)Math.Ceiling(1.5+32*Math.ScaleB(1.0,-24)*w);
        int core=0,band=0,extra=0,missing=0;
        for(int y=radius;y<h-radius;y++)
        for(int x=radius;x<w-radius;x++)
        {
            bool any=false,all=true;
            for(int dy=-radius;dy<=radius;dy++)
            for(int dx=-radius;dx<=radius;dx++)
            {
                bool inside=expected.Pixels[(y+dy)*w+x+dx];
                any|=inside; all&=inside;
            }
            bool on=actual.Pixels[y*w+x];
            if(all) {core++;if(!on)missing++;}
            else if(any) band++;
            else if(on) extra++;
        }
        Require(core>100 && actual.Count>100 && missing==0 && extra==0,
            $"SILHOUETTE core={core} band={band} missing={missing} extra={extra}");
        return (core,band);
    }

    private static int Difference(Mask a,Mask b)
    {
        Require(a.Width==b.Width&&a.Height==b.Height,"DIFF_SIZE");
        int n=0;
        for(int i=0;i<a.Pixels.Length;i++) if(a.Pixels[i]!=b.Pixels[i]) n++;
        return n;
    }

    internal static int Run(ViewerLoadResult read, string label,Action checkpoint)
    {
        var mesh=read.Mesh??throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_MESH");
        Require(read.DiagnosticCode is null && read.SourceFingerprint is not null &&
            (read.ParametricDeclaration is not null)!=(read.ConicalAdmission is not null),"AUDITED_HANDOFF");
        var candidate=SingleRegionPositionCandidate.Create(mesh);
        var origin=candidate.Plan.Regions[0].Origin;
        var geometry=NeutralMeshAdapter.ConvertRegionalCandidate(candidate,read.ParametricDeclaration,read.ConicalAdmission?.Profile);
        var positions=geometry.Positions??throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_POSITIONS");
        var normals=geometry.Normals??throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_NORMALS");
        var indices=geometry.Indices??throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_INDICES");
        Require(ReferenceEquals(mesh,candidate.Plan.Source)&&candidate.Plan.Regions.Count==1&&
            positions.Count==mesh.Positions.Count&&normals.Count==mesh.Normals.Count&&indices.SequenceEqual(mesh.TriangleIndices),"BUFFER_IDENTITY");
        double max=0;
        for(int i=0;i<positions.Count;i++)
        {
            var p=mesh.Positions[i];var v=positions[i];var n=mesh.Normals[i];var vn=normals[i];
            Require(v.X==(float)(p.X-origin.X)&&v.Y==(float)(p.Y-origin.Y)&&v.Z==(float)(p.Z-origin.Z)&&
                vn.X==(float)n.X&&vn.Y==(float)n.Y&&vn.Z==(float)n.Z,"BUFFER_REFERENCE");
            max=Math.Max(max,Math.Max(Math.Abs(p.X-origin.X),Math.Max(Math.Abs(p.Y-origin.Y),Math.Abs(p.Z-origin.Z))));
        }
        Require(double.IsFinite(max)&&max>0,"EXTENT");
        // Eye distance is four times the greatest coordinate half extent;
        // match the two projections exactly at the origin depth.
        double d=4*max, width=2*d, panX=width*0.04, panY=width*0.06;
        string directory=Path.Combine(Environment.GetEnvironmentVariable("MPC_STEP_PROJECTION_EVIDENCE_DIR")??
            throw new InvalidOperationException("Missing STEP projection evidence directory."),label);
        Directory.CreateDirectory(directory);
        var app=new global::System.Windows.Application();
        using var effects=new DefaultEffectsManager();
        var ortho=new OrthographicCamera {Width=width,NearPlaneDistance=d/4,FarPlaneDistance=2*d};
        var perspective=new PerspectiveCamera {FieldOfView=90,NearPlaneDistance=d/4,FarPlaneDistance=2*d};
        using var viewport=new Viewport3DX
        {
            Width=600,Height=600,EffectsManager=effects,Camera=ortho,BackgroundColor=Colors.WhiteSmoke,
            ModelUpDirection=new Vector3D(0,1,0),EnableSwapChainRendering=false,ShowViewCube=false,
            ShowCoordinateSystem=false,ShowTriangleCountInfo=true,IsInertiaEnabled=false,InfiniteSpin=false
        };
        var model=new MeshGeometryModel3D {Geometry=geometry,Material=PhongMaterials.Blue};
        viewport.Items.Add(new AmbientLight3D {Color=Colors.White});
        viewport.Items.Add(new DirectionalLight3D {Color=Colors.White,Direction=new Vector3D(0,0,-1)});
        viewport.Items.Add(model);
        var window=new Window {Title="MPC STEP projection A/B",SizeToContent=SizeToContent.WidthAndHeight,
            ResizeMode=ResizeMode.NoResize,Content=viewport,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        int frames=0,observations=0,comparisons=0;
        Exception? failure=null;
        bool complete=false;
        viewport.OnRendered+=(_,_)=>Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred+=(_,e)=>{Interlocked.CompareExchange(ref failure,e.Exception,null);e.Handled=true;};
        async Task Observe(bool hidden)
        {
            int before=Volatile.Read(ref frames);
            await IntegrationProgram.WaitUntil(()=>
            {
                if(Volatile.Read(ref failure) is {} error) throw error;
                viewport.RenderHost?.InvalidateRender();
                return Volatile.Read(ref frames)>=before+2 && viewport.RenderHost?.Device is not null &&
                    (hidden?!model.SceneNode.Visible:model.SceneNode.IsAttached&&model.SceneNode.IsRenderable&&
                    viewport.RenderHost?.RenderStatistics?.NumTriangles==mesh.TriangleCount);
            });
        }
        window.Loaded+=async (_,_) =>
        {
            try
            {
                foreach(bool isOrtho in new[]{true,false})
                {
                    ProjectionCamera camera=isOrtho?ortho:perspective;
                    Mask? baseline=null;
                    for(int pose=0;pose<3;pose++)
                    {
                        double x=pose==1?panX:0,y=pose==1?panY:0;
                        camera.Position=new Point3D(x,y,d);
                        camera.LookDirection=new Vector3D(0,0,-d);
                        camera.UpDirection=new Vector3D(0,1,0);
                        viewport.Camera=camera;
                        await Observe(false);
                        Require(ReferenceEquals(viewport.Camera,camera)&&ReferenceEquals(model.Geometry,geometry)&&
                            camera.Position==new Point3D(x,y,d)&&camera.LookDirection==new Vector3D(0,0,-d)&&
                            camera.UpDirection==new Vector3D(0,1,0)&&ortho.Width==width&&perspective.FieldOfView==90,"CAMERA_STATE");
                        checkpoint();
                        string projection=isOrtho?"ortho":"perspective",name=pose switch{0=>"base",1=>"pan",_=>"reverse"};
                        var actual=Capture(viewport,Path.Combine(directory,$"{projection}-{name}.png"));
                        var predicted=Reference(mesh,origin,actual.Width,actual.Height,d,isOrtho,x,y);
                        var (core,band)=Compare(actual,predicted);
                        int difference=0;
                        if(pose==0) baseline=actual;
                        else
                        {
                            var first=baseline??throw new InvalidOperationException("CP01_STEP_PROJECTION_AB_BASELINE");
                            difference=Difference(first,actual);
                            if(pose==1) Require(difference>0,"STALE_FRAME");
                            else {Compare(actual,first);Compare(first,actual);comparisons++;}
                        }
                        var matrix=camera.CreateProjectionMatrix((double)actual.Width/actual.Height);
                        float coefficient=isOrtho?(float)(2/width):1f;
                        double bound=4.0*(MathF.BitIncrement(coefficient)-coefficient);
                        Require(Math.Abs(matrix.M11-coefficient)<=bound && Math.Abs(matrix.M22-coefficient)<=bound&&
                            (isOrtho?matrix.M34==0&&matrix.M44==1:Math.Abs(matrix.M34)==1&&matrix.M44==0),"MATRIX");
                        observations++;
                        Console.WriteLine("CP01_STEP_PROJECTION_AB_FRAME "+JsonSerializer.Serialize(new
                        {
                            label,projection,pose=name,source=read.SourceFingerprint,triangles=mesh.TriangleCount,
                            width=actual.Width,height=actual.Height,actual=actual.Count,expected=predicted.Count,core,band,difference,
                            origin,d,orthoWidth=width,panX=x,panY=y,matrix.M11,matrix.M22,matrix.M33,matrix.M34,matrix.M43,matrix.M44,
                            driver=effects.DriverType.ToString(),frames=Volatile.Read(ref frames)
                        }));
                    }
                }
                model.IsRendering=false;
                await Observe(true);
                var empty=Capture(viewport,Path.Combine(directory,"hidden.png"));
                Require(empty.Count==0&&observations==6&&comparisons==2,"HIDDEN");
                checkpoint();
                complete=true;
            }
            catch(Exception error){Console.Error.WriteLine(error);}
            finally{window.Close();}
        };
        app.Run(window);
        return complete&&Volatile.Read(ref failure) is null?0:1;
    }
}
