using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using MPC.StepMesh.Probe.Tests;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using GpuBuffer = SharpDX.Direct3D11.Buffer;

namespace MPC.Renderer.Probe;

// Actual D3D11 arithmetic readback, not a graphics pipeline or Viewer
// implementation. All input values are uploaded; no compile-time fixture
// constant folding. WARP explicitly selected; no hardware claim.
internal static class RegionalGpuArithmeticQualification
{
    private const double Q=1.0/1048576;
    private const double O=900000;
    private const string Shader = """
        RWStructuredBuffer<float4> data : register(u0);
        float SeparateDot(float3 h, float3 l, float4 c)
        {
            precise float hx = h.x*c.x;
            precise float hy = h.y*c.y;
            precise float hz = h.z*c.z;
            precise float lx = l.x*c.x;
            precise float ly = l.y*c.y;
            precise float lz = l.z*c.z;
            precise float hs = (hx+hy)+hz;
            precise float ls = (lx+ly)+lz;
            precise float result = (hs+ls)+c.w;
            return result;
        }
        float4 Project(float3 h, float3 l, float4 a, float4 b, float4 c, float4 d)
        {
            precise float4 r = float4(SeparateDot(h,l,a), SeparateDot(h,l,b),
                SeparateDot(h,l,c), SeparateDot(h,l,d));
            return r;
        }
        [numthreads(1,1,1)]
        void main(uint3 id : SV_DispatchThreadID)
        {
            uint count, stride;
            data.GetDimensions(count,stride);
            uint cases = count/8u;
            if(id.x>=cases || stride!=16u) return;
            uint i=id.x*6u;
            float3 h=data[i].xyz, l=data[i+1u].xyz;
            float4 a=data[i+2u], b=data[i+3u], c=data[i+4u], d=data[i+5u];
            precise float4 r = Project(h,l,a,b,c,d);
            precise float3 flat=h+l;
            precise float4 f = Project(flat,float3(0,0,0),a,b,c,d);
            uint at=cases*6u+id.x*2u;
            data[at]=r;
            data[at+1u]=f;
        }
        """;

    private sealed record Case(string Label,RegionalCompensatedPoint Point,Matrix4x4 Matrix);
    private sealed record Result(Vector4 Compensated,Vector4 Flat);

    private static RegionalCompensatedPoint At(AdaptiveRegionalPositionCandidate c,int region,int sourceIndex,MeshPoint anchor)
    {
        var b=c.Buffers[region];
        for(int i=0;i<b.SourceIndices.Count;i++)
            if(b.SourceIndices[i]==sourceIndex)
                return RegionalCompensatedCameraCandidate.Prepare(c.Plan.Regions[region].Origin,anchor).Compose(b.Positions[i]);
        throw new InvalidOperationException("CP01_GPU_SOURCE_INDEX");
    }

    private static (Vector3 H,Vector3 L) Parts(RegionalCompensatedPoint p)=>
        (new(p.X.High,p.Y.High,p.Z.High),new(p.X.Low,p.Y.Low,p.Z.Low));

    private static IndependentRegionalClipOracle.Clip Exact(Case c)
    {
        var (h,l)=Parts(c.Point);
        return IndependentRegionalClipOracle.Evaluate(h,l,c.Matrix);
    }

