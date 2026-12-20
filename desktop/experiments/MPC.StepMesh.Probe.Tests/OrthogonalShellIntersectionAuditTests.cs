using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.PlanarFace.Probe;
using MPC.Topology.Primitives;

namespace MPC.StepMesh.Probe.Tests;

public sealed class OrthogonalShellIntersectionAuditTests
{
    [Fact]
    public void RealT001AndT101ExactGridAgreesWithIndependentAnalyticMeasures()
    {
        Check("T001_PRISM",6,23200,160000);
        Check("T101_BASIC_POCKET",46,25200,136000);
        static void Check(string fixture,int patches,double area,double volume)
        {
            var path=Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden",fixture+".step");
            var imported=StepCanonicalGeometryPreviewService.ImportCaptured(File.ReadAllBytes(path));
            Assert.True(imported.Succeeded,imported.DiagnosticCode);
            var geometry=Assert.IsType<StepCanonicalGeometryPreview>(imported.Geometry);
            var faces=geometry.Assembly.Solid.OuterShell.Faces.ToArray();
            ValidateFaces(faces);
            var result=OrthogonalShellIntersectionAudit.CheckAfterFaceValidation(faces);
            Assert.Equal(patches,result.Patches);
            Assert.Equal(2*patches,result.GridEdges);
            Assert.InRange(Math.Abs(result.Area-area),0,1e-7);
            Assert.InRange(Math.Abs(result.SignedVolume-volume),0,1e-7);
        }
    }

    [Fact]
    public void InterpenetrationCoplanarOverlapAndPinchedContactReject()
    {
        var box=Box(0,0,0);
        Reject(box.Concat(Box(1,1,1)).ToArray(),"ORTHO_GRID_EDGE_INCIDENCE");
        Reject(box.Concat(Box(2,0,0)).ToArray(),"ORTHO_COPLANAR_OVERLAP");
        Reject(box.Concat(Box(2,2,0)).ToArray(),"ORTHO_GRID_EDGE_INCIDENCE");
        Reject(box.Concat(Box(2,2,2)).ToArray(),"ORTHO_GRID_VERTEX_LINK");
        Reject(box.Concat(Box(3,3,3)).ToArray(),"ORTHO_GRID_DISCONNECTED");
        Reject(box.Take(5).ToArray(),"ORTHO_GRID_EDGE_INCIDENCE");
    }

    [Fact]
    public void RejectsAmbiguousLevelSpacingAndObliqueGeometryAndCancellation()
    {
        Reject(Box(0,0,0).Concat(Box(2+1e-9,0,0)).ToArray(),"ORTHO_LEVEL_SEPARATION");
        // Replace one box face by a valid tilted rectangle. It is outside
        // this exact orthogonal experiment regardless of other faces.
        Point3D[] p=[new(0,0,0),new(2,0,0),new(2,1.2,1.6),new(0,1.2,1.6)];
        var tilted=MakeFace(p,new(0,-0.8,0.6));
        Reject(Box(0,0,0).Take(5).Append(tilted).ToArray(),"ORTHO_AXIS");
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>
            OrthogonalShellIntersectionAudit.CheckAfterFaceValidation(Box(0,0,0),cts.Token));
    }

    private static void Reject(Face[] faces,string reason)
    {
        ValidateFaces(faces);
        Assert.Equal(reason,Assert.Throws<ArgumentException>(()=>
            OrthogonalShellIntersectionAudit.CheckAfterFaceValidation(faces)).Message);
    }

    private static void ValidateFaces(Face[] faces)
    {
        for(int i=0;i<faces.Length;i++)
            CanonicalPlanarFaceTessellator.Create(faces[i],Guid.NewGuid(),i);
    }

    // Independent boxes with no shared canonical topology between boxes.
    // Individual face validation succeeds; the geometric grid is responsible
    // for rejecting global intersections/contact (not reference identity).
    private static Face[] Box(double x,double y,double z)
    {
        Point3D[] p=[new(x,y,z),new(x+2,y,z),new(x+2,y+2,z),new(x,y+2,z),
            new(x,y,z+2),new(x+2,y,z+2),new(x+2,y+2,z+2),new(x,y+2,z+2)];
        int[][] loops=[[0,3,2,1],[4,5,6,7],[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7]];
        Vector3D[] normals=[new(0,0,-1),new(0,0,1),new(0,-1,0),new(1,0,0),new(0,1,0),new(-1,0,0)];
        return loops.Select((l,i)=>MakeFace(l.Select(j=>p[j]).ToArray(),normals[i])).ToArray();
    }

    private static Face MakeFace(Point3D[] p,Vector3D normal)
    {
        var vertices=p.Select(q=>new Vertex(q)).ToArray();
        var loop=new Loop(vertices.Select((a,i)=>
        {
            var b=vertices[(i+1)%vertices.Length];
            double x=b.Position.X-a.Position.X,y=b.Position.Y-a.Position.Y,z=b.Position.Z-a.Position.Z;
            double length=Math.Sqrt(x*x+y*y+z*z);
            return new EdgeUse(new Edge(a,b,new Line3D(a.Position,new(x/length,y/length,z/length))));
        }));
        return new Face(new Plane3D(p[0],normal),loop);
    }
}
