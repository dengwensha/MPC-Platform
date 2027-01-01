using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
using RenderGeometry = HelixToolkit.SharpDX.MeshGeometry3D;

namespace MPC.Renderer.Probe;

// Separate actual-render experiment. No Viewer publication, user input events,
// STEP admission, production tolerance or source geometry mutation.
internal static class RegionalFrameQualification
{
    private const double S = 1.0 / 32;
    private static readonly string[] Regions = ["origin", "positive", "negative"];
    private static Pose[] MakePoses(double s) =>
    [
        new("base", new(3*s,2*s,3*s), new(-3*s,-2*s,-3*s)),
        new("pan", new(3.5*s,2*s,3*s), new(-3*s,-2*s,-3*s)),
        new("zoom", new(2.25*s,1.5*s,2.25*s), new(-2.25*s,-1.5*s,-2.25*s)),
        new("orbit", new(-3*s,3*s,2*s), new(3*s,-3*s,-2*s))
    ];

    private sealed record Pose(string Name, MeshPoint Eye, MeshPoint Look);
    private sealed record Mask(int Width, int Height, bool[] Blue, int Count);
    private sealed record Scene(SingleRegionPositionCandidate Candidate, RenderGeometry Geometry);

    // Independent analytic rectangular box: exact binary dimensions, flat
    // outward normals, separate face vertices. Offset all three axes.
    private static MeshSnapshot Box(double offset,double s)
    {
        double x=s, y=s/2, z=s/4;
        var points=new List<MeshPoint>();
        var normals=new List<MeshPoint>();
        var indices=new List<int>();
        var faces=new List<int>();
        void Face(MeshPoint normal,MeshPoint a,MeshPoint b,MeshPoint c,MeshPoint d)
        {
            int i=points.Count, face=faces.Count/2;
            foreach(var p in new[]{a,b,c,d})
            {
                points.Add(new(p.X+offset,p.Y+offset,p.Z+offset));
                normals.Add(normal);
            }
            indices.AddRange([i,i+1,i+2,i,i+2,i+3]);
            faces.Add(face); faces.Add(face);
        }
        Face(new(0,0,1),new(-x,-y,z),new(x,-y,z),new(x,y,z),new(-x,y,z));
        Face(new(0,0,-1),new(-x,-y,-z),new(-x,y,-z),new(x,y,-z),new(x,-y,-z));
        Face(new(-1,0,0),new(-x,-y,-z),new(-x,-y,z),new(-x,y,z),new(-x,y,-z));
        Face(new(1,0,0),new(x,-y,-z),new(x,y,-z),new(x,y,z),new(x,-y,z));
        Face(new(0,-1,0),new(-x,-y,-z),new(x,-y,-z),new(x,-y,z),new(-x,-y,z));
        Face(new(0,1,0),new(-x,y,-z),new(-x,y,z),new(x,y,z),new(x,y,-z));
        return new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            points.ToArray(),indices.ToArray(),normals.ToArray(),faces.ToArray(),
            new MeshProvenance("probe.flat","1",MeshNormalPolicy.Flat,MeshSurfaceDeviationPolicy.PlanarNotApplicable));
    }

    private static Scene[] BuildScenes(double s,double[] offsets)
    {
        var source=Box(0,s);
        var reference=NeutralMeshAdapter.Convert(source,out double error);
        if(error!=0) throw new InvalidOperationException("CP01_REGIONAL_REFERENCE");
        var result=new Scene[offsets.Length];
        for(int i=0;i<offsets.Length;i++)
        {
            var mesh=i==0 ? source : Box(offsets[i],s);
            if(i!=0)
            {
                bool rejected=false;
                try { _=NeutralMeshAdapter.Convert(mesh,out _); }
                catch(InvalidOperationException e) when(e.Message=="STEP_ADAPTER_PRECISION") { rejected=true; }
                if(!rejected) throw new InvalidOperationException("CP01_REGIONAL_EXPECTED_LEGACY_REJECT");
            }
            var candidate=SingleRegionPositionCandidate.Create(mesh);
            if(candidate.Plan.Regions[0].Origin!=new MeshPoint(offsets[i],offsets[i],offsets[i]))
                throw new InvalidOperationException("CP01_REGIONAL_ORIGIN");
            // Origin control deliberately uses the legacy independent conversion.
            var geometry=i==0 ? reference : NeutralMeshAdapter.ConvertRegionalCandidate(candidate);
            if(!geometry.Positions!.SequenceEqual(reference.Positions!) ||
                !geometry.Indices!.SequenceEqual(reference.Indices!) ||
                !geometry.Normals!.SequenceEqual(reference.Normals!) ||
                !mesh.FaceIndices.SequenceEqual(source.FaceIndices))
                throw new InvalidOperationException("CP01_REGIONAL_REFERENCE_BUFFER");
            result[i]=new(candidate,geometry);
        }
        return result;
    }

    internal static int Run() => RunCore(S,[0,900000,-900000],null);

    // Qualification sizes, not model admission limits or machining tolerances.
    internal static int RunV1(int span)
    {
        if(span is not (100 or 500 or 1000 or 3000 or 5000))
            throw new InvalidOperationException("CP01_V1_UNREVIEWED_SPAN");
        // Binary-exact offset: its residual exceeds the unchanged 10 nm
        // world-component guard, while the centred box is exactly representable.
        const double offset=10000+1.0/65536;
        return RunCore(span/2.0,[0,offset,-offset],span);
    }

    private static int RunCore(double s,double[] offsets,int? v1Span)
    {
        var directory=Environment.GetEnvironmentVariable("MPC_RENDER_EVIDENCE_DIR") ??
            throw new InvalidOperationException("Missing regional evidence directory.");
        if(v1Span.HasValue) directory=Path.Combine(directory,"regional-v1-"+v1Span.Value);
        Directory.CreateDirectory(directory);
        var poses=MakePoses(s);
        var scenes=BuildScenes(s,offsets);
        var app=new Application();
        using var effects=new DefaultEffectsManager();
        var camera=new PerspectiveCamera
        {
            UpDirection=new Vector3D(0,0,1), FieldOfView=45,
            NearPlaneDistance=s/128, FarPlaneDistance=64*s
        };
        using var viewport=new Viewport3DX
        {
            EffectsManager=effects, Camera=camera, ModelUpDirection=new Vector3D(0,0,1),
            BackgroundColor=Colors.WhiteSmoke, EnableSwapChainRendering=false,
            // Helix v3.1.2 only computes NumTriangles when TriangleInfo is enabled.
            ShowViewCube=false, ShowCoordinateSystem=false, ShowTriangleCountInfo=true,
            IsInertiaEnabled=false, InfiniteSpin=false
        };
        var model=new MeshGeometryModel3D { Material=PhongMaterials.Blue };
        viewport.Items.Add(new AmbientLight3D { Color=Colors.DimGray });
        viewport.Items.Add(new DirectionalLight3D { Color=Colors.White, Direction=new Vector3D(-4,-3,-5) });
        viewport.Items.Add(model);
        var window=new Window
        {
            Title="MPC regional render qualification", Width=900, Height=600,
            WindowStartupLocation=WindowStartupLocation.CenterScreen, Content=viewport
        };

        int frames=0, state=0, requestedFrame=0;
        int positive=0, comparisons=0, motion=0;
        bool complete=false;
        Exception? failure=null;
        var reference=new Mask?[poses.Length];
        var elapsed=Stopwatch.StartNew();
        var stateClock=Stopwatch.StartNew();
        const int total=12;
        viewport.OnRendered+=(_,_)=>Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred+=(_,e)=>
        {
            Interlocked.CompareExchange(ref failure,e.Exception,null);
            e.Handled=true;
        };

        void Apply()
        {
            if(state==total)
            {
                model.IsRendering=false;
            }
            else
            {
                int region=state/poses.Length, poseIndex=state%poses.Length;
                var pose=poses[poseIndex];
                var scene=scenes[region];
                double o=offsets[region];
                var eye=region==0 ? pose.Eye : RegionalCameraFrame.LocalEye(scene.Candidate,
                    new(pose.Eye.X+o,pose.Eye.Y+o,pose.Eye.Z+o));
                if(eye!=pose.Eye) throw new InvalidOperationException("CP01_REGIONAL_CAMERA_EYE");
                model.Geometry=scene.Geometry;
                model.IsRendering=true;
                // No world-origin model transform. Camera and vertices are in
                // the very same local frame; directions are not translated.
                camera.Position=new Point3D(eye.X,eye.Y,eye.Z);
                camera.LookDirection=new Vector3D(pose.Look.X,pose.Look.Y,pose.Look.Z);
            }
            requestedFrame=Volatile.Read(ref frames);
            stateClock.Restart();
            viewport.RenderHost?.InvalidateRender();
        }

        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        timer.Tick+=(_,_) =>
        {
            try
            {
                if(Volatile.Read(ref failure) is { } error) throw error;
                if(elapsed.ElapsedMilliseconds>90000 || stateClock.ElapsedMilliseconds>12000)
                {
                    var timeoutHost=viewport.RenderHost;
                    Console.Error.WriteLine("CP01_REGIONAL_FRAME_TIMEOUT_DETAIL "+JsonSerializer.Serialize(new
                    {
                        state, frames=Volatile.Read(ref frames), requestedFrame,
                        hasDevice=timeoutHost?.Device is not null, triangles=timeoutHost?.RenderStatistics?.NumTriangles,
                        attached=model.SceneNode.IsAttached, renderable=model.SceneNode.IsRenderable,
                        visible=model.SceneNode.Visible, triangleInfo=viewport.ShowTriangleCountInfo
                    }));
                    throw new InvalidOperationException("CP01_REGIONAL_FRAME_TIMEOUT state="+state);
                }
                // Demand fresh frames after every transition, not merely a
                // prior ready frame from the reused viewport.
                viewport.RenderHost?.InvalidateRender();
                if(Volatile.Read(ref frames)<requestedFrame+2) return;
                var host=viewport.RenderHost;
                if(host is null || host.Device is null) return;
                if(state==total)
                {
                    if(model.SceneNode.Visible) return;
                    var empty=Capture(viewport,Path.Combine(directory,"regional-hidden.png"));
                    var baseline=reference[0] ?? throw new InvalidOperationException("CP01_REGIONAL_BASELINE");
                    if(empty.Width!=baseline.Width || empty.Height!=baseline.Height ||
                        empty.Count>empty.Blue.Length/1000 || baseline.Count<=10L*empty.Count)
                        throw new InvalidOperationException("CP01_REGIONAL_HIDDEN_CONTROL");
                    if(positive!=12 || comparisons!=8 || motion!=3)
                        throw new InvalidOperationException("CP01_REGIONAL_COUNTS");
                    complete=true;
                    timer.Stop();
                    window.Close();
                    return;
                }
                int region=state/poses.Length, poseIndex=state%poses.Length;
                if(!model.SceneNode.IsAttached || !model.SceneNode.IsRenderable ||
                    host.RenderStatistics?.NumTriangles!=scenes[region].Candidate.Plan.Source.TriangleCount ||
                    !ReferenceEquals(model.Geometry,scenes[region].Geometry)) return;
                var pose=poses[poseIndex];
                var mask=Capture(viewport,Path.Combine(directory,$"regional-{Regions[region]}-{pose.Name}.png"));
                if(mask.Count<mask.Blue.Length/100)
                    throw new InvalidOperationException("CP01_REGIONAL_INSUFFICIENT_PIXELS");
                double? overlap=null;
                if(region==0)
                {
                    reference[poseIndex]=mask;
                    if(poseIndex!=0)
                    {
                        var baseline=reference[0] ?? throw new InvalidOperationException("CP01_REGIONAL_BASELINE");
                        overlap=IntersectionOverUnion(baseline,mask);
                        // Prevent a frozen camera / stale image from passing.
                        if(overlap>=0.95) throw new InvalidOperationException("CP01_REGIONAL_MOTION_CONTROL "+pose.Name);
                        motion++;
                    }
                }
                else
                {
                    var baseline=reference[poseIndex] ?? throw new InvalidOperationException("CP01_REGIONAL_BASELINE");
                    overlap=IntersectionOverUnion(baseline,mask);
                    if(overlap<0.99) throw new InvalidOperationException("CP01_REGIONAL_PIXEL_MISMATCH "+pose.Name);
                    comparisons++;
                }
                positive++;
                Console.WriteLine("CP01_REGIONAL_FRAME_OBSERVED "+JsonSerializer.Serialize(new
                {
                    region=Regions[region], offsetMm=offsets[region], pose=pose.Name, spanMm=2*s,
                    frames=Volatile.Read(ref frames), requestedFrame, mask.Width, mask.Height,
                    bluePixels=mask.Count, overlap, triangles=host.RenderStatistics?.NumTriangles,
                    driver=effects.DriverType.ToString(), featureLevel=effects.Device?.FeatureLevel.ToString()
                }));
                state++;
                Apply();
            }
            catch(Exception e)
            {
                Interlocked.CompareExchange(ref failure,e,null);
                Console.Error.WriteLine(e);
                timer.Stop();
                window.Close();
            }
        };
        window.Closed+=(_,_)=>timer.Stop();
        Apply();
        timer.Start();
        app.Run(window);
        if(!complete || Volatile.Read(ref failure) is not null) return 1;
        Console.WriteLine("CP01_REGIONAL_FRAME_PASS positive=12 comparisons=8 motion=3 hidden=1 legacy_reject=2");
        if(v1Span.HasValue)
            Console.WriteLine("CP01_REGIONAL_V1_FRAME_PASS span_mm="+v1Span.Value);
        return 0;
    }

    private static Mask Capture(Viewport3DX viewport,string path)
    {
        var bitmap=HelixToolkit.Wpf.SharpDX.ViewportExtensions.RenderBitmap(viewport) ??
            throw new InvalidOperationException("CP01_REGIONAL_CAPTURE");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(path)) encoder.Save(stream);
        var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        int width=converted.PixelWidth,height=converted.PixelHeight;
        if(width<100 || height<100) throw new InvalidOperationException("CP01_REGIONAL_IMAGE_SIZE");
        int stride=checked(width*4);
        var pixels=new byte[checked(stride*height)];
        converted.CopyPixels(pixels,stride,0);
        var blue=new bool[checked(width*height)];
        int count=0;
        for(int i=0;i<blue.Length;i++)
        {
            int j=i*4;
            int b=pixels[j],g=pixels[j+1],r=pixels[j+2];
            if(b>=45 && b>r+30 && b>g+30) { blue[i]=true; count++; }
        }
        return new(width,height,blue,count);
    }

    private static double IntersectionOverUnion(Mask a,Mask b)
    {
        if(a.Width!=b.Width || a.Height!=b.Height)
            throw new InvalidOperationException("CP01_REGIONAL_IMAGE_DIMENSIONS");
        int intersection=0,union=0;
        for(int i=0;i<a.Blue.Length;i++)
        {
            if(a.Blue[i]&&b.Blue[i]) intersection++;
            if(a.Blue[i]||b.Blue[i]) union++;
        }
        if(union==0) throw new InvalidOperationException("CP01_REGIONAL_EMPTY_UNION");
        return (double)intersection/union;
    }
}