    private static Case[] Cases()
    {
        var separated=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(-O,-O,1),new(-O+8*Q,-O,1),new(-O,-O+1,1),
             new(O,O,1),new(O+8*Q,O,1),new(O,O+1,1)],
            [0,1,2,3,4,5],Enumerable.Repeat(new MeshPoint(0,0,1),6).ToArray(),[4,7]);
        var split=AdaptiveRegionalPositionCandidate.Create(separated);
        if(split.Plan.Regions.Count!=2) throw new InvalidOperationException("CP01_GPU_PARTITION");
        float t=MathF.Sqrt(0.5f),scale=MathF.ScaleB(1,35);
        var oblique=new Matrix4x4(t*scale,0,t,t,-t*scale,0,t,t,0,1,0,0,0,0,-1,0);
        var cases=new List<Case>
        {
            new("oblique-a",At(split,1,3,default),oblique),
            new("oblique-b",At(split,1,4,default),oblique)
        };
        var connected=new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
            [new(0,0,0),new(0,1,0),new(-O+32*Q,0,0),new(O+64*Q,1,0)],
            [0,1,2,1,0,3],Enumerable.Repeat(new MeshPoint(0,0,1),4).ToArray(),[4,7]);
        var shared=AdaptiveRegionalPositionCandidate.Create(connected);
        if(shared.Plan.Regions.Count!=2) throw new InvalidOperationException("CP01_GPU_PARTITION");
        var anchor=new MeshPoint(128+41*Q,0,0);
        var seam=new Matrix4x4(3,-2,0,0,2,3,0,0,0,0,1,1,0,0,2,4);
        for(int i=0;i<2;i++)
        {
            cases.Add(new("seam-"+i+"-left",At(shared,0,i,anchor),seam));
            cases.Add(new("seam-"+i+"-right",At(shared,1,i,anchor),seam));
        }
        double large=Math.ScaleB(1,60);
        var cancel=RegionalCompensatedCameraCandidate.Prepare(new(large,1,-large),default).Compose(default);
        cases.Add(new("cancellation",cancel,new Matrix4x4(1,0,0,0,1,0,0,0,1,0,0,0,0,0,0,1)));
        var depth=RegionalCompensatedCameraCandidate.Prepare(new(0,0,O),default);
        foreach(bool reverse in new[]{false,true})
        {
            const float near=1,far=2000000;
            float a=reverse?-near/(far-near):far/(far-near);
            float b=reverse?near*far/(far-near):-near*far/(far-near);
            var m=new Matrix4x4(1,0,0,0,0,1,0,0,0,0,a,1,0,0,b,0);
            string label=reverse?"reverse-depth":"standard-depth";
            cases.Add(new(label+"-a",depth.Compose(default),m));
            cases.Add(new(label+"-b",depth.Compose(new(0,0,(float)(8*Q))),m));
        }
        return cases.ToArray();
    }

    private static Result[] Dispatch(Case[] cases)
    {
        // 6 input vectors and 2 output vectors per case; one structured UAV.
        // Each thread reads its own immutable input range and writes its own output.
        var data=new Vector4[checked(cases.Length*8)];
        for(int i=0;i<cases.Length;i++)
        {
            var (h,l)=Parts(cases[i].Point);
            var m=cases[i].Matrix;
            int at=6*i;
            data[at]=new(h,0); data[at+1]=new(l,0);
            data[at+2]=new(m.M11,m.M21,m.M31,m.M41);
            data[at+3]=new(m.M12,m.M22,m.M32,m.M42);
            data[at+4]=new(m.M13,m.M23,m.M33,m.M43);
            data[at+5]=new(m.M14,m.M24,m.M34,m.M44);
        }
        // Sentinel outputs must be overwritten by the GPU.
        for(int i=6*cases.Length;i<data.Length;i++) data[i]=new(float.NaN);
        using var device=new Device(DriverType.Warp,DeviceCreationFlags.None,FeatureLevel.Level_11_0);
        using var context=device.ImmediateContext;
        using var compiled=ShaderBytecode.Compile(Shader,"main","cs_5_0",ShaderFlags.OptimizationLevel3);
        using var shader=new ComputeShader(device,compiled);
        using var gpu=GpuBuffer.Create(device,BindFlags.UnorderedAccess,data,
            optionFlags:ResourceOptionFlags.BufferStructured,structureByteStride:16);
        using var view=new UnorderedAccessView(device,gpu,new UnorderedAccessViewDescription
        {
            Format=SharpDX.DXGI.Format.Unknown, Dimension=UnorderedAccessViewDimension.Buffer,
            Buffer=new UnorderedAccessViewDescription.BufferResource { FirstElement=0,ElementCount=data.Length }
        });
        using var staging=new GpuBuffer(device,new BufferDescription
        {
            SizeInBytes=checked(16*data.Length),Usage=ResourceUsage.Staging,BindFlags=BindFlags.None,
            CpuAccessFlags=CpuAccessFlags.Read,OptionFlags=ResourceOptionFlags.None,StructureByteStride=0
        });
        context.ComputeShader.Set(shader);
        context.ComputeShader.SetUnorderedAccessView(0,view);
        context.Dispatch(cases.Length,1,1);
        context.ComputeShader.SetUnorderedAccessView(0,null);
        context.CopyResource(gpu,staging);
        _=context.MapSubresource(staging,MapMode.Read,MapFlags.None,out var stream);
        Vector4[] read;
        try { using(stream) read=stream.ReadRange<Vector4>(data.Length); }
        finally { context.UnmapSubresource(staging,0); }
        for(int i=0;i<6*cases.Length;i++)
            if(read[i]!=data[i]) throw new InvalidOperationException("CP01_GPU_INPUT_MUTATION");
        Console.WriteLine("CP01_GPU_DEVICE "+device.FeatureLevel+" Warp");
        return Enumerable.Range(0,cases.Length).Select(i=>new Result(
            read[6*cases.Length+2*i],read[6*cases.Length+2*i+1])).ToArray();
    }

    private static bool Finite(Vector4 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z)&&float.IsFinite(v.W);

    private static void Require(bool condition,string code)
    {
        if(!condition) throw new InvalidOperationException("CP01_GPU_"+code);
    }

    internal static int Run()
    {
        var cases=Cases();
        Require(cases.Length==11,"CASE_COUNT");
        var results=Dispatch(cases);
        var exact=cases.Select(Exact).ToArray();
        for(int i=0;i<cases.Length;i++)
        {
            var r=results[i];
            Require(Finite(r.Compensated)&&Finite(r.Flat),"READBACK_NONFINITE_"+cases[i].Label);
            // Log actual and independent rounded clip components as arrays.
            static float[] Values(Vector4 v)=>[v.X,v.Y,v.Z,v.W];
            Console.WriteLine("CP01_GPU_ARITHMETIC_OBSERVED "+JsonSerializer.Serialize(new
            {
                label=cases[i].Label,compensated=Values(r.Compensated),flattened=Values(r.Flat),
                exactClip=Values(exact[i].Rounded())
            }));
        }
        // Positive selected oblique witness, and premature flatten negative.
        Require(results[0].Compensated==exact[0].Rounded()&&results[1].Compensated==exact[1].Rounded(),"OBLIQUE_CLIP");
        Require(results[0].Compensated.X==0&&results[1].Compensated.X/results[1].Compensated.W>0.14f&&
            results[1].Compensated.X/results[1].Compensated.W<0.15f,"OBLIQUE_DETAIL");
        Require(results[0].Flat==results[1].Flat,"FLATTEN_NEGATIVE");
        // Seam equality survives canonical input; separately prove this
        // limited float dot is not correctly rounded for the seam witness.
        for(int i=2;i<6;i+=2)
        {
            Require(exact[i]==exact[i+1]&&results[i].Compensated==results[i+1].Compensated,"SEAM_EQUALITY");
            Require(results[i].Compensated.X!=exact[i].Rounded().X,"SEAM_ROUNDING_NEGATIVE");
        }
        Require(exact[6].Rounded().X==1f&&results[6].Compensated.X==0f,"CANCELLATION_NEGATIVE");
        for(int i=7;i<11;i+=2)
        {
            var a=exact[i]; var b=exact[i+1];
            Require(a.W>0&&b.W>0&&(a.Z*b.W).CompareTo(b.Z*a.W)==(i==7?-1:1),"DEPTH_ORDER");
            var x=results[i].Compensated; var y=results[i+1].Compensated;
            Require(x.W>0&&x.W==y.W&&x.Z==y.Z&&x.Z/x.W>=0&&x.Z/x.W<=1,"DEPTH_COLLAPSE_NEGATIVE");
        }
        Console.WriteLine("CP01_REGIONAL_GPU_ARITHMETIC_PASS cases=11 oblique=2 seams=2 flatten=1 rounding=2 cancellation=1 depth=2");
        return 0;
    }
}
