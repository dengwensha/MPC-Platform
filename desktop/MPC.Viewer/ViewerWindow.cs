using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using HelixToolkit;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using Microsoft.Win32;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using MPC.Renderer.Probe;
using MPC.Viewer.Presentation;
using MPC.Viewer.Rendering;
using Point3D = System.Windows.Media.Media3D.Point3D;
using Vector3D = System.Windows.Media.Media3D.Vector3D;

namespace MPC.Viewer;

// The application owns the effects manager and viewport. This window owns
// their presentation and one reusable mesh slot, not the input geometry.
internal sealed record ViewerLoadResult(MeshSnapshot? Mesh, string? SourceFingerprint, string? DiagnosticCode,
    ParametricMeshProvenance? ParametricDeclaration = null, ConicalViewerAdmission? ConicalAdmission = null);

// In-process handoff of independently audited mesh instance. Not a wire
// provenance or authentication claim. Only the probe supplies this path.
internal sealed record ConicalViewerAdmission(MeshSnapshot Mesh, string SourceSha256,
    ParametricMeshProfile Profile, string ContentSha256, string BindingSha256);

internal sealed class ViewerWindow : Window
{
    private readonly Viewport3DX viewport;
    private readonly MeshGeometryModel3D model;
    private CancellationTokenSource? activeLoad;
    private readonly SemaphoreSlim loadGate = new(1, 1);
    private readonly Func<string, CancellationToken, ViewerLoadResult> readStep;
    private readonly Action? probeAdmission;
    private readonly Action? probePublication;
    private readonly bool probeCameraDepth;
    private readonly bool probeRegionalFrame;
    internal SingleRegionPositionCandidate? PublishedRegionalCandidate { get; private set; }
    private CameraDepthBinding? cameraDepth;
    private int outstandingLoads;
    private bool closing;
    private bool closed;
    internal int OutstandingLoads => outstandingLoads;
    internal bool IsClosing => closing;
    internal string? LastSourceFingerprint { get; private set; }
    internal string? LastDiagnosticCode { get; private set; }

    internal ViewerViewModel ViewModel { get; } = new();
    internal bool IsMeshVisible => model.IsRendering && model.Geometry is not null;
    internal bool IsMeshRenderable => model.SceneNode.IsAttached && model.SceneNode.IsRenderable;

    internal ViewerWindow(Viewport3DX viewport, Func<string, CancellationToken, StepMeshPreviewResult>? readStep = null)
        : this(viewport, (path, token) => ToLoadResult(readStep is null ? ReadStep(path, token) : readStep(path, token)), true) { }

    // The separately built integration probe uses this same window and publication gate.
    internal static ViewerWindow WithWorkerReader(Viewport3DX viewport,
        Func<string, CancellationToken, ViewerLoadResult> reader,
        Action? probeAdmission = null, Action? probePublication = null, bool probeCameraDepth = false,
        bool probeRegionalFrame = false)
        => new(viewport, reader, true, probeAdmission, probePublication, probeCameraDepth, probeRegionalFrame);

