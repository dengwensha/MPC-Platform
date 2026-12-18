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
A CI build does not prove that a window opens on physical hardware. Actual
window interaction, MVVM, viewport, application contracts, and Core integration
remain follow-up gates. No product acceptance is claimed.
