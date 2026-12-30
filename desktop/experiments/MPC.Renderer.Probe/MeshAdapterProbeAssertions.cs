using System;
using System.Numerics;
using System.Collections.Generic;
using System.Linq;
using HelixToolkit.SharpDX;
using MPC.Mesh.Contract;

namespace MPC.Renderer.Probe;

// Probe-only assertions; not part of the reusable adapter.
internal static class MeshAdapterProbeAssertions
{
    // Fixed fixture assertions independent of the adapter's cross-product implementation.
    internal static void VerifyReferenceCube(MeshSnapshot snapshot, MeshGeometry3D geometry)
    {
        var positions = geometry.Positions ?? throw new InvalidOperationException("Missing render positions.");
        var indices = geometry.Indices ?? throw new InvalidOperationException("Missing render indices.");
        var normals = geometry.Normals ?? throw new InvalidOperationException("Missing render normals.");
        if (snapshot.Positions.Count != 8 || snapshot.TriangleCount != 12 ||
            snapshot.FaceIndices.Count != 12 || positions.Count != 36 ||
            indices.Count != 36 || normals.Count != 36)
            throw new InvalidOperationException("Unexpected adapter cube cardinality.");

        Vector3[] expected =
        [
            -Vector3.UnitZ, Vector3.UnitZ, -Vector3.UnitY,
            Vector3.UnitX, Vector3.UnitY, -Vector3.UnitX
        ];
        for (int i = 0; i < indices.Count; i++)
        {
            var p = snapshot.Positions[snapshot.TriangleIndices[i]];
            if (indices[i] != i || positions[i] != new Vector3((float)p.X, (float)p.Y, (float)p.Z) ||
                snapshot.FaceIndices[i / 3] != i / 6 || normals[i] != expected[i / 6])
                throw new InvalidOperationException("Adapter cube coordinates, ordering or normals differ.");
        }
    }