    private ViewerWindow(Viewport3DX viewport, Func<string, CancellationToken, ViewerLoadResult> reader, bool _,
        Action? probeAdmission = null, Action? probePublication = null, bool probeCameraDepth = false,
        bool probeRegionalFrame = false)
    {
        this.viewport = viewport;
        this.readStep = reader;
        // Optional integration diagnostics only; normal Viewer supplies neither.
        this.probeAdmission = probeAdmission;
        this.probePublication = probePublication;
        this.probeCameraDepth = probeCameraDepth;
        this.probeRegionalFrame = probeRegionalFrame;
        // CAD interaction: no residual orbit/pan/zoom motion after input release.
        // Keep native gestures, the camera projection and all mesh paths unchanged.
        viewport.IsInertiaEnabled = false;
        viewport.InfiniteSpin = false;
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
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 8, 12, 8) };
        var open = new Button { Content = "Open STEP…", Padding = new Thickness(12, 6, 12, 6) };
        open.SetBinding(IsEnabledProperty, new Binding(nameof(ViewerViewModel.CanOpen)));
        open.Click += async (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = "STEP files (*.step;*.stp)|*.step;*.stp", CheckFileExists = true, Multiselect = false };
            if (dialog.ShowDialog(this) == true && !closing && ViewModel.CanOpen)
                await LoadStepAsync(dialog.FileName);
        };
        var cancel = new Button { Content = "Cancel load", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 6, 12, 6) };
        cancel.SetBinding(IsEnabledProperty, new Binding(nameof(ViewerViewModel.CanCancel)));
        cancel.Click += (_, _) => CancelLoad();
        toolbar.Children.Add(open);
        toolbar.Children.Add(cancel);
        DockPanel.SetDock(toolbar, Dock.Top);
        layout.Children.Add(toolbar);
        layout.Children.Add(viewport);
        Content = layout;
        Closing += (_, e) =>
        {
            closing = true;
            if (outstandingLoads == 0)
                return;
            // Do not dispose the viewport or exit its dispatcher while requests
            // still own a worker or an asynchronous continuation.
            e.Cancel = true;
            IsEnabled = false;
            ViewModel.UpdateState(ViewerState.Closing);
            CancelLoad();
        };
        Closed += (_, _) => { closed = true; DetachCameraDepth(); PublishedRegionalCandidate = null; loadGate.Dispose(); };
    }

    internal void ShowMesh(MeshSnapshot snapshot, string? sourceFingerprint = null,
        ParametricMeshProvenance? parametricDeclaration = null, ConicalViewerAdmission? conicalAdmission = null)
    {
        Dispatcher.VerifyAccess();
        ClearMesh();
        if (conicalAdmission is not null &&
            (parametricDeclaration is not null || !ReferenceEquals(snapshot, conicalAdmission.Mesh) ||
             sourceFingerprint != conicalAdmission.SourceSha256))
            throw new InvalidOperationException("STEP_ADAPTER_PROVENANCE_CONFLICT");
        probeAdmission?.Invoke();
        SingleRegionPositionCandidate? regional = null;
        HelixToolkit.SharpDX.MeshGeometry3D geometry;
        MeshBounds fitBounds = snapshot.Bounds;
        if (probeRegionalFrame)
        {
            if (viewport.Camera is not PerspectiveCamera)
                throw new InvalidOperationException("REGION_CAMERA_UNSUPPORTED");
            // One opt-in render frame, no fallback to world floats or source mutation.
            regional = SingleRegionPositionCandidate.Create(snapshot);
            geometry = NeutralMeshAdapter.ConvertRegionalCandidate(regional,
                parametricDeclaration, conicalAdmission?.Profile);
            fitBounds = CameraDepthBinding.RenderBounds(geometry);
        }
        else
        {
            geometry = conicalAdmission is not null
                ? NeutralMeshAdapter.ConvertAuditedCone(snapshot, conicalAdmission.Profile, out _)
                : parametricDeclaration is null
                    ? NeutralMeshAdapter.Convert(snapshot, out _)
                    : NeutralMeshAdapter.ConvertParametric(snapshot, parametricDeclaration, out _);
        }
        FitCamera(fitBounds);
        model.Geometry = geometry;
        if(probeCameraDepth&&viewport.Camera is PerspectiveCamera camera)
            cameraDepth=new CameraDepthBinding(camera,geometry,regional is null ? null : fitBounds);
        PublishedRegionalCandidate = regional;
        model.IsRendering = true;
        viewport.RenderHost?.InvalidateRender();
        LastSourceFingerprint = sourceFingerprint;
        ViewModel.UpdateState(ViewerState.PreviewVisible);
        probePublication?.Invoke();
    }

    // A newer request cancels the previous one. Exactly one producer may
    // run, even when an obsolete producer does not observe cancellation yet.
    internal static StepMeshPreviewResult ReadStep(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return StepMeshPreviewService.CreateViewerFromStream(stream, token);
    }

    private static ViewerLoadResult ToLoadResult(StepMeshPreviewResult result) =>
        new(result.Preview?.Mesh, result.Preview?.SourceSha256, result.DiagnosticCode);

    internal void CancelLoad()
    {
        Dispatcher.VerifyAccess();
        activeLoad?.Cancel();
    }

    private bool CanPublish(CancellationTokenSource request) =>
        !closing && ReferenceEquals(activeLoad, request) && ViewModel.State != ViewerState.RenderFailed;

    internal async Task LoadStepAsync(string path)
    {
        Dispatcher.VerifyAccess();
        if (closing || !ViewModel.CanOpen)
            throw new InvalidOperationException("VIEWER_LOAD_STATE");
        using var request = new CancellationTokenSource();
        CancelLoad();
        activeLoad = request;
        outstandingLoads++;
        bool acquired = false;
        LastSourceFingerprint = null;
        LastDiagnosticCode = null;
        try
        {
            ClearMesh();
            ViewModel.UpdateState(ViewerState.Loading);
            await loadGate.WaitAsync(request.Token);
            acquired = true;
            var result = await Task.Run(() => readStep(path, request.Token), request.Token);
            if (!CanPublish(request))
                return;
            request.Token.ThrowIfCancellationRequested();
            if (result.Mesh is { } mesh && result.SourceFingerprint is { } fingerprint && result.DiagnosticCode is null)
                ShowMesh(mesh, fingerprint, result.ParametricDeclaration, result.ConicalAdmission);
            else
                Reject(result.DiagnosticCode ?? "VIEWER_UNEXPECTED");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            if (CanPublish(request))
                ViewModel.UpdateState(ViewerState.Cancelled);
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            if (!CanPublish(request))
                return;
            if (request.IsCancellationRequested)
                ViewModel.UpdateState(ViewerState.Cancelled);
            else
            {
                string code = error switch
                {
                    IOException or UnauthorizedAccessException => "VIEWER_FILE_IO",
                    InvalidOperationException when error.Message is "STEP_ADAPTER_PRECISION" or
                        "STEP_ADAPTER_FLOAT_WINDING" or "STEP_ADAPTER_INVALID_NORMAL" or
                        "STEP_ADAPTER_PROVENANCE_REQUIRED" or "STEP_ADAPTER_PROVENANCE_CONFLICT" or
                        "STEP_ADAPTER_NORMAL_POLICY" or "REGION_POSITION_PRECISION" or
                        "REGION_CAMERA_UNSUPPORTED" => error.Message,
                    _ => "VIEWER_UNEXPECTED"
                };
                Console.Error.WriteLine("VIEWER_LOAD_EXCEPTION " + error.GetType().Name);
                Reject(code);
            }
        }
        finally
        {
            if (acquired)
                loadGate.Release();
            if (ReferenceEquals(activeLoad, request))
                activeLoad = null;
            outstandingLoads--;
            if (closing && outstandingLoads == 0)
                _ = Dispatcher.BeginInvoke(new Action(() => { if (!closed) Close(); }));
        }
    }

    private void Reject(string code)
    {
        ClearMesh();
        LastDiagnosticCode = code;
        ViewModel.SetLoadFailure(code);
        Console.WriteLine("VIEWER_LOAD_REJECTED " + code);
    }

    internal void StopForRenderFailure()
    {
        activeLoad?.Cancel();
        ClearMesh();
        ViewModel.UpdateState(ViewerState.RenderFailed);
    }

    private void FitCamera(MeshBounds bounds)
    {
        var min = bounds.Minimum;
        var max = bounds.Maximum;
        var center = new Point3D((min.X + max.X) / 2, (min.Y + max.Y) / 2, (min.Z + max.Z) / 2);
        var half = new Vector3D((max.X - min.X) / 2, (max.Y - min.Y) / 2, (max.Z - min.Z) / 2);
        double radius = half.Length;
        var direction = new Vector3D(4, 3, 5);
        direction.Normalize();
        double aspect = viewport.ActualHeight > 0 ? viewport.ActualWidth / viewport.ActualHeight : 1;
        double distance = Math.Max(radius, 1e-6) * 3.5 / Math.Max(0.1, Math.Min(1, aspect));
        if (viewport.Camera is PerspectiveCamera camera)
        {
            camera.Position = center + direction * distance;
            camera.LookDirection = -direction * distance;
            camera.UpDirection = new Vector3D(0, 0, 1);
            camera.NearPlaneDistance = distance / 1000;
            camera.FarPlaneDistance = distance * 10;
        }
    }

    private void DetachCameraDepth()
    {
        cameraDepth?.Dispose();
        cameraDepth=null;
    }

    internal void ClearMesh()
    {
        Dispatcher.VerifyAccess();
        DetachCameraDepth();
        PublishedRegionalCandidate = null;
        LastSourceFingerprint = null;
        model.IsRendering = false;
        model.Geometry = null;
        viewport.RenderHost?.InvalidateRender();
    }
}
