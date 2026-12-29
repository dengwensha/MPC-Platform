$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitProcess) { throw 'Windows x64 required' }
$base = Join-Path $PSScriptRoot 'Client/bin/Release'
$net10 = (Resolve-Path (Join-Path $base 'net10.0/B6P3.Client.exe')).Path
$net8 = (Resolve-Path (Join-Path $base 'net8.0/B6P3.Client.exe')).Path
$out = Join-Path $PSScriptRoot 'p3-evidence'
New-Item -ItemType Directory -Path $out -Force | Out-Null
# Qualification only: prove the actual checked-out B6 source bytes, not just repository metadata.
$pin = '324b1981edac7a2cfd007787499b4ea39980ac46'
$sourcePins = [ordered]@{
    'Library/Lease.cs' = 'f1dd89021323262f47a80fe7e2e619176049b02f'
    'Library/B6P3.Library.csproj' = 'e6086ac4f03c6629f5afa66a83f40f2553fe5df0'
    'Client/Program.cs' = 'bf2815a32e0cf3e687644cd703e3c021803475c7'
    'Recovery-Protocol.md' = 'cadfb35f1dcfad41eca8ade0cf4976899bffb3bf'
}
foreach ($entry in $sourcePins.GetEnumerator()) {
    $sourcePath = Join-Path $PSScriptRoot $entry.Key
    $actual = (git hash-object --no-filters -- $sourcePath)
    if ($LASTEXITCODE -ne 0 -or $actual -cne $entry.Value) { throw "B6 source pin mismatch: $($entry.Key)" }
}
Write-Host "B6_SOURCE_IDENTITY_PASS source=$pin files=4"
$library10 = Get-FileHash -Algorithm SHA256 (Join-Path (Split-Path $net10) 'B6P3.Library.dll')
$library8 = Get-FileHash -Algorithm SHA256 (Join-Path (Split-Path $net8) 'B6P3.Library.dll')
if ($library10.Hash -cne $library8.Hash) { throw 'Supervisor library bytes differ between host runtimes' }
$runtimeConfigs = [ordered]@{}
foreach ($item in @(@{Exe=$net10;Tfm='net10.0';Major='10'},@{Exe=$net8;Tfm='net8.0';Major='8'})) {
    $configPath = [IO.Path]::ChangeExtension($item.Exe, '.runtimeconfig.json')
    $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    if ($config.runtimeOptions.tfm -cne $item.Tfm -or $config.runtimeOptions.framework.name -cne 'Microsoft.NETCore.App' -or $config.runtimeOptions.framework.version -notlike ($item.Major+'.*')) { throw 'Unexpected runtime config' }
    $runtimeConfigs[$item.Tfm] = [ordered]@{ConfigSha256=(Get-FileHash -Algorithm SHA256 $configPath).Hash;ExecutableSha256=(Get-FileHash -Algorithm SHA256 $item.Exe).Hash;Framework=$config.runtimeOptions.framework.version}
}
function Launch([string]$Exe,[string[]]$Arguments) {
    $si = [Diagnostics.ProcessStartInfo]::new($Exe)
    $si.UseShellExecute = $false
    foreach ($arg in $Arguments) { $si.ArgumentList.Add($arg) }
    $p = [Diagnostics.Process]::Start($si)
    if ($null -eq $p) { throw 'process start failed' }
    $null = $p.Handle
    return $p
}
# Publish control markers only after the writer has closed the temporary file.
# Same-directory rename prevents readers from seeing a partially written marker.
function Publish-ControlMarker([string]$Dir,[string]$Name) {
    $destination=Join-Path $Dir $Name
    $temporary=Join-Path $Dir ($Name+'.'+[Guid]::NewGuid().ToString('N')+'.tmp')
    try {
        [IO.File]::WriteAllText($temporary,'ok')
        [IO.File]::Move($temporary,$destination)
    } finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
    }
}
function Wait-Exit($P,[int]$Milliseconds) {
    if (!$P.WaitForExit($Milliseconds)) { throw "process exit not confirmed: $($P.Id)" }
    return $P.ExitCode
}
function Wait-Marker([string]$Dir,[string]$Name,$Owner) {
    $path=Join-Path $Dir $Name
    $sw=[Diagnostics.Stopwatch]::StartNew()
    while (!(Test-Path -LiteralPath $path)) {
        if ($Owner.HasExited -or $sw.Elapsed.TotalSeconds -gt 30) { throw "marker unavailable: $Name" }
        Start-Sleep -Milliseconds 20
    }
    return (Get-Content -LiteralPath $path -Raw)
}
function Attempt([string]$Exe,[string]$Key) {
    $p=Launch $Exe @('try',$Key)
    try { return (Wait-Exit $p 15000) }
    finally {
        if (!$p.HasExited) { $p.Kill(); $null=Wait-Exit $p 5000 }
        $p.Dispose()
    }
}
function Inspect-Recovery([string]$Exe,[string]$Key,[string]$Dir,[string]$Marker) {
    $p=Launch $Exe @('inspect-recovery',$Key,$Dir,$Marker)
    try {
        if ((Wait-Exit $p 15000) -ne 0) { throw 'recovery inspection failed' }
        return (Get-Content -LiteralPath (Join-Path $Dir $Marker) -Raw)
    } finally {
        if (!$p.HasExited) { $p.Kill(); $null=Wait-Exit $p 5000 }
        $p.Dispose()
    }
}
$trials=@()
$finalTrials=@()
foreach ($runtime in @('net10','net8')) {
    $exe=if($runtime -eq 'net10'){$net10}else{$net8}
    $other=if($runtime -eq 'net10'){$net8}else{$net10}
    foreach ($mode in @('lifecycle-stress','cleanup-fault')) {
        $key=[Guid]::NewGuid().ToString('N')
        $dir=Join-Path ([IO.Path]::GetTempPath()) ('mpc-p3r-a05-'+$key)
        New-Item -ItemType Directory -Path $dir | Out-Null
        $p=$null; $w=$null; $g=$null
        $row=[ordered]@{Host=$runtime;Mode=$mode;Cycles=$null;HandlesBefore=$null;HandlesAfter=$null;MaxHandles=$null;ThreadsBefore=$null;ThreadsAfter=$null;MaxThreads=$null;PrivateBefore=$null;PrivateAfter=$null;FaultBusy=$null;TreeTerminal=$null;ReadmissionExit=$null;Outcome='FAIL';Error=$null}
        try {
            $p=Launch $exe @($mode,$key,$dir,$net10)
            if ($mode -eq 'lifecycle-stress') {
                $exit=Wait-Exit $p 120000
                $v=(Get-Content -LiteralPath (Join-Path $dir 'stress-proof') -Raw).Split('|')
                $row.Cycles=[int]$v[0]; $row.HandlesBefore=[int]$v[1]; $row.HandlesAfter=[int]$v[2]; $row.MaxHandles=[int]$v[3]
                $row.ThreadsBefore=[int]$v[4]; $row.ThreadsAfter=[int]$v[5]; $row.MaxThreads=[int]$v[6]
                $row.PrivateBefore=[long]$v[7]; $row.PrivateAfter=[long]$v[8]
                if ($exit -ne 0 -or $row.Cycles -ne 30 -or $row.HandlesAfter -gt ($row.HandlesBefore+4) -or $row.ThreadsAfter -gt ($row.ThreadsBefore+2) -or $row.PrivateAfter -gt ($row.PrivateBefore+16MB)) { throw 'resource growth screen failed' }
            } else {
                $ids=(Wait-Marker $dir 'fault-ready' $p).Split('|')
                $w=[Diagnostics.Process]::GetProcessById([int]$ids[0]); $null=$w.Handle
                $g=[Diagnostics.Process]::GetProcessById([int]$ids[1]); $null=$g.Handle
                $row.FaultBusy=Attempt $other $key
                if ($row.FaultBusy -ne 10 -or $w.HasExited -or $g.HasExited) { throw 'failed cleanup did not preserve admission' }
                Publish-ControlMarker $dir 'fault-cleanup'
                if ((Wait-Exit $p 20000) -ne 0 -or !(Test-Path (Join-Path $dir 'fault-terminal'))) { throw 'explicit cleanup failed' }
                $null=Wait-Exit $w 10000; $null=Wait-Exit $g 10000
                if ((Test-Path (Join-Path $dir 'worker-completed')) -or (Test-Path (Join-Path $dir 'grandchild-completed')) -or (Test-Path (Join-Path $dir 'release'))) { throw 'unexpected normal completion' }
                $row.TreeTerminal=$true
                $w.Dispose(); $w=$null; $g.Dispose(); $g=$null
            }
            $row.ReadmissionExit=Attempt $other $key
            if ($row.ReadmissionExit -ne 0) { throw 'final readmission failed' }
            $row.Outcome='PASS'
        } catch { $row.Error=$_.Exception.Message }
        finally {
            foreach ($proc in @($p,$w,$g)) {
                if ($null -ne $proc) { if (!$proc.HasExited) { $proc.Kill(); $null=Wait-Exit $proc 5000 }; $proc.Dispose() }
            }
            Remove-Item -LiteralPath $dir -Recurse -Force
        }
        $finalTrials += [pscustomobject]$row
    }
}
$recoveryTrials=@()
foreach ($runtime in @('net10','net8')) {
    $exe=if($runtime -eq 'net10'){$net10}else{$net8}
    $other=if($runtime -eq 'net10'){$net8}else{$net10}
    $key=[Guid]::NewGuid().ToString('N')
    $dir=Join-Path ([IO.Path]::GetTempPath()) ('mpc-p3r-a04-'+$key)
    New-Item -ItemType Directory -Path $dir | Out-Null
    $owner=$null; $observer=$null; $worker=$null; $grandchild=$null
    $row=[ordered]@{Host=$runtime;WhileOwned=$null;ActiveOldJob=$null;ActiveAdmission=$null;RepeatedAdmission=$null;EmptyOldJob=$null;EmptyAdmission=$null;AfterHandleRelease=$null;ReadmissionExit=$null;Outcome='FAIL';Error=$null}
    try {
        $owner=Launch $exe @('hold',$key,$dir,$net10)
        $ids=(Wait-Marker $dir 'host-ready' $owner).Split('|')
        $worker=[Diagnostics.Process]::GetProcessById([int]$ids[0]); $null=$worker.Handle
        $grandchild=[Diagnostics.Process]::GetProcessById([int]$ids[1]); $null=$grandchild.Handle
        $row.WhileOwned=Inspect-Recovery $other $key $dir 'owned-inspection'
        if ($row.WhileOwned -ne 'BUSY|unknown') { throw 'inspection bypassed owner' }
        $observer=Launch $net10 @('observer',$key,$dir)
        $null=Wait-Marker $dir 'observer-ready' $observer
        if ($owner.HasExited -or $worker.HasExited -or $grandchild.HasExited) { throw 'old tree not live' }
        $owner.Kill()
        if ((Wait-Exit $owner 10000) -eq 0) { throw 'owner crash absent' }
        $row.ActiveOldJob=Inspect-Recovery $other $key $dir 'active-inspection'
        $row.ActiveAdmission=Attempt $other $key
        $row.RepeatedAdmission=Attempt $exe $key
        if ($row.ActiveOldJob -ne 'RECOVERY_PENDING_ACTIVE|2' -or $row.ActiveAdmission -ne 11 -or $row.RepeatedAdmission -ne 11 -or $worker.HasExited -or $grandchild.HasExited) { throw 'active old job quarantine failed' }
        # Explicit test-controller release of the synthetic children only.
        # Keep observer job handle alive after both children finish.
        Publish-ControlMarker $dir 'release'
        if ((Wait-Exit $worker 15000) -ne 0 -or (Wait-Exit $grandchild 15000) -ne 0) { throw 'synthetic tree terminal proof failed' }
        $row.EmptyOldJob=Inspect-Recovery $other $key $dir 'empty-inspection'
        $row.EmptyAdmission=Attempt $other $key
        if ($row.EmptyOldJob -ne 'RECOVERY_PENDING_EMPTY|0' -or $row.EmptyAdmission -ne 11) { throw 'empty old job incorrectly reused' }
        $worker.Dispose(); $worker=$null
        $grandchild.Dispose(); $grandchild=$null
        Publish-ControlMarker $dir 'observer-release'
        if ((Wait-Exit $observer 10000) -ne 0) { throw 'observer release failed' }
        $row.AfterHandleRelease=Inspect-Recovery $other $key $dir 'absent-inspection'
        if ($row.AfterHandleRelease -ne 'RECHECK_REQUIRED|unknown') { throw 'old job absence not proven' }
        $row.ReadmissionExit=Attempt $other $key
        if ($row.ReadmissionExit -ne 0) { throw 'fresh admission failed' }
        $row.Outcome='PASS'
    } catch { $row.Error=$_.Exception.Message }
    finally {
        foreach ($proc in @($observer,$owner,$worker,$grandchild)) {
            if ($null -ne $proc) { if (!$proc.HasExited) { $proc.Kill(); $null=Wait-Exit $proc 5000 }; $proc.Dispose() }
        }
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
    $recoveryTrials += [pscustomobject]$row
}
$atomicTrials=@()
$admissionTrials=@()
$releaseTrials=@()
foreach ($runtime in @('net10','net8')) {
    $exe=if($runtime -eq 'net10'){$net10}else{$net8}
    $other=if($runtime -eq 'net10'){$net8}else{$net10}
    $key=[Guid]::NewGuid().ToString('N')
    $dir=Join-Path ([IO.Path]::GetTempPath()) ('mpc-p3r-a03-'+$key)
    New-Item -ItemType Directory -Path $dir | Out-Null
    $p=$null; $w=$null; $g=$null
    $row=[ordered]@{Host=$runtime;BusyAfterAcquiringThreadExit=$null;ConcurrentDisposeConfirmed=$false;TreeTerminal=$false;ReadmissionExit=$null;Outcome='FAIL';Error=$null}
    try {
        $p=Launch $exe @('cross-thread-release',$key,$dir,$net10)
        $ids=(Wait-Marker $dir 'cross-ready' $p).Split('|')
        $w=[Diagnostics.Process]::GetProcessById([int]$ids[0]); $null=$w.Handle
        $g=[Diagnostics.Process]::GetProcessById([int]$ids[1]); $null=$g.Handle
        $row.BusyAfterAcquiringThreadExit=Attempt $other $key
        if ($row.BusyAfterAcquiringThreadExit -ne 10) { throw 'mutex ownership lost when caller thread exited' }
        Publish-ControlMarker $dir 'cross-dispose'
        if ((Wait-Exit $p 30000) -ne 0 -or !(Test-Path (Join-Path $dir 'cross-terminal'))) { throw 'concurrent dispose proof missing' }
        $row.ConcurrentDisposeConfirmed=$true
        $null=Wait-Exit $w 10000; $null=Wait-Exit $g 10000
        if ((Test-Path (Join-Path $dir 'worker-completed')) -or (Test-Path (Join-Path $dir 'grandchild-completed')) -or (Test-Path (Join-Path $dir 'release'))) { throw 'unexpected normal completion' }
        $row.TreeTerminal=$true
        $w.Dispose(); $w=$null; $g.Dispose(); $g=$null
        $row.ReadmissionExit=Attempt $other $key
        if ($row.ReadmissionExit -ne 0) { throw 'readmission failed' }
        $row.Outcome='PASS'
    } catch { $row.Error=$_.Exception.Message }
    finally {
        foreach ($proc in @($p,$w,$g)) {
            if ($null -ne $proc) { if (!$proc.HasExited) { $proc.Kill(); $null=Wait-Exit $proc 5000 }; $proc.Dispose() }
        }
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
    $releaseTrials += [pscustomobject]$row
}
foreach ($runtime in @('net10','net8')) {
    $exe=if($runtime -eq 'net10'){$net10}else{$net8}
    $key=[Guid]::NewGuid().ToString('N')
    $dir=Join-Path ([IO.Path]::GetTempPath()) ('mpc-p3r-a02-'+$key)
    New-Item -ItemType Directory -Path $dir | Out-Null
    $p=$null
    $row=[ordered]@{Host=$runtime;SameThread=$null;OtherThread=$null;DifferentKey=$null;AfterRelease=$null;Outcome='FAIL';Error=$null}
    try {
        $p=Launch $exe @('local-admission',$key,$dir)
        if ((Wait-Exit $p 20000) -ne 0) { throw 'local admission test failed' }
        $values=(Get-Content -LiteralPath (Join-Path $dir 'admission-proof') -Raw).Split('|')
        $row.SameThread=$values[0]; $row.OtherThread=$values[1]; $row.DifferentKey=$values[2]; $row.AfterRelease=$values[3]
        if ($row.SameThread -ne 'BUSY' -or $row.OtherThread -ne 'BUSY' -or $row.DifferentKey -ne 'ADMITTED' -or $row.AfterRelease -ne 'ADMITTED') { throw 'admission proof mismatch' }
        $row.Outcome='PASS'
    } catch { $row.Error=$_.Exception.Message }
    finally {
        if ($null -ne $p) { if (!$p.HasExited) { $p.Kill(); $null=Wait-Exit $p 5000 }; $p.Dispose() }
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
    $admissionTrials += [pscustomobject]$row
}
foreach ($hostRuntime in @('net10','net8')) {
    $hostExe=if($hostRuntime -eq 'net10'){$net10}else{$net8}
    $otherExe=if($hostRuntime -eq 'net10'){$net8}else{$net10}
    foreach ($mode in @('invalid-attribute','pre-resume-crash','forced')) {
        $key=[Guid]::NewGuid().ToString('N')
        $dir=Join-Path ([IO.Path]::GetTempPath()) ('mpc-p3r-'+$key)
        New-Item -ItemType Directory -Path $dir | Out-Null
        $owner=$null; $worker=$null; $grandchild=$null
        $row=[ordered]@{Host=$hostRuntime;Mode=$mode;AtomicMember=$false;TerminalConfirmed=$false;ReadmissionExit=$null;Outcome='FAIL';Error=$null}
        try {
            $owner=Launch $hostExe @($mode,$key,$dir,$net10)
            if ($mode -eq 'invalid-attribute') {
                if ((Wait-Exit $owner 15000) -ne 0 -or !(Test-Path (Join-Path $dir 'invalid-rejected'))) { throw 'invalid attribute not rejected' }
                $row.TerminalConfirmed=$true
            } else {
                $member=(Wait-Marker $dir 'atomic-member' $owner).Split('|')
                if ($member[1] -ne '1') { throw 'pre-resume membership absent' }
                $worker=[Diagnostics.Process]::GetProcessById([int]$member[0]); $null=$worker.Handle
                $row.AtomicMember=$true
                if ($mode -eq 'pre-resume-crash') {
                    if ($worker.HasExited -or (Test-Path (Join-Path $dir 'tree'))) { throw 'unexpected execution before resume' }
                    $owner.Kill()
                    if ((Wait-Exit $owner 10000) -eq 0) { throw 'owner crash missing' }
                    $null=Wait-Exit $worker 15000
                    if (Test-Path (Join-Path $dir 'tree')) { throw 'suspended worker executed' }
                } else {
                    $ready=(Wait-Marker $dir 'host-ready' $owner).Split('|')
                    $grandchild=[Diagnostics.Process]::GetProcessById([int]$ready[1]); $null=$grandchild.Handle
                    # Separate control marker: do not allow child normal completion.
                    Publish-ControlMarker $dir 'force-owner'
                    if ((Wait-Exit $owner 20000) -ne 0 -or !(Test-Path (Join-Path $dir 'forced-terminal'))) { throw 'retained forced proof missing' }
                    $null=Wait-Exit $worker 10000; $null=Wait-Exit $grandchild 10000
                    if ((Test-Path (Join-Path $dir 'worker-completed')) -or (Test-Path (Join-Path $dir 'grandchild-completed'))) { throw 'unexpected normal completion' }
                }
                $row.TerminalConfirmed=$true
                $worker.Dispose(); $worker=$null
                if ($null -ne $grandchild) { $grandchild.Dispose(); $grandchild=$null }
            }
            $row.ReadmissionExit=Attempt $otherExe $key
            if ($row.ReadmissionExit -ne 0) { throw 'readmission failed' }
            $row.Outcome='PASS'
        } catch { $row.Error=$_.Exception.Message }
        finally {
            foreach ($p in @($owner,$worker,$grandchild)) {
                if ($null -ne $p) { if (!$p.HasExited) { $p.Kill(); $null=Wait-Exit $p 5000 }; $p.Dispose() }
            }
            Remove-Item -LiteralPath $dir -Recurse -Force
        }
        $atomicTrials += [pscustomobject]$row
    }
}
foreach ($case in @(
    @{Mode='normal';Host='net10'},
    @{Mode='normal';Host='net8'},
    @{Mode='crash';Host='net10'},
    @{Mode='crash';Host='net8'},
    @{Mode='held-handle-recovery';Host='net10'},
    @{Mode='held-handle-recovery';Host='net8'}
)) {
    $key=[Guid]::NewGuid().ToString('N')
    $dir=Join-Path ([IO.Path]::GetTempPath()) ('mpc-p3-'+$key)
    New-Item -ItemType Directory -Path $dir | Out-Null
    $hostExe=if($case.Host -eq 'net10'){$net10}else{$net8}
    $otherExe=if($case.Host -eq 'net10'){$net8}else{$net10}
    $owner=$null; $worker=$null; $grandchild=$null; $observer=$null
    $row=[ordered]@{Mode=$case.Mode; Host=$case.Host; OtherRuntime=if($case.Host -eq 'net10'){'net8'}else{'net10'}; LibrarySha256=$null; Runtime=$null; ActiveBefore=$null; BreakawayError=$null; BusyExit=$null; RecoveryExit=$null; OldTreeAliveAtRecovery=$null; OwnerExit=$null; WorkerExit=$null; GrandchildExit=$null; ActiveAfterNormal=$null; ReadmissionExit=$null; WorkerCompleted=$null; GrandchildCompleted=$null; ReleaseIssued=$null; Outcome='FAIL'; Error=$null}
    try {
        $owner=Launch $hostExe @('hold',$key,$dir,$net10)
        $ready=(Wait-Marker $dir 'host-ready' $owner).Split('|')
        $worker=[Diagnostics.Process]::GetProcessById([int]$ready[0])
        $grandchild=[Diagnostics.Process]::GetProcessById([int]$ready[1])
        $null=$worker.Handle; $null=$grandchild.Handle
        $row.BreakawayError=[int]$ready[2]
        $row.ActiveBefore=[int]$ready[3]
        $row.LibrarySha256=$ready[4]; $row.Runtime=$ready[5]
        $row.BusyExit=Attempt $otherExe $key
        if ($row.BusyExit -ne 10 -or $row.ActiveBefore -ne 2 -or $row.BreakawayError -ne 5) { throw 'busy/tree/breakaway check failed' }
        if ($case.Mode -eq 'normal') {
            Publish-ControlMarker $dir 'release'
            $row.OwnerExit=Wait-Exit $owner 20000
            if ($row.OwnerExit -ne 0) { throw 'normal owner exit failed' }
            $row.ActiveAfterNormal=[int](Get-Content -LiteralPath (Join-Path $dir 'job-empty') -Raw)
            if ($row.ActiveAfterNormal -ne 0 -or (Get-Content -LiteralPath (Join-Path $dir 'retained-terminal') -Raw) -ne '0') { throw 'job or retained terminal proof missing' }
        } else {
            if ($case.Mode -eq 'held-handle-recovery') {
                $observer=Launch $net10 @('observer',$key,$dir)
                $null=Wait-Marker $dir 'observer-ready' $observer
            }
            # Terminate only the isolated synthetic client; not its children.
            if ($owner.HasExited -or $worker.HasExited -or $grandchild.HasExited) { throw 'tree not live immediately before forced owner exit' }
            $owner.Kill()
            $row.OwnerExit=Wait-Exit $owner 10000
            if ($case.Mode -eq 'held-handle-recovery') {
                $row.OldTreeAliveAtRecovery=(!$worker.HasExited -and !$grandchild.HasExited)
                if (!$row.OldTreeAliveAtRecovery) { throw 'fault injection did not retain old tree' }
                $row.RecoveryExit=Attempt $otherExe $key
                if ($row.RecoveryExit -ne 11 -or $worker.HasExited -or $grandchild.HasExited) { throw 'old live job admitted or disappeared' }
                Publish-ControlMarker $dir 'observer-release'
                if ((Wait-Exit $observer 10000) -ne 0) { throw 'observer release failed' }
            }
        }
        $row.WorkerExit=Wait-Exit $worker 15000
        $row.GrandchildExit=Wait-Exit $grandchild 15000
        $row.WorkerCompleted=Test-Path -LiteralPath (Join-Path $dir 'worker-completed')
        $row.GrandchildCompleted=Test-Path -LiteralPath (Join-Path $dir 'grandchild-completed')
        $row.ReleaseIssued=Test-Path -LiteralPath (Join-Path $dir 'release')
        if ($case.Mode -eq 'normal') {
            if ($row.WorkerExit -ne 0 -or $row.GrandchildExit -ne 0 -or !$row.WorkerCompleted -or !$row.GrandchildCompleted -or !$row.ReleaseIssued) { throw 'normal completion proof missing' }
        } else {
            # Kill-on-close does not promise nonzero exit codes. Exact retained handles
            # must signal, the controller must never issue release, and neither
            # child may reach its explicit normal-completion marker.
            if ($row.OwnerExit -eq 0 -or $row.ReleaseIssued -or $row.WorkerCompleted -or $row.GrandchildCompleted) { throw 'unexpected normal completion during crash' }
        }
        # Release our exact process handles before checking named-job destruction.
        $worker.Dispose(); $worker=$null
        $grandchild.Dispose(); $grandchild=$null
        $row.ReadmissionExit=Attempt $otherExe $key
        if ($row.ReadmissionExit -ne 0) { throw 'readmission after confirmed tree exit failed' }
        $row.Outcome='PASS'
    } catch { $row.Error=$_.Exception.Message }
    finally {
        foreach($p in @($observer,$owner,$worker,$grandchild)) {
            if ($null -ne $p) {
                if (!$p.HasExited) { $p.Kill(); $null=Wait-Exit $p 5000 }
                $p.Dispose()
            }
        }
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
    $trials += [pscustomobject]$row
}
$hashes=@($trials | ForEach-Object LibrarySha256 | Where-Object {$_} | Sort-Object -Unique)
$identical=($hashes.Count -eq 1 -and @($trials | Where-Object { !$_.LibrarySha256 }).Count -eq 0)
# PowerShell -and/-or evaluation must not couple the two host alternatives.
function Test-HostRuntimeProof($Row,[string]$ExpectedHash) {
    if ($Row.Host -ceq 'net10') { $major = '10' }
    elseif ($Row.Host -ceq 'net8') { $major = '8' }
    else { return $false }
    return (($Row.Runtime -like ($major+'.*')) -and ($Row.LibrarySha256 -ceq $ExpectedHash))
}
$runtimeProofControls = @(
    @{Host='net10';Runtime='10.0.16';LibrarySha256='TEST';Expected=$true},
    @{Host='net8';Runtime='8.0.34';LibrarySha256='TEST';Expected=$true},
    @{Host='net10';Runtime='8.0.34';LibrarySha256='TEST';Expected=$false},
    @{Host='net8';Runtime='10.0.16';LibrarySha256='TEST';Expected=$false},
    @{Host='net10';Runtime='10.0.16';LibrarySha256='WRONG';Expected=$false},
    @{Host='unknown';Runtime='10.0.16';LibrarySha256='TEST';Expected=$false}
)
foreach ($control in $runtimeProofControls) {
    if ((Test-HostRuntimeProof $control 'TEST') -ne $control.Expected) { throw 'Runtime proof control failed' }
}
Write-Host 'SUPERVISOR_RUNTIME_PROOF_CONTROLS_PASS positive=2 negative=4'
$runtimeMatches = @($trials | Where-Object { Test-HostRuntimeProof $_ $library10.Hash }).Count
$runtimeProof = ($runtimeMatches -eq 6 -and @($trials | Where-Object Host -ceq 'net10').Count -eq 3 -and @($trials | Where-Object Host -ceq 'net8').Count -eq 3)
Write-Host "SUPERVISOR_RUNTIME_PROOF matched=$runtimeMatches expected=6 result=$runtimeProof"
$pass=($runtimeProof -and $finalTrials.Count -eq 4 -and @($finalTrials | Where-Object Outcome -ne 'PASS').Count -eq 0 -and $trials.Count -eq 6 -and $recoveryTrials.Count -eq 2 -and @($recoveryTrials | Where-Object Outcome -ne 'PASS').Count -eq 0 -and $releaseTrials.Count -eq 2 -and @($releaseTrials | Where-Object Outcome -ne 'PASS').Count -eq 0 -and $admissionTrials.Count -eq 2 -and @($admissionTrials | Where-Object Outcome -ne 'PASS').Count -eq 0 -and $identical -and @($trials | Where-Object Outcome -ne 'PASS').Count -eq 0 -and $atomicTrials.Count -eq 6 -and @($atomicTrials | Where-Object Outcome -ne 'PASS').Count -eq 0)
$report=[ordered]@{Experiment='MPC-UI-03-A01-S03-NET10';Sha=$env:GITHUB_SHA;OS=[Environment]::OSVersion.VersionString;Scope='cooperating clients, same Windows session, synthetic net10 worker and grandchild, atomic Job-list creation and retained handle; dedicated mutex owner and concurrent cross-thread dispose; no product output';SourceCommit=$pin;SourceBlobs=$sourcePins;LibrarySha256=$library10.Hash;RuntimeConfigs=$runtimeConfigs;RuntimeProof=$runtimeProof;ChildRuntime='net10.0';SameLibraryBytes=$identical;Outcome=if($pass){'SCOPED_PASS'}else{'FAIL'};Trials=$trials;AtomicTrials=$atomicTrials;AdmissionTrials=$admissionTrials;ReleaseTrials=$releaseTrials;RecoveryTrials=$recoveryTrials;FinalTrials=$finalTrials}
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'P3.json') -Encoding UTF8
$report | ConvertTo-Json -Depth 8 | Write-Host
if (!$pass) { throw 'P3 feasibility incomplete' }
Write-Host 'SUPERVISOR_NET10_QUALIFICATION_PASS trials=22 hosts=net8,net10 child=net10'
