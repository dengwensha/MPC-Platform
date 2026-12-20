using System.ComponentModel;

namespace MPC.Viewer.Presentation;

public enum ViewerState
{
    Initializing,
    Ready,
    PreviewVisible,
    RenderFailed,
    Loading,
    Cancelled,
    LoadFailed,
    Closing
}

// Presentation state only. No WPF, graphics, file access or geometry processing.
public sealed class ViewerViewModel : INotifyPropertyChanged
{
    private ViewerState state = ViewerState.Initializing;

    public event PropertyChangedEventHandler? PropertyChanged;

    private string failureText = "Could not open STEP file.";

    public ViewerState State => state;
    public bool CanOpen => state is ViewerState.Ready or ViewerState.PreviewVisible or ViewerState.Cancelled or ViewerState.LoadFailed or ViewerState.Loading;
    public bool CanCancel => state == ViewerState.Loading;

    public string StatusText => state switch
    {
        ViewerState.Initializing => "Initializing 3D view…",
        ViewerState.Ready => "Ready — no model loaded",
        ViewerState.PreviewVisible => "Preview visible",
        ViewerState.RenderFailed => "3D view unavailable. Restart the viewer.",
        ViewerState.Loading => "Loading STEP model…",
        ViewerState.Cancelled => "Load cancelled — no model loaded",
        ViewerState.LoadFailed => failureText,
        ViewerState.Closing => "Closing — waiting for the current load to finish…",
        _ => "Viewer unavailable"
    };

    public void SetLoadFailure(string code)
    {
        failureText = code switch
        {
            "MESH_UNSUPPORTED_PLANAR_SOLID" or "MESH_UNSUPPORTED_GENERAL_PLANAR_SOLID" or
                "MESH_UNSUPPORTED_ORTHOGONAL_SOLID" or "MESH_UNSUPPORTED_CYLINDER_SOLID" or "MESH_UNSUPPORTED_SPHERE_SOLID" =>
                "This prototype cannot display this geometry. Only verified prototype geometry is supported.",
            "GEOMETRY_CAPTURE_SIZE" => "STEP file is empty or exceeds the prototype capture limit (1 MiB).",
            "GEOMETRY_UNIT_CONTEXT" => "Unsupported STEP unit or placement context.",
            "GEOMETRY_HEADER" or "GEOMETRY_INVENTORY" or "GEOMETRY_MALFORMED_PARAMETERS" =>
                "STEP file is malformed or uses an unsupported format.",
            "GEOMETRY_ROOT" or "GEOMETRY_MAPPING" or "GEOMETRY_SHELL_SCOPE" or
                "GEOMETRY_FACE_LINK" or "GEOMETRY_FACE_DUPLICATE" or "GEOMETRY_FACE_COVERAGE" or
                "GEOMETRY_SEMANTIC_VALUE" => "STEP geometry is not supported by this prototype.",
            "STEP_ADAPTER_PROVENANCE_REQUIRED" or "STEP_ADAPTER_NORMAL_POLICY" =>
                "Model cannot be displayed with the current mesh validation policy.",
            "STEP_ADAPTER_PRECISION" or "STEP_ADAPTER_FLOAT_WINDING" or "STEP_ADAPTER_INVALID_NORMAL" =>
                "Model cannot be displayed within the current renderer precision limits.",
            "VIEWER_FILE_IO" => "The selected file cannot be read.",
            _ => "Could not open STEP file. See diagnostic log."
        };
        if (state == ViewerState.LoadFailed)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
        else
            UpdateState(ViewerState.LoadFailed);
    }

    public void UpdateState(ViewerState next)
    {
        if (state == next)
            return;
        state = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanOpen)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCancel)));
    }
}
