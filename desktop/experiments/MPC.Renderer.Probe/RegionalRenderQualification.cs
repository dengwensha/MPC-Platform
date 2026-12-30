using System;
using System.Linq;
using System.Numerics;
using HelixToolkit.SharpDX;
using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using MPC.StepMesh.Probe.Tests;

namespace MPC.Renderer.Probe;

// Independent dyadic oracle reads the actual Helix CPU geometry, not the
// producer's backing buffer. No WARP/pixel or hardware result is inferred.
internal static class RegionalRenderQualification
{
    private const double Q=1.0/1048576;
    private static readonly MeshProvenance Flat = new("probe.flat","1",MeshNormalPolicy.Flat,
        MeshSurfaceDeviationPolicy.PlanarNotApplicable);

    private static MeshSnapshot Plane(double offset, bool reverse=false, bool provenance=true)
    {
        MeshPoint[] points=[new(offset,offset,offset),new(offset+8*Q,offset,offset),new(offset,offset+1,offset)];
        int[] indices=reverse ? [0,2,1] : [0,1,2];
        MeshPoint[] normals=[new(0,0,1),new(0,0,1),new(0,0,1)];
        return provenance
            ? new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,points,indices,normals,[7],Flat)
            : new(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,points,indices,normals,[7]);
    }

    private static MeshGeometry3D Verify(SingleRegionPositionCandidate candidate,
        ParametricMeshProvenance? declaration=null,ParametricMeshProfile? cone=null)
    {
        var s=candidate.Plan.Source;
        var origin=candidate.Plan.Regions[0].Origin;
        var g=NeutralMeshAdapter.ConvertRegionalCandidate(candidate,declaration,cone);
        var p=g.Positions!;
        var n=g.Normals!;
        var ids=g.Indices!;
        if (p.Count!=s.Positions.Count || n.Count!=s.Normals.Count ||
            !ids.SequenceEqual(s.TriangleIndices))
            throw new InvalidOperationException("CP01_RENDER_LAYOUT");
        RegionalOracleVertex At(int i) => new(origin,p[i].X,p[i].Y,p[i].Z);
        for(int i=0;i<p.Count;i++)
        {
            var normal=s.Normals[i];
            if(!IndependentRegionalPrecisionOracle.PositionWithinBudget(s.Positions[i],At(i)) ||
                n[i]!=new Vector3((float)normal.X,(float)normal.Y,(float)normal.Z))
                throw new InvalidOperationException("CP01_RENDER_BUFFER");
        }
        for(int i=0;i<ids.Count;i+=3)
        {
            int a=ids[i],b=ids[i+1],c=ids[i+2];
            if(!IndependentRegionalPrecisionOracle.PreservesOrientation(s.Positions[a],s.Positions[b],s.Positions[c],
                At(a),At(b),At(c)))
                throw new InvalidOperationException("CP01_RENDER_ORIENTATION");
        }
        return g;
    }

    internal static void Run()
    {
        var reference=SingleRegionPositionCandidate.Create(Plane(0));
        var baseGeometry=Verify(reference);
        var basePositions=baseGeometry.Positions ?? throw new InvalidOperationException("CP01_RENDER_LAYOUT");
        foreach(double offset in new[]{900000d,-900000d})
        {
            var source=Plane(offset);
            Reject(()=>NeutralMeshAdapter.Convert(source,out _),"STEP_ADAPTER_FLOAT_WINDING");
            var candidate=SingleRegionPositionCandidate.Create(source);
            var g=Verify(candidate);
            var positions=g.Positions ?? throw new InvalidOperationException("CP01_RENDER_LAYOUT");
            if(!positions.SequenceEqual(basePositions) ||
                (float)candidate.Plan.Regions[0].Origin.X+positions[0].X !=
                (float)candidate.Plan.Regions[0].Origin.X+positions[1].X)
                throw new InvalidOperationException("CP01_RENDER_TRANSLATION_CONTROL");

            // Three eye/direction combinations, including pan and oblique
            // view. Independent origin-zero reference uses the known midpoint.
            var eyes=new[]{new MeshPoint(0,0,4),new MeshPoint(1,2,4),new MeshPoint(4,3,5)};
            var looks=new[]{new Vector3(0,0,-1),new Vector3(0,0,-1),new Vector3(-4,-3,-5)};
            for(int j=0;j<eyes.Length;j++)
            {
                var e=eyes[j];
                var local=RegionalCameraFrame.LocalEye(candidate,new(offset+e.X,offset+e.Y,offset+e.Z));
                var expected=new Vector3((float)(e.X-4*Q),(float)(e.Y-0.5),(float)e.Z);
                var eye=new Vector3((float)local.X,(float)local.Y,(float)local.Z);
                if(eye!=expected)
                    throw new InvalidOperationException("CP01_CAMERA_LOCAL_EYE");
                var projection=Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI/4,1.5f,0.01f,100f);
                var view=Matrix4x4.CreateLookAt(eye,eye+looks[j],Vector3.UnitY);
                var baseline=Matrix4x4.CreateLookAt(expected,expected+looks[j],Vector3.UnitY);
                var transformed=positions.Select(p=>Vector4.Transform(new Vector4(p,1),view*projection)).ToArray();
                var prior=basePositions.Select(p=>Vector4.Transform(new Vector4(p,1),baseline*projection)).ToArray();
                if(!transformed.SequenceEqual(prior) || transformed[0]==transformed[1] ||
                    transformed.Any(p=>!float.IsFinite(p.X)||!float.IsFinite(p.Y)||!float.IsFinite(p.Z)||!float.IsFinite(p.W)||p.W<=0))
                    throw new InvalidOperationException("CP01_CAMERA_CPU_PROJECTION");
            }
        }
        Reject(()=>NeutralMeshAdapter.ConvertRegionalCandidate(SingleRegionPositionCandidate.Create(Plane(900000,true))),
            "STEP_ADAPTER_FLOAT_WINDING");
        Reject(()=>NeutralMeshAdapter.ConvertRegionalCandidate(SingleRegionPositionCandidate.Create(Plane(0,false,false))),
            "STEP_ADAPTER_PROVENANCE_REQUIRED");
        foreach(double radius in new[]{2d,5d})
        {
            var (mesh,declaration)=MeshAdapterProbeAssertions.CreateSmallRadiusCylinder(radius);
            var c=SingleRegionPositionCandidate.Create(mesh);
            Verify(c,declaration);
            Verify(c,cone:declaration.RequestedProfile); // policy-route exercise, not real cone evidence
            Reject(()=>NeutralMeshAdapter.ConvertRegionalCandidate(c,Declaration(null)),"STEP_ADAPTER_FLOAT_WINDING");
            Reject(()=>NeutralMeshAdapter.ConvertRegionalCandidate(c,Declaration((radius==2?5:3)*Math.PI/180)),
                "STEP_ADAPTER_FLOAT_WINDING");
            Reject(()=>NeutralMeshAdapter.ConvertRegionalCandidate(c,auditedConeProfile:Declaration((radius==2?5:3)*Math.PI/180).RequestedProfile),
                "STEP_ADAPTER_FLOAT_WINDING");
            Reject(()=>NeutralMeshAdapter.ConvertRegionalCandidate(c,declaration,declaration.RequestedProfile),
                "STEP_ADAPTER_PROVENANCE_CONFLICT");
        }
        Console.WriteLine("CP01_REGIONAL_RENDER_CPU_PASS buffers=7 camera=6 negative=12");
    }

    private static ParametricMeshProvenance Declaration(double? angle) =>
        new(ParametricMeshProvenance.PrototypeProducerId,ParametricMeshProvenance.PrototypeProducerVersion,
            new ParametricMeshProfile(2,0.01,angle),0.01);

    private static void Reject(Action action,string expected)
    {
        try { action(); }
        catch(InvalidOperationException e) when(e.Message==expected) { return; }
        throw new InvalidOperationException("CP01_EXPECTED_"+expected);
    }
}
