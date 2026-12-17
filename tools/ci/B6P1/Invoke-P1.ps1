$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if (-not [Environment]::Is64BitProcess -or $env:OS -ne 'Windows_NT') { throw 'Windows x64 required' }
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.ComponentModel;
public static class P1Native {
    [StructLayout(LayoutKind.Sequential)]
    public struct Counters {
        public uint cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct BasicLimit {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct ExtendedLimit {
        public BasicLimit BasicLimitInformation;
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount,
            ReadTransferCount, WriteTransferCount, OtherTransferCount;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
    [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    public static extern IntPtr CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryInformationJobObject(IntPtr job, int kind, out ExtendedLimit info, uint length, IntPtr returned);
    [DllImport("psapi.dll", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, out Counters info, uint size);
    public static object Sample(IntPtr process) {
        Counters c;
        bool ok = GetProcessMemoryInfo(process, out c, (uint)Marshal.SizeOf(typeof(Counters)));
        int error = ok ? 0 : Marshal.GetLastWin32Error();
        return new { Ok=ok, Error=error, Peak=ok ? (ulong?)c.PeakWorkingSetSize.ToUInt64() : null,
            Current=ok ? (ulong?)c.WorkingSetSize.ToUInt64() : null };
    }
    public static object JobSample(IntPtr job) {
        ExtendedLimit c;
        bool ok = QueryInformationJobObject(job, 9, out c, (uint)Marshal.SizeOf(typeof(ExtendedLimit)), IntPtr.Zero);
        int error = ok ? 0 : Marshal.GetLastWin32Error();
        return new { Ok=ok, Error=error, PeakProcessCommit=ok ? (ulong?)c.PeakProcessMemoryUsed.ToUInt64() : null,
            PeakJobCommit=ok ? (ulong?)c.PeakJobMemoryUsed.ToUInt64() : null };
    }
}
'@
$child = @'
param([string]$Dir,[int]$MiB)
$ErrorActionPreference='Stop'
function Wait-Marker($Name) {
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while (!(Test-Path (Join-Path $Dir $Name))) {
        if ($timer.Elapsed.TotalSeconds -gt 30) { throw "marker timeout: $Name" }
        Start-Sleep -Milliseconds 20
    }
}
Wait-Marker 'go'
$bytes = New-Object byte[] ($MiB * 1MB)
for ($i=0; $i -lt $bytes.Length; $i+=4096) { $bytes[$i]=1 }
[IO.File]::WriteAllText((Join-Path $Dir 'allocated'),'ok')
Wait-Marker 'exit'
[GC]::KeepAlive($bytes)
'@
$out = Join-Path $PWD 'p1-evidence'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$trials = @()
foreach ($mib in @(16,64,96,16,64,96)) {
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('mpc-p1-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $dir | Out-Null
    $p=$null; $job=[IntPtr]::Zero
    $record=[ordered]@{ AllocationMiB=$mib; JobAssigned=$false; ExitCode=$null; Live=@(); PostExit=$null; JobPostExit=$null; Outcome='INCONCLUSIVE'; Error=$null }
    try {
        $file=Join-Path $dir 'child.ps1'
        Set-Content -LiteralPath $file -Value $child -Encoding UTF8
        $psi=New-Object Diagnostics.ProcessStartInfo
        $psi.FileName=(Get-Process -Id $PID).Path
        $psi.Arguments="-NoProfile -NonInteractive -File `"$file`" -Dir `"$dir`" -MiB $mib"
        $psi.UseShellExecute=$false
        $p=[Diagnostics.Process]::Start($psi)
        $handle=$p.Handle
        $job=[P1Native]::CreateJobObject([IntPtr]::Zero,$null)
        if ($job -eq [IntPtr]::Zero) { throw 'CreateJobObject failed' }
        if (![P1Native]::AssignProcessToJobObject($job,$handle)) {
            throw ('AssignProcessToJobObject failed: ' + [Runtime.InteropServices.Marshal]::GetLastWin32Error())
        }
        $record.JobAssigned=$true
        [IO.File]::WriteAllText((Join-Path $dir 'go'),'ok')
        $timer=[Diagnostics.Stopwatch]::StartNew()
        while (!(Test-Path (Join-Path $dir 'allocated'))) {
            if ($p.HasExited -or $timer.Elapsed.TotalSeconds -gt 30) { throw 'child failed to allocate' }
            Start-Sleep -Milliseconds 20
        }
        for ($i=0;$i -lt 5;$i++) {
            $record.Live += [P1Native]::Sample($handle)
            Start-Sleep -Milliseconds 40
        }
        [IO.File]::WriteAllText((Join-Path $dir 'exit'),'ok')
        if (!$p.WaitForExit(30000)) { throw 'child exit timeout' }
        $record.ExitCode=$p.ExitCode
        $record.PostExit=[P1Native]::Sample($handle)
        $record.JobPostExit=[P1Native]::JobSample($job)
        $liveMax=($record.Live | ForEach-Object { $_.Peak } | Measure-Object -Maximum).Maximum
        if ($record.ExitCode -ne 0 -or @($record.Live | Where-Object { !$_.Ok -or $_.Peak -le 0 }).Count -ne 0 -or !$record.JobPostExit.Ok -or $record.JobPostExit.PeakProcessCommit -le 0) {
            $record.Outcome='INCONCLUSIVE'
        } elseif (!$record.PostExit.Ok -or $record.PostExit.Peak -lt $liveMax) {
            $record.Outcome='RESIDENT_NOT_OBSERVABLE'
        } else {
            $record.Outcome='OBSERVED'
        }
    } catch { $record.Error=$_.Exception.Message }
    finally {
        if ($null -ne $p) {
            if (!$p.HasExited) { $p.Kill(); if (!$p.WaitForExit(5000)) { throw 'child cleanup unconfirmed' } }
            $p.Dispose()
        }
        if ($job -ne [IntPtr]::Zero) { [void][P1Native]::CloseHandle($job) }
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
    $trials += [pscustomobject]$record
}
$overall=if (@($trials | Where-Object Outcome -eq 'OBSERVED').Count -eq 6) {'OBSERVED_IN_THIS_ENVIRONMENT'} elseif (@($trials | Where-Object Outcome -eq 'RESIDENT_NOT_OBSERVABLE').Count -gt 0) {'RESIDENT_NOT_OBSERVABLE_IN_AT_LEAST_ONE_TRIAL'} else {'INCONCLUSIVE'}
$result=[ordered]@{ Experiment='P1'; Sha=$env:GITHUB_SHA; OS=[Environment]::OSVersion.VersionString; PowerShell=$PSVersionTable.PSVersion.ToString(); Runtime=[Environment]::Version.ToString(); Runner=$env:RUNNER_OS; Architecture=$env:RUNNER_ARCH; JobLimit='none'; Scope='synthetic child; job assignment before test allocation, not before CLR initialization'; Outcome=$overall; Trials=$trials }
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'P1.json') -Encoding UTF8
Write-Host "P1 OUTCOME: $overall"
$result | ConvertTo-Json -Depth 10 | Write-Host
# CI success means experiment completed with recorded evidence, not metric acceptance.
if (@($trials | Where-Object Outcome -eq 'INCONCLUSIVE').Count -gt 0) { throw 'P1 has inconclusive trials; inspect artifact' }
