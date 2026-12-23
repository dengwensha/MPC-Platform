using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.StepMesh.Probe.Tests;

public sealed class CanonicalPlanarFaceTessellatorTests
{
    [Fact]
    public void T101AllCanonicalFacesPreserveThreeDimensionalBoundaries()
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "TestData","Step","Golden","T101_BASIC_POCKET.step"));
        var imported = StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(imported.Succeeded, imported.DiagnosticCode);
        var geometry = Assert.IsType<StepCanonicalGeometryPreview>(imported.Geometry);
        var expected = new Dictionary<string,double>
        {
            ["#20"]=600,["#35"]=2000,["#42"]=1600,["#53"]=5600,["#132"]=2000,
            ["#162"]=400,["#192"]=2400,["#199"]=1600,["#211"]=8000,["#260"]=600,["#303"]=400
        };
        Assert.Equal(expected.Keys.OrderBy(x=>x),geometry.SourceFaces.Keys.OrderBy(x=>x));
        var shared = new Dictionary<Edge,List<(Guid Face,int Direction)>>(ReferenceEqualityComparer.Instance);
        double area=0, volume=0;
        int triangleCount=0,ordinal=0;
        foreach(var pair in geometry.SourceFaces.OrderBy(p=>p.Key,StringComparer.Ordinal))
        {
            Face face=pair.Value;
            var revision=Guid.NewGuid();
            var result=CanonicalPlanarFaceTessellator.Create(face,revision,ordinal);
            Assert.Equal(face.Id,result.FaceId);
            Assert.Equal(revision,result.Mesh.Revision);
            Assert.Equal(MeshLengthUnit.UnitlessSynthetic,result.Mesh.Unit);
            Assert.All(result.Mesh.FaceIndices,i=>Assert.Equal(ordinal,i));
            var mesh=result.Mesh;
            double faceArea=VerifyFace(face,mesh);
            Assert.InRange(Math.Abs(faceArea-expected[pair.Key]),0,1e-7);
            area+=faceArea;
            triangleCount+=mesh.TriangleCount;
            for(int i=0;i<mesh.TriangleIndices.Count;i+=3)
            {
                var a=mesh.Positions[mesh.TriangleIndices[i]];
                var b=mesh.Positions[mesh.TriangleIndices[i+1]];
                var c=mesh.Positions[mesh.TriangleIndices[i+2]];
                volume+=Dot(a,Cross(b,c))/6;
            }
            foreach(var loop in new[]{face.OuterLoopUse}.Concat(face.InnerLoopUses))
                foreach(var use in loop.Loop.EdgeUses)
                {
                    int sign=use.Direction==EdgeUseDirection.Forward?1:-1;
                    if(loop.Direction==LoopUseDirection.Reversed) sign=-sign;
                    if(!shared.TryGetValue(use.Edge,out var uses)) shared.Add(use.Edge,uses=[]);
                    uses.Add((face.Id,sign));
                }
            if(pair.Key=="#53")
            {
                Assert.Equal(8,mesh.TriangleCount);
                var outer=mesh.Positions.Take(4).Select(p=>new ContourPoint(p.X,p.Z)).ToArray();
                var hole=mesh.Positions.Skip(4).Select(p=>new ContourPoint(p.X,p.Z)).ToArray();
                int[] ix=mesh.TriangleIndices.ToArray();
                // Outward +Y is clockwise in XZ; match the independent XY oracle.
                for(int i=0;i<ix.Length;i+=3) (ix[i+1],ix[i+2])=(ix[i+2],ix[i+1]);
                BoundedContourTriangulatorTests.AssertGeometry(outer,hole,ix,5600,
                    [new(-50,-40),new(50,-40),new(50,40),new(-50,40)],
                    [new(-30,-20),new(30,-20),new(30,20),new(-30,20)]);
            }
            else Assert.Equal(2,mesh.TriangleCount);
            var repeat=CanonicalPlanarFaceTessellator.Create(face,Guid.NewGuid(),ordinal);
            Assert.Equal(StepMeshContentFingerprint.Compute(mesh),StepMeshContentFingerprint.Compute(repeat.Mesh));
            ordinal++;
        }
        Assert.Equal(24,shared.Count);
        Assert.All(shared.Values,uses=>
        {
            Assert.Equal(2,uses.Count);
            Assert.NotEqual(uses[0].Face,uses[1].Face);
            Assert.Equal(0,uses.Sum(u=>u.Direction));
        });
        Assert.Equal(28,triangleCount);
        Assert.InRange(Math.Abs(area-25200),0,1e-7);
        Assert.InRange(Math.Abs(volume-136000),0,1e-7);
        // No shell producer or viewer route has been changed in this increment.
    }

    [Fact]
    public void TiltedConcaveFacePreservesOriginalCoordinatesAndNormal()
    {
        // Right-handed axes U=(1,0,0), V=(0,3/5,4/5); U x V=(0,-4/5,3/5).
        Point3D P(double a,double b)=>new(10+a,20+0.6*b,30+0.8*b);
        Point3D[] points=[P(0,0),P(6,0),P(6,2),P(2,2),P(2,6),P(0,6)];
        var normal=new Vector3D(0,-0.8,0.6);
        var face=new Face(new Plane3D(P(0,0),normal),LoopFrom(points));
        var result=CanonicalPlanarFaceTessellator.Create(face,Guid.NewGuid(),4);
        Assert.Equal(face.Id,result.FaceId);
        Assert.Equal(4,result.Mesh.TriangleCount);
        Assert.InRange(Math.Abs(VerifyFace(face,result.Mesh)-20),0,1e-7);
        Assert.Equal(points.Select(Point),result.Mesh.Positions);
        Assert.All(result.Mesh.FaceIndices,i=>Assert.Equal(4,i));
    }

    [Fact]
    public void RejectsInconsistentWindingOffPlaneAndCancellation()
    {
        Point3D[] points=[new(0,0,0),new(4,0,0),new(4,4,0),new(0,4,0)];
        var plane=new Plane3D(points[0],new(0,0,1));
        var reversed=new Face(plane,LoopFrom(points),orientation:FaceOrientation.Reversed);
        Assert.Equal("FACE3D_WINDING",Assert.Throws<ArgumentException>(()=>
            CanonicalPlanarFaceTessellator.Create(reversed,Guid.NewGuid(),0)).Message);
        var offPlane=new Face(plane,LoopFrom([points[0],points[1],new(4,4,1),points[3]]));
        Assert.Equal("FACE3D_COPLANAR",Assert.Throws<ArgumentException>(()=>
            CanonicalPlanarFaceTessellator.Create(offPlane,Guid.NewGuid(),0)).Message);
        using var cts=new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>
            CanonicalPlanarFaceTessellator.Create(reversed,Guid.NewGuid(),0,cts.Token));
    }

    [Fact]
    public void T103PocketFloorRetainsAllThreeIslandBoundaries()
    {
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden",
            "T103_MULTIPLE_ISLANDS.step"));
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(result.Succeeded,result.DiagnosticCode);
        var geometry=Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
        var face=geometry.SourceFaces["#407"];
        Assert.Equal(3,face.InnerLoopUses.Count);
        var mesh=CanonicalPlanarFaceTessellator.Create(face,Guid.NewGuid(),0).Mesh;
        Assert.Equal(16,mesh.Positions.Count);
        Assert.Equal(20,mesh.TriangleCount);
        Assert.InRange(Math.Abs(VerifyFace(face,mesh)-5625),0,1e-7);
        // Outward +Y corresponds to CCW in the X,-Z coordinate frame.
        var p=mesh.Positions.Select(q=>new ContourPoint(q.X,-q.Z)).ToArray();
        var holes=Enumerable.Range(0,3).Select(i=>p.Skip(4+4*i).Take(4).ToArray()).ToArray();
        ContourPoint[] Rect(double x0,double y0,double x1,double y1)=>
            [new(x0,y0),new(x1,y0),new(x1,y1),new(x0,y1)];
        BoundedContourTriangulatorTests.AssertGeometryWithHoles(p.Take(4).ToArray(),holes,
            mesh.TriangleIndices.ToArray(),5625,Rect(-45,-35,45,35),
            [Rect(-37.5,-7.5,-22.5,7.5),Rect(-7.5,-7.5,7.5,7.5),Rect(22.5,-7.5,37.5,7.5)]);
    }

    private static Loop LoopFrom(Point3D[] points)
    {
        var vertices=points.Select(p=>new Vertex(p)).ToArray();
        return new Loop(vertices.Select((a,i)=>
        {
            var b=vertices[(i+1)%vertices.Length];
            var d=Sub(Point(b.Position),Point(a.Position));
            double length=Math.Sqrt(Dot(d,d));
            return new EdgeUse(new Edge(a,b,new Line3D(a.Position,new(d.X/length,d.Y/length,d.Z/length))));
        }));
    }

    private static double VerifyFace(Face face,MeshSnapshot mesh)
    {
        var plane=Assert.IsType<Plane3D>(face.Surface);
        double sign=face.Orientation==FaceOrientation.Forward?1:-1;
        var normal=new MeshPoint(sign*plane.Normal.X,sign*plane.Normal.Y,sign*plane.Normal.Z);
        Assert.All(mesh.Normals,n=>Assert.Equal(normal,n));
        var expected=new List<MeshPoint>();
        var border=new HashSet<(MeshPoint,MeshPoint)>();
        foreach(var loop in new[]{face.OuterLoopUse}.Concat(face.InnerLoopUses))
        {
            var points=loop.Loop.EdgeUses.Select(use=>Point(use.StartVertex.Position)).ToArray();
            if(loop.Direction==LoopUseDirection.Reversed) Array.Reverse(points);
            expected.AddRange(points);
            for(int i=0;i<points.Length;i++) Assert.True(border.Add((points[i],points[(i+1)%points.Length])));
        }
        Assert.Equal(expected,mesh.Positions);
        var edges=new Dictionary<(MeshPoint,MeshPoint),int>();
        double area=0;
        void Use(MeshPoint a,MeshPoint b)=>edges[(a,b)]=edges.GetValueOrDefault((a,b))+1;
        for(int i=0;i<mesh.TriangleIndices.Count;i+=3)
        {
            var a=mesh.Positions[mesh.TriangleIndices[i]];
            var b=mesh.Positions[mesh.TriangleIndices[i+1]];
            var c=mesh.Positions[mesh.TriangleIndices[i+2]];
            var cross=Cross(Sub(b,a),Sub(c,a));
            Assert.True(Dot(cross,normal)>0);
            area+=Math.Sqrt(Dot(cross,cross))/2;
            Use(a,b);Use(b,c);Use(c,a);
        }
        // Each effective canonical border is present in its correct direction;
        // every non-border triangle edge is paired by an opposite use.
        Assert.All(border,e=>
        {
            Assert.Equal(1,edges.GetValueOrDefault(e));
            Assert.Equal(0,edges.GetValueOrDefault((e.Item2,e.Item1)));
        });
        Assert.All(edges,e=>
        {
            Assert.Equal(1,e.Value);
            if(!border.Contains(e.Key)) Assert.Equal(1,edges.GetValueOrDefault((e.Key.Item2,e.Key.Item1)));
        });
        return area;
    }
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
}
