using MPC.Mesh.Contract;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

// Independent octahedral hemisphere trim qualification, no producer call.
// The coarse facets do not claim full supporting-sphere chord qualification.
public sealed class GeneralizedSphereTrimTests
{
    private const double R=5,Chord=1.5;
    private static readonly MeshPoint N=new(2d/3,2d/3,1d/3),U=new(2d/3,-1d/3,-2d/3),V=new(-1d/3,2d/3,-2d/3);
    private readonly ITestOutputHelper output;
    public GeneralizedSphereTrimTests(ITestOutputHelper output)=>this.output=output;

    private sealed record Fixture(MeshPoint Center,MeshPoint Axis,MeshPoint Seam,MeshPoint Other,
        MeshPoint[] Positions,int[] Indices,int[] Faces)
    {
        internal MeshPoint Place(double x,double y,double h)=>new(
            Center.X+x*Seam.X+y*Other.X+h*Axis.X,
            Center.Y+x*Seam.Y+y*Other.Y+h*Axis.Y,
            Center.Z+x*Seam.Z+y*Other.Z+h*Axis.Z);
        internal MeshSnapshot Mesh()=>new(Guid.NewGuid(),MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp,Positions,Indices,faceIndices:Faces);
    }

    private static Fixture Make(int mode=1)
    {
        var f=new Fixture(mode==0?default:mode==1?new(11,-7,19):new(900000,-900000,900000),
            mode==0?new(0,0,1):N,mode==0?new(1,0,0):U,mode==0?new(0,1,0):V,
            new MeshPoint[6],Array.Empty<int>(),Array.Empty<int>());
        // Four exact equatorial cardinal points and the two poles.
        f.Positions[0]=f.Place(R,0,0);f.Positions[1]=f.Place(0,R,0);
        f.Positions[2]=f.Place(-R,0,0);f.Positions[3]=f.Place(0,-R,0);
        f.Positions[4]=f.Place(0,0,R);f.Positions[5]=f.Place(0,0,-R);
        var indices=new List<int>();var faces=new List<int>();
        for(int i=0;i<4;i++)
        {
            int j=(i+1)%4;
            indices.AddRange(new[]{i,j,4,j,i,5});faces.Add(0);faces.Add(1);
        }
        return f with {Indices=indices.ToArray(),Faces=faces.ToArray()};
    }
    private static IndependentTrimCoverage.FaceCoverage[] Verify(Fixture f,double chord=Chord)=>
        IndependentTrimCoverage.VerifyAnalyticSphere(f.Mesh(),f.Center,f.Axis,R,chord);
    private static void CheckAreas(IndependentTrimCoverage.FaceCoverage[] result)
    {
        Assert.Equal(2,result.Length);
        foreach(var f in result)
        {
            // Four analytically known octants per hemisphere, each pi*R²/2.
            Assert.InRange(Math.Abs(f.ProjectedArea-2*Math.PI*R*R),0,1e-6);
            Assert.InRange(Math.Abs(f.ExpectedArea-2*Math.PI*R*R),0,1e-6);
            Assert.Equal(4,f.BoundaryEdges);
        }
    }
    private static void Reject(string code,Action action)=>
        Assert.Equal(code,Assert.Throws<InvalidDataException>(action).Message);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void HemisphereCoverageIsIndependentOfEquatorAxisAndTranslation(int mode)
    {
        var f=Make(mode);var coverage=Verify(f);CheckAreas(coverage);
        Assert.Equal(8,f.Mesh().TriangleCount);
        string[] records=coverage.Select((x,i)=>FormattableString.Invariant(
            $"GENERALIZED_SPHERE_TRIM frame={mode} face={i} projected_mm2={x.ProjectedArea:R} analytic_mm2={x.ExpectedArea:R} boundary_edges={x.BoundaryEdges}")).ToArray();
        foreach(string line in records)output.WriteLine(line);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir,$"generalized-sphere-trim-frame-{mode}.txt"),records);
        }
    }

    [Fact]
    public void ReversedAndScaledAxisWorkWithConsistentHemisphereRoles()
    {
        var f=Make();
        CheckAreas(Verify(f with {Axis=new(-N.X,-N.Y,-N.Z),Faces=f.Faces.Select(x=>1-x).ToArray()}));
        CheckAreas(Verify(f with {Axis=new(3*N.X,3*N.Y,3*N.Z)}));
    }

    [Fact]
    public void WrongEquatorAndWrongHemisphereAssociationFailClosed()
    {
        var f=Make();
        Reject("V2_TRIM_VERTEX",()=>Verify(f with {Axis=U}));
        Reject("V2_TRIM_VERTEX",()=>Verify(f with {Axis=new(-N.X,-N.Y,-N.Z)}));
        Reject("V2_TRIM_VERTEX",()=>Verify(f with {Faces=f.Faces.Select(x=>1-x).ToArray()}));
    }

    [Fact]
    public void OffSphereAndShiftedEquatorVerticesAreRejected()
    {
        var f=Make();f.Positions[4]=f.Place(0,0,R+0.02);
        Reject("V2_TRIM_VERTEX",()=>Verify(f));
        f=Make();f.Positions[0]=f.Place(Math.Sqrt(R*R-0.1*0.1),0,0.1);
        Reject("V2_TRIM_VERTEX",()=>Verify(f));
    }

    [Fact]
    public void MissingAndDuplicatedTrianglesFailTopology()
    {
        var f=Make();
        Reject("V2_TRIM_TOPOLOGY",()=>Verify(f with {Indices=f.Indices[3..],Faces=f.Faces[1..]}));
        Reject("V2_TRIM_TOPOLOGY",()=>Verify(f with {Indices=f.Indices.Concat(f.Indices.Take(3)).ToArray(),Faces=f.Faces.Append(f.Faces[0]).ToArray()}));
    }

    [Fact]
    public void WrongWindingAndInsufficientEquatorChordFail()
    {
        var f=Make();
        Assert.True(R*(1-Math.Cos(Math.PI/4))>1.4);
        Reject("V2_TRIM_BOUNDARY_CHORD",()=>Verify(f,1.4));
        (f.Indices[1],f.Indices[2])=(f.Indices[2],f.Indices[1]);
        Reject("V2_TRIM_ORIENTATION",()=>Verify(f));
    }

    [Fact]
    public void InvalidReferenceScopeFailsClosed()
    {
        var f=Make();
        Reject("V2_TRIM_SCOPE",()=>Verify(f with {Axis=default}));
        Reject("V2_TRIM_SCOPE",()=>Verify(f with {Axis=new(double.NaN,0,1)}));
        Reject("V2_TRIM_SCOPE",()=>Verify(f with {Center=new(1000001,0,0)}));
        Reject("V2_TRIM_SCOPE",()=>Verify(f,R));
    }

    [Fact]
    public void WrongSphereCenterFailsAnalyticMembership()
    {
        var f=Make();Reject("V2_TRIM_VERTEX",()=>Verify(f with {Center=f.Place(1,0,0)}));
    }
}
