[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$lock = Get-Content -LiteralPath packages.lock.json -Raw | ConvertFrom-Json
$assets = Get-Content -LiteralPath obj/project.assets.json -Raw | ConvertFrom-Json
$rows = @(
    foreach ($target in $lock.dependencies.PSObject.Properties) {
        foreach ($package in $target.Value.PSObject.Properties) {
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
            [ordered]@{
                target = $target.Name
                package = $id
                version = $version
                dependencyType = $package.Value.type
                licenseType = $licenseType
                license = $licenseValue
                licenseFilePresent = $licenseFilePresent
                legacyLicenseUrl = if ($null -ne $legacyUrl) { $legacyUrl.InnerText } else { $null }
            }
        }
    }
)

$rows | ConvertTo-Json -Depth 5 -AsArray | Set-Content -LiteralPath $OutputPath -Encoding utf8
Write-Host "Recorded $($rows.Count) package license metadata rows; legal and product approval remain open."
