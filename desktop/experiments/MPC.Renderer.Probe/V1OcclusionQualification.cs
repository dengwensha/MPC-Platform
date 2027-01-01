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
using RenderGeometry = HelixToolkit.SharpDX.MeshGeometry3D;

namespace MPC.Renderer.Probe;

// Existing Helix viewport, known common local frame, two opaque planes.
// This characterizes actual visibility, not a new tolerance or admission route.
internal static class V1OcclusionQualification
{
    private static readonly double[] Gaps=[8,1,0.125,0.015625];
    private const int SampleRadius=4;
    private const int SampleCount=81;
    private sealed record Pair(RenderGeometry Front,RenderGeometry Back);
    private sealed record State(string Name,int Zoom,int GapIndex,bool BlueFront,bool Single,bool Hidden);
    private sealed record Sample(int Blue,int Red,int Pixels);

    private static RenderGeometry Plane(double span,double z)
    {
        double h=span/2;
        var mesh=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(-h,-h,z),new(h,-h,z),new(h,h,z),new(-h,h,z)],
            [0,1,2,0,2,3],[new(0,0,1),new(0,0,1),new(0,0,1),new(0,0,1)],[1,1],
            new MeshProvenance("probe.flat","1",MeshNormalPolicy.Flat,MeshSurfaceDeviationPolicy.PlanarNotApplicable));
        var geometry=NeutralMeshAdapter.Convert(mesh,out double error);
        if(error!=0) throw new InvalidOperationException("CP01_OCCLUSION_FIXTURE");
        return geometry;
    }

    internal static int Run(int span) => RunCore(span,false);

    // Narrow counterfactual: change only the clipping planes in the same
    // 5000 mm analytic scene. This is not a product camera policy.
    internal static int RunTight() => RunCore(5000,true);

    private static int RunCore(int span,bool tight)
    {
        if(span is not (100 or 5000)) throw new InvalidOperationException("CP01_OCCLUSION_SPAN");
        var root=Environment.GetEnvironmentVariable("MPC_RENDER_EVIDENCE_DIR") ??
            throw new InvalidOperationException("Missing occlusion evidence directory.");
        var directory=Path.Combine(root,"regional-v1-occlusion-"+span+(tight?"-tight":""));
        Directory.CreateDirectory(directory);
        var pairs=new Pair[Gaps.Length];
        for(int i=0;i<Gaps.Length;i++) pairs[i]=new(Plane(span,Gaps[i]/2),Plane(span,-Gaps[i]/2));

        var states=new List<State>();
        for(int zoom=0;zoom<2;zoom++)
        {
            states.Add(new("blue-only",zoom,0,true,true,false));
            states.Add(new("red-only",zoom,0,false,true,false));
            for(int i=0;i<Gaps.Length;i++)
            {
                states.Add(new("pair-"+i+"-blue-front",zoom,i,true,false,false));
                states.Add(new("pair-"+i+"-red-front",zoom,i,false,false,false));
            }
        }
        states.Add(new("hidden",0,0,true,false,true));

        // Product FitCamera distance/near/far proportions, with a controlled
        // top view instead of its default oblique direction. Zoom keeps the
        // fit clipping planes, as this probe does not call FitCamera again.
        double distance=Math.Sqrt(2)*span/2*3.5;
        double near=distance/1000,far=distance*10;
        var app=new Application();
        using var effects=new DefaultEffectsManager();
        var camera=new PerspectiveCamera { FieldOfView=45,UpDirection=new Vector3D(0,1,0),
            NearPlaneDistance=near,FarPlaneDistance=far };
        using var viewport=new Viewport3DX
        {
            EffectsManager=effects,Camera=camera,ModelUpDirection=new Vector3D(0,0,1),
            BackgroundColor=Colors.WhiteSmoke,EnableSwapChainRendering=false,
            ShowViewCube=false,ShowCoordinateSystem=false,ShowTriangleCountInfo=true,
            IsInertiaEnabled=false,InfiniteSpin=false
        };
        var blue=new MeshGeometryModel3D { Material=PhongMaterials.Blue };
        var red=new MeshGeometryModel3D { Material=PhongMaterials.Red };
        viewport.Items.Add(new AmbientLight3D { Color=Colors.DimGray });
        viewport.Items.Add(new DirectionalLight3D { Color=Colors.White,Direction=new Vector3D(-4,-3,-5) });
        viewport.Items.Add(blue); viewport.Items.Add(red);
        var window=new Window { Title="MPC V1 occlusion qualification",Width=900,Height=600,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=viewport };

        int frames=0,index=0,requestedFrame=0,singleControls=0,wideControls=0,nearObserved=0;
        bool complete=false;
        Exception? failure=null;
        var elapsed=Stopwatch.StartNew();
        var stateClock=Stopwatch.StartNew();
        viewport.OnRendered+=(_,_)=>Interlocked.Increment(ref frames);
        viewport.RenderExceptionOccurred+=(_,e)=>
        {
            Interlocked.CompareExchange(ref failure,e.Exception,null);
            e.Handled=true;
        };

        void Apply()
        {
            var s=states[index];var pair=pairs[s.GapIndex];
            double eye=s.Zoom==0?distance:distance/16;
            camera.Position=new Point3D(0,0,eye);
            camera.LookDirection=new Vector3D(0,0,-eye);
            if(tight)
            {
                // All tested plane vertices have camera depth eye ± 4 mm.
                // Strict margins bound the complete depth interval even at
                // zoom; no depth clipping is used to hide the rear plane.
                double half=span/2.0;
                var bounds=new MeshBounds(new(-half,-half,-4),new(half,half,4));
                if(!CameraDepthRangeCandidate.TryCreate(bounds,new(0,0,eye),new(0,0,-eye),out var depth))
                    throw new InvalidOperationException("CP01_OCCLUSION_TIGHT_CLIP_PROOF");
                near=depth.Near;far=depth.Far;
                if(!(0<near&&near<eye-4&&eye+4<far))
                    throw new InvalidOperationException("CP01_OCCLUSION_TIGHT_REFERENCE");
                if(near>=camera.FarPlaneDistance) camera.FarPlaneDistance=far;
                camera.NearPlaneDistance=near;
                camera.FarPlaneDistance=far;
            }
            blue.Geometry=s.BlueFront?pair.Front:pair.Back;
            red.Geometry=s.BlueFront?pair.Back:pair.Front;
            blue.IsRendering=!s.Hidden&&(!s.Single||s.BlueFront);
            red.IsRendering=!s.Hidden&&(!s.Single||!s.BlueFront);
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
                if(elapsed.ElapsedMilliseconds>90000||stateClock.ElapsedMilliseconds>12000)
                    throw new InvalidOperationException("CP01_OCCLUSION_TIMEOUT state="+index);
                viewport.RenderHost?.InvalidateRender();
                if(Volatile.Read(ref frames)<requestedFrame+2) return;
                var host=viewport.RenderHost;
                if(host is null||host.Device is null) return;
                var s=states[index];
                bool blueExpected=!s.Hidden&&(!s.Single||s.BlueFront);
                bool redExpected=!s.Hidden&&(!s.Single||!s.BlueFront);
                if(blue.SceneNode.Visible!=blueExpected||red.SceneNode.Visible!=redExpected) return;
                if(blueExpected&&(!blue.SceneNode.IsAttached||!blue.SceneNode.IsRenderable)) return;
                if(redExpected&&(!red.SceneNode.IsAttached||!red.SceneNode.IsRenderable)) return;
                if(!s.Hidden&&host.RenderStatistics?.NumTriangles!=(s.Single?2:4)) return;
                var sample=Capture(viewport,Path.Combine(directory,$"z{s.Zoom}-{s.Name}.png"));
                int front=s.BlueFront?sample.Blue:sample.Red;
                int back=s.BlueFront?sample.Red:sample.Blue;
                if(s.Hidden)
                {
                    if(sample.Blue!=0||sample.Red!=0||singleControls!=4||wideControls!=4||nearObserved!=12)
                        throw new InvalidOperationException("CP01_OCCLUSION_HIDDEN_OR_COUNT");
                    complete=true;timer.Stop();window.Close();return;
                }
                if(front+back<SampleCount-6) throw new InvalidOperationException("CP01_OCCLUSION_COLOR_COVERAGE");
                string result=front==SampleCount?"FRONT_VISIBLE":back==SampleCount?"BACK_VISIBLE":"MIXED_OR_UNRESOLVED";
                if(s.Single||s.GapIndex==0)
                {
                    if(result!="FRONT_VISIBLE") throw new InvalidOperationException("CP01_OCCLUSION_POSITIVE_CONTROL "+s.Name);
                    if(s.Single) singleControls++; else wideControls++;
                }
                else nearObserved++; // report actual result; not a product acceptance pass
                Console.WriteLine("CP01_V1_OCCLUSION_OBSERVED "+JsonSerializer.Serialize(new
                {
                    spanMm=span, zoom=s.Zoom, eyeMm=s.Zoom==0?distance:distance/16, nearMm=near,farMm=far,
                    clipPolicy=tight?"FIXTURE_TIGHT":"FIT_BASELINE",
                    gapMm=Gaps[s.GapIndex],single=s.Single,frontColor=s.BlueFront?"blue":"red",
                    sample.Blue,sample.Red,sample.Pixels,result,frames=Volatile.Read(ref frames),requestedFrame,
                    driver=effects.DriverType.ToString(),featureLevel=effects.Device?.FeatureLevel.ToString()
                }));
                if(tight&&result!="FRONT_VISIBLE")
                    throw new InvalidOperationException("CP01_OCCLUSION_TIGHT_FRONT "+s.Name);
                index++;Apply();
            }
            catch(Exception e)
            {
                Interlocked.CompareExchange(ref failure,e,null);
                Console.Error.WriteLine(e);timer.Stop();window.Close();
            }
        };
        window.Closed+=(_,_)=>timer.Stop();
        Apply();timer.Start();app.Run(window);
        if(!complete||Volatile.Read(ref failure) is not null) return 1;
        Console.WriteLine("CP01_V1_OCCLUSION_OBSERVATION_PASS span_mm="+span+" single=4 wide=4 near_observed=12 hidden=1");
        if(tight) Console.WriteLine("CP01_V1_OCCLUSION_TIGHT_PASS span_mm=5000 front=20 hidden=1");
        return 0;
    }

    private static Sample Capture(Viewport3DX viewport,string path)
    {
        var bitmap=HelixToolkit.Wpf.SharpDX.ViewportExtensions.RenderBitmap(viewport) ??
            throw new InvalidOperationException("CP01_OCCLUSION_CAPTURE");
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(path)) encoder.Save(stream);
        var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        int w=converted.PixelWidth,h=converted.PixelHeight;
        if(w<100||h<100) throw new InvalidOperationException("CP01_OCCLUSION_IMAGE_SIZE");
        int stride=checked(w*4);
        var pixels=new byte[checked(stride*h)];
        converted.CopyPixels(pixels,stride,0);
        int blue=0,red=0;
        for(int y=h/2-SampleRadius;y<=h/2+SampleRadius;y++)
            for(int x=w/2-SampleRadius;x<=w/2+SampleRadius;x++)
            {
                int at=y*stride+x*4;
                int b=pixels[at],g=pixels[at+1],r=pixels[at+2];
                if(b>=45&&b>r+30&&b>g+30) blue++;
                if(r>=45&&r>b+30&&r>g+30) red++;
            }
        return new(blue,red,SampleCount);
    }
}
