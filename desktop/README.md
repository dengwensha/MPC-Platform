# MPC Desktop — isolated SDK foundation

MPC-UI-01-A02-S01. This is a minimal standalone Windows WPF build candidate,
not a functional CAD viewer or release. No project or package references
to the Core, Worker, SOLIDWORKS host, MVVM or rendering libraries are added.
The repository-wide analyzer and warning policy remains inherited.

From a Windows machine with .NET SDK 10.0.405 installed:

```powershell
cd desktop
dotnet --version
dotnet build MPC.Desktop.sln -c Release --warnaserror
dotnet run --project MPC.Desktop/MPC.Desktop.csproj -c Release --no-build
```

Run SDK commands from this directory to select the nested global.json.
Root commands continue to select the unchanged root SDK.

The separate Desktop Foundation CI builds the WPF application and verifies
that its output and dependency manifest exist without MPC runtime dependencies.
A CI build does not prove that a window opens on physical hardware. Actual physical window interaction, MVVM, viewport, application contracts, and Core integration
remain follow-up gates. No product acceptance is claimed.

## S02 — First working Desktop window

The separate Windows CI publishes a framework-dependent x64 candidate and
launches that exact executable. The smoke test observes an MPC-titled
responding main window within 30 seconds, captures process working set and
private memory, requests a normal window close, and requires exit code zero
within 10 seconds. Forced cleanup is never considered a PASS.

The startup value is time to observed responding window (100 ms polling);
the memory readings are single process snapshots, not peak/resident budget
acceptance or a physical GPU benchmark. The 30/10 second limits are smoke
timeouts, not product performance targets. Evidence records the reviewed head
and checkout commit separately. A noninteractive runner may block window
observation; such a failure must not be reported as a verified startup.

For a later physical smoke test, download the successful workflow artifact
`mpc-desktop-win-x64-framework-dependent`, extract all its files to a folder,
and run `MPC.Desktop.exe` on Windows x64 with the .NET 10 Windows Desktop
Runtime installed. No SDK is needed for the published application. This is
an unsigned development candidate, not an installer or production release.
Open, resize, minimize/restore and close the window normally; record observed
behavior, runtime version and machine configuration. Do not bypass Windows
security warnings. Physical acceptance remains pending until observed.

The `mpc-desktop-window-evidence` artifact contains the smoke result.
No geometry, MVVM, renderer or Core changes are included in S02.

## S03 — Minimum MVVM foundation

The shell owns a dependency-free `MainWindowViewModel`, created once by its
window and consumed through WPF DataContext and one-way status binding. The
initial status is "No model loaded". The view model uses standard
`INotifyPropertyChanged` with duplicate-value suppression and has no WPF,
Core or renderer dependencies. No package or shared abstraction is needed.

The separate package-free Windows smoke harness verifies initial state,
the correct change event, duplicate notification suppression, actual window
DataContext and initial/updated WPF binding values. Run from this directory:

```powershell
dotnet run --project tests/MPC.Desktop.SmokeTests/MPC.Desktop.SmokeTests.csproj -c Release
```

The existing external executable lifecycle check, packaging and full Core
regression remain required. No commands are added until there is a real user
action to implement; no model import, viewport or rendering behavior is implied.

## S04 — Independent Desktop CI gate

The Desktop workflow runs on relevant pull requests targeting main, relevant
pushes to main after integration, and manual dispatch when available on the
default branch. Both automatic triggers use the same scope: desktop files,
the Desktop workflow itself, and the inherited root Directory.Build.props.
The job uses the nested SDK, builds and checks the shell and MVVM harness,
publishes a Windows x64 candidate, and verifies its actual window lifecycle.

Core CI remains separate and must also pass for a Desktop delivery. Desktop
success does not establish Core or physical hardware acceptance. The main-push
trigger will be observable only after the workflow reaches main; PR runs verify
the Desktop job in advance. Do not merge solely to test the trigger.
