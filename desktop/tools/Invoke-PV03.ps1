# Internal prototype only; no install or local repository modification.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[0-9a-fA-F]{40}$')][string]$ExpectedCandidate,
    [switch]$VerifyOnly,
    [switch]$Regional,
    [switch]$VerifyNativeCapture
)
$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 may turn redirected native stderr into a terminating
# NativeCommandError under Stop, even when the process is successful.
# Capture the original streams separately and decide from the real exit code.
function Invoke-PV03Native {
    param([string]$Executable, [string[]]$NativeArguments, [string]$Log)
    $exe = (Get-Command -Name $Executable -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    $quoted = @(foreach ($arg in $NativeArguments) {
        # All callers provide fixed flags, file paths or encoded test commands.
        if ($arg.Contains('"') -or $arg.EndsWith('\')) { throw 'Invalid native argument' }
        '"' + $arg + '"'
    })
    $stdout = $Log + '.stdout'
    $stderr = $Log + '.stderr'
    $process = Start-Process -FilePath $exe -ArgumentList $quoted -NoNewWindow -Wait -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    try {
        $code = $process.ExitCode
        @(Get-Content -LiteralPath $stdout -Encoding UTF8; Get-Content -LiteralPath $stderr -Encoding UTF8) |
            Tee-Object -FilePath $Log | Out-Host
        return $code
    } finally {
        $process.Dispose()
    }
}
$package = $PSScriptRoot
$m = Get-Content -LiteralPath (Join-Path $package 'manifest.json') -Raw | ConvertFrom-Json
if ($m.schema -ne 1 -or $m.candidate_sha -cne $ExpectedCandidate) { throw 'Candidate identity mismatch' }
$files = @(Get-ChildItem -LiteralPath $package -File -Recurse -Force | Where-Object { $_.FullName -ne (Join-Path $package 'manifest.json') })
if ($files.Count -ne @($m.files).Count) { throw 'Package file count mismatch' }
# Match ASCII paths case-sensitively and independently of Windows culture.
# Ordinal case-insensitive duplicate detection follows Windows file semantics.
$seen = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($f in $m.files) {
    if ($f.path -isnot [string] -or
        -not ([regex]::IsMatch($f.path, '\A[A-Za-z0-9_./-]+\z', [System.Text.RegularExpressions.RegexOptions]::CultureInvariant)) -or
        $f.path -cmatch '(^|/)\.\.?(/|$)' -or $f.path.StartsWith('/') -or
        $f.path.EndsWith('/') -or $f.path.Contains('//') -or -not ($seen.Add($f.path))) { throw 'Invalid manifest path' }
    $path = Join-Path $package $f.path
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $f.sha256) { throw "Hash mismatch: $($f.path)" }
}
if ($VerifyOnly) {
    "PV03_MANIFEST_VERIFY_PASS culture=$([System.Globalization.CultureInfo]::CurrentCulture.Name) files=$($files.Count) candidate=$ExpectedCandidate"
    return
}
if ($VerifyNativeCapture) {
    $test = Join-Path ([IO.Path]::GetTempPath()) ("mpc-native-capture-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $test | Out-Null
    try {
        foreach ($expectedExit in @(0,7)) {
            $command = "[Console]::Out.WriteLine('PV03_TEST_STDOUT'); [Console]::Error.WriteLine('PV03_TEST_STDERR'); exit $expectedExit"
            $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
            $log = Join-Path $test "$expectedExit.log"
            $code = Invoke-PV03Native -Executable 'powershell.exe' -NativeArguments @('-NoProfile','-NonInteractive','-EncodedCommand',$encoded) -Log $log
            if ($code -ne $expectedExit -or
                @(Get-Content -LiteralPath ($log+'.stdout')) -cnotcontains 'PV03_TEST_STDOUT' -or
                @(Get-Content -LiteralPath ($log+'.stderr')) -cnotcontains 'PV03_TEST_STDERR' -or
                @(Get-Content -LiteralPath $log) -cnotcontains 'PV03_TEST_STDOUT' -or
                @(Get-Content -LiteralPath $log) -cnotcontains 'PV03_TEST_STDERR') { throw 'Native stream/exit capture validation failed' }
        }
        # Run the exact failing entry through the same launcher in CI.
        $log = Join-Path $test 'regional-plane.log'
        $app = Join-Path $package 'integration/MPC.Viewer.Worker.Integration.Probe.dll'
        $code = Invoke-PV03Native -Executable 'dotnet' -NativeArguments @($app,'--v1-regional-publication-ci') -Log $log
        $records = @(Get-Content -LiteralPath $log)
        if ($code -ne 0 -or
            $records -cnotcontains 'VIEWER_LOAD_REJECTED REGION_POSITION_PRECISION' -or
            $records -cnotcontains 'CP01_REGIONAL_PUBLICATION_PASS reads=3 admissions=3 publications=2 legacy_reject=1 regional_reject=1 frames=3 clear=1' -or
            @(Get-Content -LiteralPath ($log+'.stderr')) -cnotcontains 'VIEWER_LOAD_EXCEPTION InvalidOperationException') { throw 'Packaged regional plane native capture failed' }
        'PV03_NATIVE_CAPTURE_PASS cases=2 stderr=2 exit_zero=1 exit_nonzero=1 viewer=1'
    } finally {
        Remove-Item -LiteralPath $test -Recurse -Force
    }
    return
}
$ev = Join-Path (Split-Path -Parent $package) ("MPC-PV03-Evidence-" + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $ev | Out-Null
Copy-Item -LiteralPath (Join-Path $package 'manifest.json') -Destination $ev
$envLog = Join-Path $ev 'environment.log'
"candidate=$ExpectedCandidate checkout=$($m.checkout_sha) run=$($m.run_id) attempt=$($m.run_attempt) verified_files=$($files.Count)" | Tee-Object -FilePath $envLog
dotnet --list-runtimes | Tee-Object -FilePath $envLog -Append
if ($LASTEXITCODE -ne 0) { throw 'Runtime inventory failed' }
Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version, BuildNumber, OSArchitecture | Out-String | Tee-Object -FilePath $envLog -Append
Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion | Out-String | Tee-Object -FilePath $envLog -Append
$worker = Join-Path $package 'worker/MPC.Mesh.Worker.Probe.exe'
$app = Join-Path $package 'integration/MPC.Viewer.Worker.Integration.Probe.dll'
$cases = @(
  @{ Label='oblique-absent'; File='T003_OBLIQUE_R50.step'; Triangles=632; Content='9748D8FA3FBEB2E6D6D1C652397C4F80C44C58AE71E6A75371C3564772F720A1' },
  @{ Label='cone-45-z'; File='RU-QuarterCone.step'; Triangles=36; Content='4DE323903421FE5B0B7BFF808B0B38B0F4DB869586F98FEFB7C3F4277BEF77A4' },
  @{ Label='cone-45-oblique'; File='RU-QuarterCone-45-Oblique.step'; Triangles=76; Content='8E7B20C9AB5EDF5397F38132BCA7D87B952FDB3F13E9FB36080EC4C7E19AD0FA' },
  @{ Label='cone-5-z'; File='RU-QuarterCone-5-Z.step'; Triangles=24; Content='C13C0B9F10B197693545B6F3326AD156344EEAB9D6E2F10321F5E01A66CC0E47' },
  @{ Label='cone-5-oblique'; File='RU-QuarterCone-5-Oblique.step'; Triangles=96; Content='9F4A708B1942975D34B3A332F49314E97C2389586693B4C7EDCD5E89A89B918A' }
)
if ($Regional) {
    # CP01: hardware evidence for opt-in local-frame publication only.
    # The existing default PV03 path and all manifest checks remain unchanged.
    $log = Join-Path $ev 'regional-plane-automatic.log'
    $code = Invoke-PV03Native -Executable 'dotnet' -NativeArguments @($app,'--v1-regional-publication-ci') -Log $log
    if ($code -ne 0) { throw 'Regional plane automatic run failed' }
    $records = @(Get-Content -LiteralPath $log)
    if (@($records | Where-Object { $_ -cmatch '^CP01_REGIONAL_PLANE_ENV driver=Hardware ' }).Count -ne 1 -or
        $records -notcontains 'CP01_REGIONAL_PUBLICATION_PASS reads=3 admissions=3 publications=2 legacy_reject=1 regional_reject=1 frames=3 clear=1') { throw 'Regional plane hardware evidence missing' }
    Write-Host "MANUAL: synthetic 5000 mm plane (not STEP). Orbit, Shift+right pan, wheel zoom, screenshot to $ev. Close window."
    $log = Join-Path $ev 'regional-plane-manual.log'
    $code = Invoke-PV03Native -Executable 'dotnet' -NativeArguments @($app,'--v1-regional-plane-manual') -Log $log
    if ($code -ne 0) { throw 'Regional plane manual run failed' }
    $records = @(Get-Content -LiteralPath $log)
    if (@($records | Where-Object { $_ -cmatch '^CP01_REGIONAL_PLANE_ENV driver=Hardware ' }).Count -ne 1 -or
        $records -notcontains 'CP01_REGIONAL_PLANE_MANUAL_READY span=5000 owner_visual_review=REQUIRED' -or
        $records -notcontains 'CP01_REGIONAL_PLANE_MANUAL_CLOSE_PASS reads=1 admissions=1 publications=1 outstanding=0') { throw 'Regional plane manual evidence missing' }
    foreach ($case in @($cases | Where-Object { $_.Label -cin @('oblique-absent','cone-45-oblique') })) {
        $source = Join-Path $package ("fixtures/" + $case.File)
        $negative = Join-Path $ev ($case.Label + '-unreviewed.step')
        [IO.File]::WriteAllBytes($negative, [byte[]]([IO.File]::ReadAllBytes($source) + [byte]10))
        $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        $frame = "^CP01_REGIONAL_WORKER_FRAME_PASS case=$($case.Label) source=$hash profile_sha256=[0-9A-F]{64} content_sha256=$($case.Content) binding_sha256=([0-9A-F]{64}|n/a) triangles=$($case.Triangles) max_component_mm=[0-9.Ee+-]+ checkpoints=6 reads=1 workers=1 audits=1 admissions=1 publications=1$"
        $log = Join-Path $ev ($case.Label + '-regional-automatic.log')
        $code = Invoke-PV03Native -Executable 'dotnet' -NativeArguments @($app,$worker,$source,$negative,$case.Label,'--v1-regional-worker-ci') -Log $log
        if ($code -ne 0) { throw "Regional automatic run failed: $($case.Label)" }
        $records = @(Get-Content -LiteralPath $log)
        if (@($records | Where-Object { $_ -cmatch '^VIEWER_V2_ENV driver=Hardware ' }).Count -ne 1 -or
            @($records | Where-Object { $_ -cmatch $frame }).Count -ne 1 -or
            $records -notcontains "CP01_REGIONAL_WORKER_PASS case=$($case.Label) reads=2 workers=2 audits=1 admissions=1 publications=1 cleanup=2 outstanding=0") { throw 'Regional automatic evidence missing' }
        Write-Host "MANUAL: $($case.Label) - orbit, Shift+right pan, wheel zoom, screenshot to $ev. Close window."
        $log = Join-Path $ev ($case.Label + '-regional-manual.log')
        $code = Invoke-PV03Native -Executable 'dotnet' -NativeArguments @($app,$worker,$source,$negative,$case.Label,'--v1-regional-manual') -Log $log
        if ($code -ne 0) { throw "Regional manual run failed: $($case.Label)" }
        $records = @(Get-Content -LiteralPath $log)
        if (@($records | Where-Object { $_ -cmatch '^VIEWER_V2_ENV driver=Hardware ' }).Count -ne 1 -or
            @($records | Where-Object { $_ -cmatch $frame }).Count -ne 1 -or
            $records -notcontains "CP01_REGIONAL_MANUAL_READY case=$($case.Label) owner_visual_review=REQUIRED" -or
            $records -notcontains "CP01_REGIONAL_MANUAL_CLOSE_PASS case=$($case.Label) reads=1 workers=1 audits=1 admissions=1 publications=1 cleanup=1 outstanding=0") { throw 'Regional manual evidence missing' }
    }
    "CP01_REGIONAL_HARDWARE_CAPTURE_COMPLETE synthetic=1 step=2 owner_visual_review=REQUIRED" | Tee-Object -FilePath $envLog -Append
    Write-Host "Evidence folder: $ev"
    return
}
foreach ($case in $cases) {
    $source = Join-Path $package ("fixtures/" + $case.File)
    $negative = Join-Path $ev ($case.Label + '-unreviewed.step')
    [IO.File]::WriteAllBytes($negative, [byte[]]([IO.File]::ReadAllBytes($source) + [byte]10))
    $log = Join-Path $ev ($case.Label + '-automatic.log')
    $code = Invoke-PV03Native -Executable 'dotnet' -NativeArguments @($app,$worker,$source,$negative,$case.Label) -Log $log
    "case=$($case.Label) automatic_exit=$code" | Tee-Object -FilePath $envLog -Append
    if ($code -ne 0) { throw "Automatic run failed: $($case.Label)" }
    $records = @(Get-Content -LiteralPath $log)
    if (@($records | Where-Object { $_ -match '^VIEWER_V2_ENV driver=Hardware ' }).Count -ne 1) { throw 'Hardware rendering not observed' }
    $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
    if ($records -notcontains "VIEWER_V2_FRAME_PASS triangles=$($case.Triangles) source=$hash") { throw 'Frame identity mismatch' }
    Write-Host "MANUAL: $($case.Label) - orbit (right drag), pan (Shift+right drag), zoom (wheel), inspect geometry and save screenshot to $ev. Close window to continue."
    $log = Join-Path $ev ($case.Label + '-manual.log')
    $code = Invoke-PV03Native -Executable 'dotnet' -NativeArguments @($app,$worker,$source,$negative,$case.Label,'--physical') -Log $log
    "case=$($case.Label) manual_exit=$code" | Tee-Object -FilePath $envLog -Append
    if ($code -ne 0) { throw "Manual run failed: $($case.Label)" }
    $records = @(Get-Content -LiteralPath $log)
    if (@($records | Where-Object { $_ -match '^VIEWER_V2_ENV driver=Hardware ' }).Count -ne 1 -or
        @($records | Where-Object { $_ -cmatch "^VIEWER_PV03_FRAME_PASS case=$($case.Label) triangles=$($case.Triangles) source=$hash profile_sha256=[0-9A-F]{64} content_sha256=$($case.Content) binding_sha256=([0-9A-F]{64}|n/a)$" }).Count -ne 1 -or
        @($records | Where-Object { $_ -cmatch "^VIEWER_PV03_CLOSE_PASS case=$($case.Label) calls=[0-9]+ cleanup=[0-9]+ outstanding=0$" }).Count -ne 1) { throw 'Manual frame/close evidence missing' }
}
"PV03_AUTOMATIC_AND_MANUAL_FRAME_CAPTURE_COMPLETE cases=5 Owner gesture/screenshot review still required" | Tee-Object -FilePath $envLog -Append
Write-Host "Evidence folder: $ev"
