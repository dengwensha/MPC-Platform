[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$lock = Get-Content -LiteralPath packages.lock.json -Raw | ConvertFrom-Json
$assets = Get-Content -LiteralPath obj/project.assets.json -Raw | ConvertFrom-Json
# This probe restores one framework and no runtime identifier. NuGet can use
# different target labels in its lock and assets files. Bind only when the
# entire resolved package identity/version set matches, never by a guessed label.
$lockTargets = @($lock.dependencies.PSObject.Properties)
$assetTargets = @($assets.targets.PSObject.Properties)
if ($lockTargets.Count -ne 1 -or $assetTargets.Count -ne 1) {
    throw "Expected one lock target and one assets target; lock=$($lockTargets.Name -join ', '); assets=$($assetTargets.Name -join ', ')"
}
$assetsTarget = $assetTargets[0]
$lockProjects = @(
    $lockTargets[0].Value.PSObject.Properties | Where-Object { $_.Value.type -eq 'Project' }
)
$assetProjects = @(
    $assetsTarget.Value.PSObject.Properties | Where-Object { $_.Value.type -eq 'project' }
)
if ($lockProjects.Count -ne 1 -or $lockProjects[0].Name -ne 'MPC.Mesh.Contract' -or
    $assetProjects.Count -ne 1 -or $assetProjects[0].Name -ne 'MPC.Mesh.Contract/1.0.0') {
    throw "Unexpected project references in the renderer graph."
}
$lockedKeys = @(
    foreach ($package in $lockTargets[0].Value.PSObject.Properties) {
        if ($package.Value.type -ne 'Project') { "$($package.Name)/$($package.Value.resolved)" }
    }
)
$restoredKeys = @(
    $assetsTarget.Value.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' } | ForEach-Object { $_.Name }
)
if ($restoredKeys.Count + $assetProjects.Count -ne @($assetsTarget.Value.PSObject.Properties).Count) {
    throw "Unexpected asset graph entry type."
}
Write-Host "Verified one internal project reference: $($assetProjects[0].Name)."

$graphDifference = @(Compare-Object -ReferenceObject $lockedKeys -DifferenceObject $restoredKeys)
if ($graphDifference.Count -ne 0) {
    throw "Restored target package graph differs from lock: $($graphDifference | ConvertTo-Json -Compress)"
}
Write-Host "Matched lock target '$($lockTargets[0].Name)' to assets target '$($assetsTarget.Name)' by all $($lockedKeys.Count) package identities and versions."

$rows = @(
    foreach ($target in $lock.dependencies.PSObject.Properties) {
        foreach ($package in $target.Value.PSObject.Properties) {
            if ($package.Value.type -eq 'Project') { continue }
            $id = $package.Name
            $version = $package.Value.resolved
            $library = $assets.libraries.PSObject.Properties["$id/$version"]
            if ($null -eq $library -or $library.Value.type -ne 'package') {
                throw "Missing restored package in project.assets.json: $id/$version"
            }
            $nuspec = $null
            $packageRoot = $null
            foreach ($folder in $assets.packageFolders.PSObject.Properties.Name) {
                $candidate = Join-Path $folder $library.Value.path
                $file = Join-Path $candidate ($id.ToLowerInvariant() + '.nuspec')
                if (Test-Path -LiteralPath $file -PathType Leaf) {
                    $nuspec = $file
                    $packageRoot = $candidate
                    break
                }
            }
            if ($null -eq $nuspec) {
                throw "Missing nuspec: $id/$version"
            }
            [xml]$xml = Get-Content -LiteralPath $nuspec -Raw
            $metadata = $xml.SelectSingleNode("/*[local-name()='package']/*[local-name()='metadata']")
            if ($null -eq $metadata) {
                throw "Missing nuspec metadata: $id/$version"
            }
            $license = $metadata.SelectSingleNode("*[local-name()='license']")
            $legacyUrl = $metadata.SelectSingleNode("*[local-name()='licenseUrl']")
            $licenseType = if ($null -ne $license) { $license.GetAttribute('type') } else { $null }
            $licenseValue = if ($null -ne $license) { $license.InnerText } else { $null }
            $licenseFilePresent = if ($licenseType -eq 'file') {
                Test-Path -LiteralPath (Join-Path $packageRoot $licenseValue) -PathType Leaf
            } else { $null }
            # Preserve exact package notice evidence, not an inferred license.
            $noticeFiles = @(
                foreach ($relative in $library.Value.files) {
                    $name = [System.IO.Path]::GetFileName($relative)
                    if ($relative -ne $licenseValue -and $name -notmatch '^(license|licence|copying|copyright|notice|third[-_. ]?party[-_. ]?notices?)([._-].*)?$') {
                        continue
                    }
                    $root = [System.IO.Path]::GetFullPath($packageRoot).TrimEnd([char[]]@('\', '/')) + [System.IO.Path]::DirectorySeparatorChar
                    $path = [System.IO.Path]::GetFullPath((Join-Path $root $relative))
                    if (-not $path.StartsWith($root, [System.StringComparison]::OrdinalIgnoreCase)) {
                        throw "Notice path escapes restored package: $id/$version"
                    }
                    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
                        throw "Listed notice file missing: $id/$version/$relative"
                    }
                    $fileInfo = Get-Item -LiteralPath $path
                    [ordered]@{
                        path = $relative
                        sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
                        bytes = $fileInfo.Length
                        text = if ($fileInfo.Length -le 262144) { Get-Content -LiteralPath $path -Raw } else { $null }
                    }
                }
            )
            if ($licenseType -eq 'file' -and (-not $licenseFilePresent -or
                @($noticeFiles | Where-Object { $_.path -eq $licenseValue }).Count -ne 1)) {
                throw "Declared license file lacks inventory evidence: $id/$version"
            }
            $assetPackage = $assetsTarget.Value.PSObject.Properties["$id/$version"]
            if ($null -eq $assetPackage) {
                throw "Missing resolved target package: $id/$version"
            }
            $assetGroups = [ordered]@{}
            foreach ($kind in @('compile', 'runtime', 'native', 'runtimeTargets', 'build', 'buildTransitive')) {
                $group = $assetPackage.Value.PSObject.Properties[$kind]
                $assetGroups[$kind] = @(
                    if ($null -ne $group) {
                        foreach ($asset in $group.Value.PSObject.Properties) {
                            if ($asset.Name -notmatch '(^|/)_\._$') { $asset.Name }
                        }
                    }
                )
            }
            [ordered]@{
                target = $target.Name
                assetsTarget = $assetsTarget.Name
                package = $id
                version = $version
                dependencyType = $package.Value.type
                licenseType = $licenseType
                license = $licenseValue
                licenseFilePresent = $licenseFilePresent
                noticeFiles = $noticeFiles
                selectedAssets = $assetGroups
                legacyLicenseUrl = if ($null -ne $legacyUrl) { $legacyUrl.InnerText } else { $null }
            }
        }
    }
)

$rows | ConvertTo-Json -Depth 9 -AsArray | Set-Content -LiteralPath $OutputPath -Encoding utf8
Write-Host "Recorded $($rows.Count) package license metadata/notice/asset rows; legal and product approval remain open."
