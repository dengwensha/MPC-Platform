using System.ComponentModel;

namespace MPC.Viewer.Presentation;

public enum ViewerState
{
    Initializing,
    Ready,
    PreviewVisible,
    RenderFailed
}

// Presentation state only. No WPF, graphics, file access or geometry processing.
public sealed class ViewerViewModel : INotifyPropertyChanged
{
    private ViewerState state = ViewerState.Initializing;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ViewerState State => state;

    public string StatusText => state switch
    {
        ViewerState.Initializing => "Initializing 3D view…",
        ViewerState.Ready => "Ready — no model loaded",
        ViewerState.PreviewVisible => "Preview visible",
        ViewerState.RenderFailed => "3D view unavailable. Restart the viewer.",
        _ => "Viewer unavailable"
    };

    public void UpdateState(ViewerState next)
    {
        if (state == next)
            return;
        state = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
    }
}
