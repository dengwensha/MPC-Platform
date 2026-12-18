# UI-MS3-A01 — Published renderer dependency audit (UI-F08/M6)

Status: VERIFY; no dependency removal or distribution/product approval.

Start: 1d8559ee6dfc5a2655a5e327ee5b84b55addd560 (renderer and full validation green).
The locked graph identifies HelixToolkit.SharpDX 3.1.2 -> Microsoft.CodeAnalysis.CSharp 4.11.0 -> Microsoft.CodeAnalysis.Common 4.11.0; analyzers 3.3.4 also appear in the restore graph. Restore presence alone does not prove shipped or executed code.

## Evidence gate
- Keep exact locked restore, NuGet audit, Release build and all existing geometry gates.
- Publish the isolated Windows renderer framework-dependent, without apphost, to a fresh directory on the x64 runner, using the existing locked restore. No deployment/installer or product change.
- Inventory every published file (relative path, byte size, SHA-256), Roslyn runtime/resource assets from the actual deps manifest, and managed assembly metadata references to Roslyn without loading the scanned assemblies.
- Exercise the existing cube, same-run guarded STEP and rotated negative control from the published DLL, not the build directory. Record a Roslyn loaded-assembly snapshot after each successful mode.
- Store the JSON, log and images in the same CI artifact. Assert audit identity and runtime observation presence.

A successful audit establishes the measured publish footprint, static references and bounded observed execution. A missing runtime load does not establish safety or removability. No package, lock, target framework, product code, license acceptance or SharpDX owner decision changes here. M6 disposition remains pending evidence and independent review; any exclusion requires a distinct verified experiment.
