<#
.SYNOPSIS
  Rewrites eng/dependency-matrix.json from the platform ecosystem manifest.

.DESCRIPTION
  The Constitution dependency matrix lives in AtyaLibraries/platform (ecosystem/ecosystem.json), a private
  repository that monorepo CI cannot read. eng/dependency-matrix.json is a checked-in mirror of the Atya
  repository's rows, and eng/Test-DependencyMatrix.ps1 holds the csproj files to it. Run this script after every
  platform change to the matrix and commit the result in the same pull request that changes the csproj files.

  With no -ManifestPath the manifest is fetched with `gh api` (needs read access to the platform repository).

.EXAMPLE
  ./eng/Update-DependencyMatrix.ps1
  ./eng/Update-DependencyMatrix.ps1 -ManifestPath ../platform/ecosystem/ecosystem.json -Commit c20480c
#>
[CmdletBinding()]
param(
    [string] $ManifestPath,
    [string] $Commit,
    [string] $OutputPath = (Join-Path $PSScriptRoot 'dependency-matrix.json')
)

$ErrorActionPreference = 'Stop'

if ($ManifestPath) {
    $manifestText = Get-Content -Raw -LiteralPath $ManifestPath
} else {
    $manifestText = (& gh api -H 'Accept: application/vnd.github.raw' 'repos/AtyaLibraries/platform/contents/ecosystem/ecosystem.json') -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Could not read platform ecosystem.json with gh api.' }
    if (-not $Commit) { $Commit = (& gh api 'repos/AtyaLibraries/platform/commits/main' --jq .sha).Trim() }
}
$manifest = $manifestText | ConvertFrom-Json

$repository = @($manifest.repositories | Where-Object { $_.slug -eq 'Atya' })
if ($repository.Count -ne 1) { throw "Expected exactly one 'Atya' repository in the manifest, found $($repository.Count)." }

# Packages that exist only as build probes are not packed and have no project to check.
$packages = @($repository[0].packages | Where-Object { $_.publish } | Sort-Object id | ForEach-Object {
    [ordered]@{
        id = $_.id
        allowedDependencies = @($_.allowedDependencies | Sort-Object)
    }
})

$mirror = [ordered]@{
    note = 'Mirror of the Atya rows of platform ecosystem/ecosystem.json (the Constitution dependency matrix). Do not edit by hand: run eng/Update-DependencyMatrix.ps1 after a platform change.'
    source = [ordered]@{
        repository = 'AtyaLibraries/platform'
        path = 'ecosystem/ecosystem.json'
        policyVersion = $manifest.policyVersion
        commit = $Commit
    }
    alwaysAllowed = @('Atya.Foundation.Abstractions', 'Atya.Foundation.Guards', 'Atya.Foundation.Results')
    packages = $packages
}
$json = $mirror | ConvertTo-Json -Depth 10
[IO.File]::WriteAllText($OutputPath, $json + "`n", [Text.UTF8Encoding]::new($false))
Write-Host "Wrote $($packages.Count) packages to $OutputPath (policy $($manifest.policyVersion))."
