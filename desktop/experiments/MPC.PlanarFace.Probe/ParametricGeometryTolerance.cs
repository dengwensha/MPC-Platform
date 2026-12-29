namespace MPC.PlanarFace.Probe;

// Explicit headless geometry-quality request, not a mesh provenance declaration
// or a production/tool-access verdict. No implicit angular tolerance.
public sealed class ParametricGeometryTolerance
{
    public double MinimumMachinableRadiusMillimetres { get; }
    public double MaximumChordDeviationMillimetres { get; }
    public double? MaximumFacetNormalDeviationRadians { get; }

    public ParametricGeometryTolerance(double minimumMachinableRadiusMillimetres,
        double maximumChordDeviationMillimetres,double? maximumFacetNormalDeviationRadians=null)
    {
        Require(Positive(minimumMachinableRadiusMillimetres),"TOLERANCE_MIN_RADIUS");
        Require(Positive(maximumChordDeviationMillimetres),"TOLERANCE_CHORD");
        // Only acute angles are admissible in this circular-section planner.
        // This is a mathematical scope guard, not a default quality tolerance.
        if(maximumFacetNormalDeviationRadians is double angle)
            Require(Positive(angle)&&angle<Math.PI/2,"TOLERANCE_ANGLE");
        MinimumMachinableRadiusMillimetres=minimumMachinableRadiusMillimetres;
        MaximumChordDeviationMillimetres=maximumChordDeviationMillimetres;
        MaximumFacetNormalDeviationRadians=maximumFacetNormalDeviationRadians;
    }

    // Bridge from the versioned headless request; retain legacy constructor and diagnostics.
    public ParametricGeometryTolerance(MPC.Mesh.Contract.ParametricMeshProfile profile)
        : this((profile ?? throw new ArgumentNullException(nameof(profile))).MinimumMachinableRadiusMillimetres,
            profile.MaximumChordDeviationMillimetres,profile.MaximumFacetNormalDeviationRadians)
    {
    }

    public CircularSectionTolerance PlanCircularSection(double actualRadiusMillimetres)
    {
        Require(Positive(actualRadiusMillimetres),"TOLERANCE_ACTUAL_RADIUS");
        double local=MaximumChordDeviationMillimetres;
        double? angularChord=null;
        if(MaximumFacetNormalDeviationRadians is double angle)
        {
            // Stable formulation of R*(1-cos(theta)). Compute using the
            // actual local radius, never replace geometry by the selected minimum.
            double sin=Math.Sin(angle/2);
            double limit=actualRadiusMillimetres*(2*sin*sin);
            Require(Positive(limit),"TOLERANCE_LOCAL_BUDGET");
            angularChord=limit;
            local=Math.Min(local,limit);
        }
        return new(actualRadiusMillimetres,
            actualRadiusMillimetres<MinimumMachinableRadiusMillimetres,
            local,angularChord,MaximumFacetNormalDeviationRadians);
    }

    private static bool Positive(double value)=>double.IsFinite(value)&&value>0;
    private static void Require(bool condition,string code)
    {
        if(!condition)throw new ArgumentException(code);
    }
}

public sealed record CircularSectionTolerance(double ActualRadiusMillimetres,
    bool BelowSelectedMachinableRadius,double LocalChordBudgetMillimetres,
    double? AngularChordBudgetMillimetres,double? ExplicitAngularLimitRadians);

public sealed record ParametricCircularEdgeSample(CircularSectionTolerance Tolerance,
    CircularEdgePolyline Polyline,double MeasuredMaximumRadialChordAngleRadians);
