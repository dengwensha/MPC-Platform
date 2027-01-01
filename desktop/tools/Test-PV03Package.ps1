# CI only: run the real packaged verifier, with no Viewer launch or physical claim.
param(
    [Parameter(Mandatory=$true)][string]$Package,
    [Parameter(Mandatory=$true)][string]$ExpectedCandidate
)
$ErrorActionPreference = 'Stop'
$Package = (Resolve-Path -LiteralPath $Package).Path
$script = Join-Path $Package 'Invoke-PV03.ps1'
$previous = [System.Globalization.CultureInfo]::CurrentCulture
$negativeRoot = Join-Path (Split-Path -Parent $Package) ("pv03-negative-" + [guid]::NewGuid().ToString('N'))
try {
    foreach ($name in @('tr-TR','en-US')) {
        [System.Threading.Thread]::CurrentThread.CurrentCulture = [System.Globalization.CultureInfo]::GetCultureInfo($name)
        $result = @(& $script -ExpectedCandidate $ExpectedCandidate -VerifyOnly)
        $expected = "PV03_MANIFEST_VERIFY_PASS culture=$name files=127 candidate=$ExpectedCandidate"
        if ($result.Count -ne 1 -or $result[0] -cne $expected) { throw "PV03 culture verification failed: $name" }
        $result[0]
    }
    [System.Threading.Thread]::CurrentThread.CurrentCulture = [System.Globalization.CultureInfo]::GetCultureInfo('tr-TR')
    $native = @(& $script -ExpectedCandidate $ExpectedCandidate -VerifyNativeCapture)
    if ($native.Count -ne 1 -or $native[0] -cne 'PV03_NATIVE_CAPTURE_PASS cases=2 stderr=2 exit_zero=1 exit_nonzero=1 viewer=1') { throw 'PV03 native capture test failed' }
    $native[0]
    # Record the historical matcher outcome on this PowerShell runtime. The
    # owner actually observed this exact accepted filename being rejected.
    $oldRejected = 'fixtures/T003_OBLIQUE_R50.step' -notmatch '^[A-Za-z0-9_./-]+$'
    "PV03_LEGACY_PATH_OBSERVATION culture=tr-TR old_rejected=$oldRejected"
    Copy-Item -LiteralPath $Package -Destination $negativeRoot -Recurse
    $manifest = Join-Path $negativeRoot 'manifest.json'
    $original = Get-Content -LiteralPath $manifest -Raw
    $verifier = Join-Path $negativeRoot 'Invoke-PV03.ps1'
    function Test-ManifestRejection([string]$case,[scriptblock]$mutate,[string]$reason) {
        $m = $original | ConvertFrom-Json
        & $mutate $m
        $m | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifest -Encoding utf8
        try {
            & $verifier -ExpectedCandidate $ExpectedCandidate -VerifyOnly | Out-Null
        } catch {
            if (-not $_.Exception.Message.StartsWith($reason,[StringComparison]::Ordinal)) { throw }
            "PV03_MANIFEST_REJECTION_PASS case=$case culture=tr-TR"
            return
        }
        throw "PV03 expected rejection missing: $case"
    }
    Test-ManifestRejection 'traversal' { param($m) $m.files[0].path='../escape.step' } 'Invalid manifest path'
    Test-ManifestRejection 'absolute' { param($m) $m.files[0].path='/escape.step' } 'Invalid manifest path'
    Test-ManifestRejection 'non-ascii' { param($m) $m.files[0].path='fixtures/' + [char]0x0131 + '.step' } 'Invalid manifest path'
    Test-ManifestRejection 'duplicate-case' {
        param($m) $m.files[1].path=$m.files[0].path.ToUpperInvariant()
        $m.files[1].sha256=$m.files[0].sha256
    } 'Invalid manifest path'
    Test-ManifestRejection 'hash' { param($m) $m.files[0].sha256=('0'*64) } 'Hash mismatch:'
    Test-ManifestRejection 'file-count' { param($m) $m.files=@($m.files | Select-Object -Skip 1) } 'Package file count mismatch'
    Test-ManifestRejection 'candidate' { param($m) $m.candidate_sha=('0'*40) } 'Candidate identity mismatch'
    "PV03_PACKAGE_CULTURE_PASS positive=2 negative=7 files=127"
} finally {
    [System.Threading.Thread]::CurrentThread.CurrentCulture = $previous
    if (Test-Path -LiteralPath $negativeRoot) { Remove-Item -LiteralPath $negativeRoot -Recurse -Force }
}
