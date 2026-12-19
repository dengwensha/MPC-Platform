using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using MPC.Mesh.Contract;
using MPC.Renderer.Probe;
using MPC.Viewer.Presentation;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace MPC.Viewer;

// The application owns the effects manager and viewport. This window owns
// their presentation and one reusable mesh slot, not the input geometry.
internal sealed class ViewerWindow : Window
{
    private readonly Viewport3DX viewport;
    private readonly MeshGeometryModel3D model;

    internal ViewerViewModel ViewModel { get; } = new();
    internal bool IsMeshVisible => model.IsRendering && model.Geometry is not null;

    internal ViewerWindow(Viewport3DX viewport)
    {
        this.viewport = viewport;
        Title = "MPC Viewer — Prototype";
        Width = 1000;
        Height = 680;
        MinWidth = 480;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.WhiteSmoke;
        DataContext = ViewModel;

        model = new MeshGeometryModel3D
        {
            Material = PhongMaterials.Blue,
            IsRendering = false
        };
        viewport.Items.Add(new AmbientLight3D { Color = Colors.DimGray });
        viewport.Items.Add(new DirectionalLight3D
        {
            Color = Colors.White,
            Direction = new Vector3D(-4, -3, -5)
        });
        viewport.Items.Add(model);

        var status = new TextBlock
        {
            Margin = new Thickness(16, 10, 16, 10),
            Foreground = Brushes.DarkSlateGray,
            FontSize = 13
        };
        status.SetBinding(TextBlock.TextProperty,
            new Binding(nameof(ViewerViewModel.StatusText)) { Mode = BindingMode.OneWay });
        var layout = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(status, Dock.Bottom);
        layout.Children.Add(status);
        layout.Children.Add(viewport);
        Content = layout;
    }

    internal void ShowMesh(MeshSnapshot snapshot)
    {
        Dispatcher.VerifyAccess();
        ClearMesh();
        var geometry = NeutralMeshAdapter.Convert(snapshot, out _);
        model.Geometry = geometry;
        model.IsRendering = true;
        viewport.RenderHost?.InvalidateRender();
        ViewModel.UpdateState(ViewerState.PreviewVisible);
    }

    internal void ClearMesh()
    {
        Dispatcher.VerifyAccess();
        model.IsRendering = false;
        model.Geometry = null;
        viewport.RenderHost?.InvalidateRender();
    }
}
