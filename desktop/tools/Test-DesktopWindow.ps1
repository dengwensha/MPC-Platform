[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ExecutablePath,

    [Parameter(Mandatory)]
    [string]$EvidencePath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$EvidencePath = [System.IO.Path]::GetFullPath($EvidencePath)
$null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $EvidencePath)

$evidence = [ordered]@{
    schemaVersion = 1
    acceptance = 'CI window smoke; not physical hardware acceptance'
    checkoutCommit = $env:GITHUB_SHA
    reviewedHead = $env:MPC_DESKTOP_REVIEW_HEAD
    os = [System.Environment]::OSVersion.VersionString
    observedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    status = 'FAIL'
    windowObservedMs = $null
    windowTitle = $null
    workingSetBytes = $null
    privateMemoryBytes = $null
    closeElapsedMs = $null
    exitCode = $null
    failure = $null
}
$process = $null
try {
    $exe = (Resolve-Path -LiteralPath $ExecutablePath).Path
    $startup = [System.Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -PassThru

    # Observe the actual application's top-level responding window, not only process creation.
    while ($startup.ElapsedMilliseconds -lt 30000) {
        $process.Refresh()
        if ($process.HasExited) {
            throw "Application exited before a window was observed: $($process.ExitCode)"
        }
        if ($process.MainWindowHandle -ne [IntPtr]::Zero -and
            $process.MainWindowTitle -eq 'MPC' -and $process.Responding) {
            $evidence.windowObservedMs = $startup.ElapsedMilliseconds
            $evidence.windowTitle = $process.MainWindowTitle
            $evidence.workingSetBytes = $process.WorkingSet64
            $evidence.privateMemoryBytes = $process.PrivateMemorySize64
            break
        }
        Start-Sleep -Milliseconds 100
    }

    if ($null -eq $evidence.windowObservedMs) {
        throw 'An MPC main window was not observed within 30 seconds.'
    }

    # Close through the real window lifecycle; a forced kill is never a PASS.
    $closing = [System.Diagnostics.Stopwatch]::StartNew()
    if (-not $process.CloseMainWindow()) {
        throw 'The MPC main window did not accept a close request.'
    }
    if (-not $process.WaitForExit(10000)) {
        throw 'MPC did not exit within 10 seconds of the close request.'
    }
    $evidence.closeElapsedMs = $closing.ElapsedMilliseconds
    $evidence.exitCode = $process.ExitCode
    if ($process.ExitCode -ne 0) {
        throw "MPC returned exit code $($process.ExitCode)."
    }
    $evidence.status = 'PASS'
}
catch {
    $evidence.failure = $_.Exception.Message
    throw
}
finally {
    try {
        if ($null -ne $process) {
            if (-not $process.HasExited) {
                $process.Kill()
                [void]$process.WaitForExit(5000)
            }
            $process.Dispose()
        }
    }
    finally {
        $evidence | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $EvidencePath -Encoding utf8
        Write-Host ($evidence | ConvertTo-Json -Depth 4)
    }
}