    internal static void VerifyRejections()
    {
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        int[] indices = [0, 1, 2];
        var revision = new Guid("a55a23b2-1b98-45df-9abe-c5e572bd41ed");
        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, points, indices), "MESH_ADAPTER_UNSUPPORTED_INPUT");
        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, points, indices,
            [new(0, 0, 1), new(0, 0, 1), new(0, 0, 1)]), "MESH_ADAPTER_UNSUPPORTED_INPUT");
        points[1] = new MeshPoint(0.1, 0, 0);
        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, points, indices), "MESH_ADAPTER_PRECISION");
    }

    // Independent non-T001 input: inclined triangle with fractional mm coordinates.
    // Verify both buffers and guards without STEP evidence or environment variables.
    internal static void VerifyGeneralMillimetreInput()
    {
        var revision = new Guid("d6f4865e-f706-442c-8cc8-2be702caed2e");
        MeshPoint[] points = [new(0.1, 0, 0), new(1.1, 0, 0), new(0.1, 1, 1)];
        int[] indices = [0, 1, 2];
        double component = 1 / Math.Sqrt(2);
        MeshPoint n = new(0, -component, component);
        MeshPoint[] normals = [n, n, n];
        MeshSnapshot Create(MeshPoint[] p, int[] i, MeshPoint[] ns,
            MeshLengthUnit unit = MeshLengthUnit.Millimetre) =>
            unit == MeshLengthUnit.Millimetre
                ? new(revision, unit, MeshCoordinateFrame.RightHandedZUp, p, i, ns, [7],
                    new MeshProvenance("probe.flat", "1", MeshNormalPolicy.Flat, MeshSurfaceDeviationPolicy.PlanarNotApplicable))
                : new(revision, unit, MeshCoordinateFrame.RightHandedZUp, p, i, ns, [7]);

        var snapshot = Create(points, indices, normals);
        var geometry = NeutralMeshAdapter.Convert(snapshot, out double error);
        var rp = geometry.Positions ?? throw new InvalidOperationException("Missing positions.");
        var ri = geometry.Indices ?? throw new InvalidOperationException("Missing indices.");
        var rn = geometry.Normals ?? throw new InvalidOperationException("Missing normals.");
        double expectedError = Math.Max(Math.Abs((double)(float)0.1 - 0.1),
            Math.Abs((double)(float)1.1 - 1.1));
        if (rp.Count != 3 || ri.Count != 3 || rn.Count != 3 ||
            error != expectedError || error <= 0 || error > 1e-5 ||
            snapshot.Revision != revision || snapshot.FaceIndices[0] != 7)
            throw new InvalidOperationException("GENERAL_ADAPTER_CARDINALITY");
        for (int i = 0; i < 3; i++)
        {
            var point = points[i];
            if (rp[i] != new Vector3((float)point.X, (float)point.Y, (float)point.Z) ||
                ri[i] != indices[i] || rn[i] != new Vector3(0, (float)-component, (float)component) ||
                snapshot.Positions[i] != point || snapshot.Normals[i] != n ||
                snapshot.TriangleIndices[i] != indices[i])
                throw new InvalidOperationException("GENERAL_ADAPTER_BUFFER");
        }

        ExpectRejection(Create(points, [0, 2, 1], normals), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create(points, indices, [n, n, new(0, 0, 1)]), "STEP_ADAPTER_NORMAL_POLICY");
        ExpectRejection(Create(points, indices, [new(0, 0, 2), new(0, 0, 2), new(0, 0, 2)]),
            "STEP_ADAPTER_INVALID_NORMAL");
        ExpectRejection(Create([new(1024.00003, 0, 0), new(1025, 0, 0), new(1024, 1, 1)],
            indices, normals), "STEP_ADAPTER_PRECISION");
        ExpectRejection(Create([new(1, 0, 0), new(1.00000001, 0, 0), new(1, 1, 1)],
            indices, normals), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create(points, indices, normals, MeshLengthUnit.Metre),
            "MESH_ADAPTER_UNSUPPORTED_INPUT");
        Console.WriteLine("GENERAL_MESH_ADAPTER_PASS positive=1 negative=6");
        VerifySmoothMillimetreInput();
        VerifyDeclaredNormalPolicy();
        VerifyParametricDeclaration();
        VerifySmallRadiusNormalBoundary();
        VerifyExplicitParametricAngles();
        VerifyWorldCoordinatePrecision();
    }

    // Independent axis-aligned synthetic plane at z=offset. Exact binary
    // width units (2^-20 mm) permit independent area/error expectations.
    // This is adapter characterization, not STEP, mesh healing or rendering.
    internal static void VerifyWorldCoordinatePrecision()
    {
        const double q = 1048576.0;
        var cases = new (string Label, int Offset, int Width, int Rounded, int Error, string Expected)[]
        {
            ("origin-unit", 0, 1048576, 1048576, 0, "ACCEPT"),
            ("origin-thin", 0, 8, 8, 0, "ACCEPT"),
            ("far-unit", 900000, 1048576, 1048576, 0, "ACCEPT"),
            ("far-grid", 900000, 65536, 65536, 0, "ACCEPT"),
            ("far-thin", 900000, 8, 0, 8, "STEP_ADAPTER_FLOAT_WINDING"),
            ("far-overprecision", 900000, 16, 0, 16, "STEP_ADAPTER_PRECISION"),
            ("far-half-grid", 900000, 32768, 0, 32768, "STEP_ADAPTER_PRECISION"),
            ("mid-subgrid", 1024, 32, 0, 32, "STEP_ADAPTER_PRECISION"),
            ("far-degenerate", 900000, 0, 0, 0, "MESH_DEGENERATE_TRIANGLE")
        };
        var provenance = new MeshProvenance("probe.flat", "1", MeshNormalPolicy.Flat, MeshSurfaceDeviationPolicy.PlanarNotApplicable);
        var declaration = new ParametricMeshProvenance(ParametricMeshProvenance.PrototypeProducerId,
            ParametricMeshProvenance.PrototypeProducerVersion, new ParametricMeshProfile(2, 0.01), 0.01);
        foreach (var c in cases)
        {
            double o = c.Offset, width = c.Width/q;
            MeshPoint[] points = [new(o,o,o), new(o+width,o,o), new(o,o+1,o)];
            MeshPoint n = new(0,0,1);
            MeshPoint[] normals = [n,n,n];
            int[] indices = [0,1,2];
            // Area doubled = base × height. The three original/rounded
            // vertices are on the analytic z=o plane. No adapter output is
            // used as the expected result.
            double doubleArea2 = (points[1].X-points[0].X)*(points[2].Y-points[0].Y);
            var rounded = points.Select(p=>new MeshPoint((float)p.X,(float)p.Y,(float)p.Z)).ToArray();
            double roundedArea2 = (rounded[1].X-rounded[0].X)*(rounded[2].Y-rounded[0].Y);
            double error = points.Zip(rounded,(a,b)=>Math.Max(Math.Abs(a.X-b.X),
                Math.Max(Math.Abs(a.Y-b.Y),Math.Abs(a.Z-b.Z)))).Max();
            if (doubleArea2*q != c.Width || roundedArea2*q != c.Rounded || error*q != c.Error ||
                points.Any(p=>p.Z != o) || rounded.Any(p=>p.Z != o))
                throw new InvalidOperationException("PB01_WORLD_ANALYTIC_" + c.Label);
            string CheckPath(bool parametric)
            {
                MeshSnapshot snapshot;
                try
                {
                    snapshot = parametric
                        ? new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,points,indices,normals,[0])
                        : new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,points,indices,normals,[0],provenance);
                }
                catch (ArgumentException ex) when (ex.Message.StartsWith("MESH_DEGENERATE_TRIANGLE",StringComparison.Ordinal))
                {
                    return "MESH_DEGENERATE_TRIANGLE";
                }
                try
                {
                    double reported;
                    var g = parametric ? NeutralMeshAdapter.ConvertParametric(snapshot,declaration,out reported)
                        : NeutralMeshAdapter.Convert(snapshot,out reported);
                    var rp = g.Positions;
                    var ri = g.Indices;
                    var rn = g.Normals;
                    if (reported != error || rp is null || ri is null || rn is null ||
                        rp.Count != 3 || ri.Count != 3 || rn.Count != 3)
                        throw new InvalidOperationException("PB01_WORLD_BUFFER_COUNT");
                    for (int i=0;i<3;i++)
                    {
                        var p=rounded[i];
                        if (rp[i] != new Vector3((float)p.X,(float)p.Y,(float)p.Z) || ri[i] != i ||
                            rn[i] != Vector3.UnitZ || snapshot.Positions[i] != points[i] ||
                            snapshot.TriangleIndices[i] != indices[i] || snapshot.Normals[i] != normals[i])
                            throw new InvalidOperationException("PB01_WORLD_BUFFER_IDENTITY");
                    }
                    return "ACCEPT";
                }
                catch (InvalidOperationException ex) when (ex.Message is "STEP_ADAPTER_PRECISION" or "STEP_ADAPTER_FLOAT_WINDING")
                {
                    return ex.Message;
                }
            }
            string legacy=CheckPath(false),parametric=CheckPath(true);
            if (legacy != c.Expected || parametric != c.Expected)
                throw new InvalidOperationException("PB01_WORLD_CLASSIFICATION_" + c.Label);
            Console.WriteLine($"PB01_V06_PRECISION_PASS case={c.Label} offset_mm={c.Offset} width_q20={c.Width} double_area2_q20={c.Width} rounded_area2_q20={c.Rounded} error_q20={c.Error} plane_deviation_q20=0 legacy={legacy} parametric={parametric} render=NOT_RUN");
        }
        Console.WriteLine("PB01_V06_PRECISION_SCOPE_PASS cases=9 routes=2 accepted=4 rejected=5 local_origin=NONE render=NOT_RUN");
    }

    // Independent triangle: preserve the supplied non-identical unit normals.
    // Explicitly reject excessive slope, reverse winding and a tilted flat normal.
    private static void VerifySmoothMillimetreInput()
    {
        var revision = new Guid("bb0eeb26-301c-49bc-9dbc-c882c5d75030");
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        int[] indices = [0, 1, 2];
        double z = Math.Sqrt(1 - 0.02 * 0.02);
        MeshPoint n = new(0, 0, 1), left = new(-0.02, 0, z), right = new(0.02, 0, z);
        MeshSnapshot Create(MeshPoint[] ns, int[]? order = null) =>
            new(revision, MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp,
                points, order ?? indices, ns, [7],
                new MeshProvenance("probe.curved", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal, 0.01));
        MeshPoint[] smooth = [n, left, right];
        var snapshot = Create(smooth);
        var geometry = NeutralMeshAdapter.Convert(snapshot, out double error);
        var rp = geometry.Positions ?? throw new InvalidOperationException("Missing positions.");
        var ri = geometry.Indices ?? throw new InvalidOperationException("Missing indices.");
        var rn = geometry.Normals ?? throw new InvalidOperationException("Missing normals.");
        if (error != 0 || rp.Count != 3 || ri.Count != 3 || rn.Count != 3 ||
            snapshot.Revision != revision || snapshot.FaceIndices[0] != 7)
            throw new InvalidOperationException("SMOOTH_ADAPTER_CARDINALITY");
        for (int i = 0; i < 3; i++)
        {
            var p = points[i];
            var normal = smooth[i];
            if (rp[i] != new Vector3((float)p.X, (float)p.Y, (float)p.Z) ||
                ri[i] != indices[i] ||
                rn[i] != new Vector3((float)normal.X, (float)normal.Y, (float)normal.Z) ||
                snapshot.Normals[i] != normal || snapshot.Positions[i] != p ||
                snapshot.TriangleIndices[i] != indices[i])
                throw new InvalidOperationException("SMOOTH_ADAPTER_BUFFER");
        }
        ExpectRejection(Create([right, right, right]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create([n, new(0, 0, -1), right]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create([n, left, new(0.1, 0, Math.Sqrt(0.99))]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create(smooth, [0, 2, 1]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create([n, left, new(0, 0, 2)]), "STEP_ADAPTER_INVALID_NORMAL");
        Console.WriteLine("SMOOTH_MESH_ADAPTER_PASS positive=1 negative=5");
    }

    private static void VerifyDeclaredNormalPolicy()
    {
        var revision = new Guid("e1f976e0-45f6-4ee4-aea0-4ea7dde2bcf5");
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        int[] indices = [0, 1, 2];
        MeshPoint n = new(0, 0, 1), left = new(-0.02, 0, Math.Sqrt(1 - 0.02 * 0.02));
        var flat = new MeshProvenance("probe.flat", "1", MeshNormalPolicy.Flat, MeshSurfaceDeviationPolicy.PlanarNotApplicable);
        var smooth = new MeshProvenance("probe.curved", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal, 0.01);
        var incompatible = new MeshProvenance("probe.invalid", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.PlanarNotApplicable);
        MeshSnapshot Tagged(MeshProvenance p, MeshPoint[] ns) => new(revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, points, indices, ns, [7], p);

        // Identical normals are legal under either policy (smooth caps stay flat).
        foreach (var p in new[] { flat, smooth })
        {
            var result = NeutralMeshAdapter.Convert(Tagged(p, [n,n,n]), out double error);
            var values = result.Normals;
            if (error != 0 || values is null || values.Count != 3 ||
                values[0] != Vector3.UnitZ || values[1] != Vector3.UnitZ || values[2] != Vector3.UnitZ)
                throw new InvalidOperationException("DECLARED_NORMAL_POLICY_BUFFER");
        }

        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, points, indices, [n,n,n], [7]),
            "STEP_ADAPTER_PROVENANCE_REQUIRED");
        // This would pass the prior smooth dot threshold; the flat declaration prohibits it.
        ExpectRejection(Tagged(flat, [n,left,n]), "STEP_ADAPTER_NORMAL_POLICY");
        // Distinct doubles collapse to the same float; still reject the flat-policy violation.
        ExpectRejection(Tagged(flat, [n,new(1e-50,0,1),n]), "STEP_ADAPTER_NORMAL_POLICY");
        ExpectRejection(Tagged(incompatible, [n,n,n]), "STEP_ADAPTER_NORMAL_POLICY");
        Console.WriteLine("DECLARED_NORMAL_POLICY_PASS positive=2 negative=4");
    }

    // Schema 2 keeps its declaration separate from the untagged geometry snapshot.
    // The same float precision, winding and normal guards must still apply.
    private static void VerifyParametricDeclaration()
    {
        var revision = new Guid("889fa146-0175-47eb-8085-1dd3eeb1a8fd");
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        MeshPoint n = new(0, 0, 1), tilted = new(0.1, 0, Math.Sqrt(0.99));
        int[] indices = [0, 1, 2];
        var declaration = new ParametricMeshProvenance(ParametricMeshProvenance.PrototypeProducerId,
            ParametricMeshProvenance.PrototypeProducerVersion, new ParametricMeshProfile(2, 0.01), 0.01);
        MeshSnapshot Snapshot(MeshPoint[] p, int[] i, MeshPoint[] ns) =>
            new(revision, MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp, p, i, ns, [0]);
        var mesh = Snapshot(points, indices, [n,n,n]);
        var result = NeutralMeshAdapter.ConvertParametric(mesh, declaration, out double error);
        if (mesh.Provenance is not null || error != 0 || result.Positions?.Count != 3 ||
            result.Indices?.Count != 3 || result.Normals?.Count != 3)
            throw new InvalidOperationException("PARAMETRIC_ADAPTER_BUFFER");

        // Legacy path must continue to reject an untagged v2 snapshot.
        ExpectRejection(mesh, "STEP_ADAPTER_PROVENANCE_REQUIRED");
        var legacy = new MeshSnapshot(revision, MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp,
            points, indices, [n,n,n], [0], new MeshProvenance("probe.flat", "1", MeshNormalPolicy.Flat,
                MeshSurfaceDeviationPolicy.PlanarNotApplicable));
        Reject(legacy, "STEP_ADAPTER_PROVENANCE_CONFLICT");
        Reject(Snapshot(points, [0,2,1], [n,n,n]), "STEP_ADAPTER_FLOAT_WINDING");
        Reject(Snapshot(points, indices, [n,n,tilted]), "STEP_ADAPTER_FLOAT_WINDING");
        Reject(Snapshot([new(1024.00003,0,0),new(1025,0,0),new(1024,1,0)], indices, [n,n,n]),
            "STEP_ADAPTER_PRECISION");
        Reject(Snapshot(points, indices, [n,n,new(0,0,2)]), "STEP_ADAPTER_INVALID_NORMAL");
        Reject(Snapshot(points, indices, []), "MESH_ADAPTER_UNSUPPORTED_INPUT");
        Console.WriteLine("PARAMETRIC_ADAPTER_PASS positive=1 negative=7");

        void Reject(MeshSnapshot candidate, string code)
        {
            try { _ = NeutralMeshAdapter.ConvertParametric(candidate, declaration, out _); }
            catch (InvalidOperationException ex) when (ex.Message == code) { return; }
            throw new InvalidOperationException("Expected parametric adapter rejection: " + code);
        }
    }

    // Exact analytic chord at s=0.01 mm. Correct radial normals and outward
    // winding still fail today's fixed smooth gate for R2 and R5. This is a
    // characterization of DR6-N02, not a relaxation or an admission change.
    private static void VerifySmallRadiusNormalBoundary()
    {
        foreach (double radius in new[] { 2d, 5d })
        {
            const double sagitta = 0.01;
            double x = radius - sagitta;
            double y = Math.Sqrt(radius*radius-x*x);
            MeshPoint[] points = [new(x,-y,0),new(x,y,0),new(x,y,1)];
            MeshPoint[] normals = [new(x/radius,-y/radius,0),new(x/radius,y/radius,0),new(x/radius,y/radius,0)];
            var snapshot = new MeshSnapshot(Guid.NewGuid(), MeshLengthUnit.Millimetre,
                MeshCoordinateFrame.RightHandedZUp, points, [0,1,2], normals, [0],
                new MeshProvenance("probe.curved", "1", MeshNormalPolicy.Smooth,
                    MeshSurfaceDeviationPolicy.BoundedChordal, sagitta));
            ExpectRejection(snapshot,"STEP_ADAPTER_FLOAT_WINDING");
        }
        Console.WriteLine("SMALL_RADIUS_NORMAL_BOUNDARY_PASS rejected=2");
    }

    // Independently constructed circular fixtures, not STEP/Worker input and not
    // a producer admission change. Fixed segment counts chosen for s <= 0.01 mm.
    internal static (MeshSnapshot Mesh, ParametricMeshProvenance Declaration) CreateSmallRadiusCylinder(double radius)
    {
        int segments = radius == 2 ? 32 : radius == 5 ? 50 : throw new ArgumentOutOfRangeException(nameof(radius));
        double z = radius / 2;
        var points = new List<MeshPoint>();
        var normals = new List<MeshPoint>();
        var indices = new List<int>();
        var faces = new List<int>();
        void Add(MeshPoint p, MeshPoint n) { points.Add(p); normals.Add(n); }
        void Triangle(int a, int b, int c, int face) { indices.AddRange([a,b,c]); faces.Add(face); }
        for (int ring = 0; ring < 2; ring++)
            for (int i = 0; i < segments; i++)
            {
                double t = 2*Math.PI*i/segments;
                var n = new MeshPoint(Math.Cos(t), Math.Sin(t), 0);
                Add(new(radius*n.X, radius*n.Y, ring == 0 ? -z : z), n);
            }
        for (int i = 0; i < segments; i++)
        {
            int j = (i+1)%segments;
            Triangle(i,j,i+segments,0);
            Triangle(j,j+segments,i+segments,0);
        }
        for (int cap = 0; cap < 2; cap++)
        {
            int center = points.Count;
            double height = cap == 0 ? -z : z;
            var normal = new MeshPoint(0,0,cap == 0 ? -1 : 1);
            Add(new(0,0,height),normal);
            for (int i = 0; i < segments; i++)
                Add(new(points[i].X,points[i].Y,height),normal);
            for (int i = 0; i < segments; i++)
            {
                int a = center+1+i, b = center+1+(i+1)%segments;
                if (cap == 0) Triangle(center,b,a,1); else Triangle(center,a,b,2);
            }
        }
        double sagitta = radius*(1-Math.Cos(Math.PI/segments));
        double explicitAngle = (radius == 2 ? 7 : 4)*Math.PI/180; // test inputs only
        if (sagitta > 0.01 || Math.PI/segments >= explicitAngle)
            throw new InvalidOperationException("PARAMETRIC_SMALL_FIXTURE");
        var mesh = new MeshSnapshot(Guid.NewGuid(), MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp,
            points.ToArray(), indices.ToArray(), normals.ToArray(), faces.ToArray());
        return (mesh, Declaration(explicitAngle));
    }

    private static ParametricMeshProvenance Declaration(double? radians) =>
        new(ParametricMeshProvenance.PrototypeProducerId, ParametricMeshProvenance.PrototypeProducerVersion,
            new ParametricMeshProfile(2,0.01,radians),0.01);

    private static void VerifyExplicitParametricAngles()
    {
        foreach (double radius in new[] { 2d, 5d })
        {
            var (mesh, declaration) = CreateSmallRadiusCylinder(radius);
            var rendered = NeutralMeshAdapter.ConvertParametric(mesh,declaration,out double error);
            if (rendered.Indices?.Count != mesh.TriangleIndices.Count || rendered.Positions?.Count != mesh.Positions.Count ||
                rendered.Normals?.Count != mesh.Normals.Count || error > 1e-5 || mesh.Provenance is not null)
                throw new InvalidOperationException("PARAMETRIC_SMALL_BUFFER");
            Reject(mesh,Declaration(null));
            Reject(mesh,Declaration((radius == 2 ? 5 : 3)*Math.PI/180));
            int[] reversed = mesh.TriangleIndices.ToArray();
            (reversed[0],reversed[1]) = (reversed[1],reversed[0]);
            Reject(Copy(mesh,reversed,mesh.Normals.ToArray()),declaration);
            MeshPoint[] wrong = mesh.Normals.ToArray();
            wrong[0] = new(-wrong[0].X,-wrong[0].Y,-wrong[0].Z);
            Reject(Copy(mesh,mesh.TriangleIndices.ToArray(),wrong),declaration);
            MeshPoint[] tiltedCap = mesh.Normals.ToArray();
            // Uniformly tilt a cap's normals by 0.01 rad; within explicit profile,
            // yet the strict flat-facet guard must still reject it.
            for (int i = 0; i < tiltedCap.Length; i++)
                if (tiltedCap[i].Z == 1) tiltedCap[i] = new(Math.Sin(0.01),0,Math.Cos(0.01));
            Reject(Copy(mesh,mesh.TriangleIndices.ToArray(),tiltedCap),declaration);
        }

        // Both rounding directions: independent scalar angle for a known +Z facet.
        // .02 radians rounds downward, .03 upward. A midpoint limit must fail
        // whichever of original/rounded buffers exceeds it, without an epsilon.
        foreach (double theta in new[] { 0.02, 0.03 })
        {
            double x = Math.Sin(theta), z = Math.Cos(theta);
            double original = Math.Atan2(x,z), rounded = Math.Atan2((float)x,(float)z);
            if (theta == 0.02 ? rounded >= original : rounded <= original)
                throw new InvalidOperationException("PARAMETRIC_ROUNDING_CONTROL");
            var mesh = new MeshSnapshot(Guid.NewGuid(),MeshLengthUnit.Millimetre,MeshCoordinateFrame.RightHandedZUp,
                [new(0,0,0),new(1,0,0),new(0,1,0)],[0,1,2],[new(0,0,1),new(0,0,1),new(x,0,z)],[0]);
            Reject(mesh,Declaration((original+rounded)/2));
        }
        Console.WriteLine("EXPLICIT_PARAMETRIC_ANGLE_PASS positive=2 negative=12 absent=2 rounding=2");

        static MeshSnapshot Copy(MeshSnapshot m,int[] indices,MeshPoint[] normals) =>
            new(m.Revision,m.Unit,m.Frame,m.Positions.ToArray(),indices,normals,m.FaceIndices.ToArray());
        static void Reject(MeshSnapshot mesh,ParametricMeshProvenance declaration)
        {
            try { _ = NeutralMeshAdapter.ConvertParametric(mesh,declaration,out _); }
            catch (InvalidOperationException e) when (e.Message == "STEP_ADAPTER_FLOAT_WINDING") { return; }
            throw new InvalidOperationException("EXPECTED_EXPLICIT_ANGLE_REJECTION");
        }
    }

    private static void ExpectRejection(MeshSnapshot snapshot, string code)
    {
        try { _ = NeutralMeshAdapter.Convert(snapshot, out _); }
        catch (InvalidOperationException ex) when (ex.Message == code) { return; }
        throw new InvalidOperationException($"Expected adapter rejection: {code}");
    }
}
