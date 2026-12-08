<#
.SYNOPSIS
  Release provenance for every Atya.* package the reference applications restore (ATYA-075).

.DESCRIPTION
  For each Atya.* package version found in the restore assets (obj/project.assets.json) of the reference projects:
    1. the .nupkg is in the global packages folder and `dotnet nuget verify --all` accepts its signatures
       (the nuget.org repository signature);
    2. the .nuspec <repository> element names a git URL and a commit;
    3. that commit is the target of the release tag: '<PackageId>/v<version>' when the repository is
       AtyaLibraries/Atya (ADR-14), or 'v<version>' in the per-package repository that released it before ADR-14
       (archived repositories stay readable).
  The publisher's build-attestation check is recorded as 'not verified' with the reason (see the design, Q3): nuget.org's
  repository signature changes the .nupkg bytes, so the attested subject is the sealed release bundle, not the download.

  Run after `dotnet restore`. Writes provenance.json to -ReportDirectory when given. Exits 1 when any check fails.
#>
[CmdletBinding()]
param(
    [string] $ReportDirectory,
    [string] $PackagesFolder = $(if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget' 'packages' })
)

$ErrorActionPreference = 'Stop'
$referenceRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$rows = [Collections.Generic.List[object]]::new()

function Add-Row([string] $Package, [string] $Version, [string] $Check, [string] $Status, [string] $Detail) {
    $rows.Add([pscustomobject]@{ Package = $Package; Version = $Version; Check = $Check; Status = $Status; Detail = $Detail })
    Write-Host "[$($Status.PadRight(12))] $Package $Version $Check $Detail"
}

$restored = @{}
foreach ($assets in Get-ChildItem -Path $referenceRoot -Filter 'project.assets.json' -Recurse -File | Where-Object { $_.FullName.Replace([char]92, '/') -match '/obj/' }) {
    $json = Get-Content -Raw -LiteralPath $assets.FullName | ConvertFrom-Json
    foreach ($library in $json.libraries.PSObject.Properties) {
        if ($library.Name -like 'Atya.*' -and $library.Value.type -eq 'package') {
            $id, $version = $library.Name.Split('/')
            $restored["$id/$version"] = @{ Id = $id; Version = $version }
        }
    }
}
if ($restored.Count -eq 0) { throw 'No Atya.* package found in the restore assets. Run dotnet restore first.' }

foreach ($entry in $restored.Values | Sort-Object { $_.Id }, { $_.Version }) {
    $id = $entry.Id
    $version = $entry.Version
    $nupkg = Join-Path $PackagesFolder $id.ToLowerInvariant() $version "$($id.ToLowerInvariant()).$version.nupkg"
    if (-not (Test-Path -LiteralPath $nupkg)) {
        Add-Row $id $version 'package-file' 'fail' "not found at $nupkg"
        continue
    }

    $verify = & dotnet nuget verify --all $nupkg 2>&1
    $verifyOk = $LASTEXITCODE -eq 0
    Add-Row $id $version 'nuget-signature' $(if ($verifyOk) { 'pass' } else { 'fail' }) $(if ($verifyOk) { 'dotnet nuget verify --all' } else { ($verify | Select-Object -Last 3) -join ' ' })

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($nupkg)
    try {
        $entryNuspec = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' -and $_.FullName -notlike '*/*' } | Select-Object -First 1
        $reader = [IO.StreamReader]::new($entryNuspec.Open())
        try { [xml] $nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $zip.Dispose() }

    $repository = $nuspec.package.metadata.repository
    $url = $repository.url
    $commit = $repository.commit
    if (-not $url -or -not $commit) {
        Add-Row $id $version 'repository-metadata' 'fail' 'the nuspec has no <repository url commit>'
        continue
    }
    Add-Row $id $version 'repository-metadata' 'pass' "$url @ $($commit.Substring(0, 12))"

    $repoName = ($url.TrimEnd('/') -replace '\.git$', '').Split('/')[-1]
    $tag = if ($repoName -eq 'Atya') { "$id/v$version" } else { "v$version" }
    $remote = if ($url.EndsWith('.git')) { $url } else { "$url.git" }
    $refs = & git ls-remote --tags $remote "refs/tags/$tag" "refs/tags/$tag^{}" 2>&1
    if ($LASTEXITCODE -ne 0 -or -not $refs) {
        Add-Row $id $version 'release-tag' 'fail' "tag $tag not found in $remote"
        continue
    }
    $peeled = $refs | Where-Object { $_ -match "\^\{\}$" } | ForEach-Object { ($_ -split '\s+')[0] } | Select-Object -First 1
    $target = if ($peeled) { $peeled } else { ($refs | Select-Object -First 1 -ErrorAction Stop) -split '\s+' | Select-Object -First 1 }
    Add-Row $id $version 'release-tag' $(if ($target -eq $commit) { 'pass' } else { 'fail' }) "$tag -> $($target.Substring(0, 12)); nuspec commit $($commit.Substring(0, 12))"
    Add-Row $id $version 'publisher-attestation' 'not verified' 'recorded as the design question Q3: the attested subject is the sealed bundle, not the signed download'
}

$failed = @($rows | Where-Object Status -eq 'fail')
if ($ReportDirectory) {
    New-Item -ItemType Directory -Force -Path $ReportDirectory | Out-Null
    $rows | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $ReportDirectory 'provenance.json') -Encoding utf8
}

Write-Host "$($restored.Count) packages, $($rows.Count) rows, $($failed.Count) failed."
if ($failed.Count -gt 0) { exit 1 }
