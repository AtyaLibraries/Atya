<#
.SYNOPSIS
  Composition checks for the reference applications (ATYA-075).

.DESCRIPTION
  -Fast (blocking, every pull request): no prerelease Atya.* package in the graph, every project not packable, every
  composed package listed in the README coverage table, every Atya.* reference pinned in Directory.Packages.props, and
  (with -PackArtifactDirectory) no Atya.Reference.* package in the pack artifact.

  Without -Fast (evidence run): the fast checks plus currency (every pinned Atya.* version is the latest stable on
  nuget.org) and coverage (every packable library in this repository is composed or listed, with a reason, in the README
  exclusion table). Network-bound checks stay out of the blocking leg so that a release never turns main red.

  Writes composition.json to -ReportDirectory when given. Exits 1 when any check fails.
#>
[CmdletBinding()]
param(
    [switch] $Fast,
    [string] $PackArtifactDirectory,
    [string] $ReportDirectory,
    [switch] $PackArtifactOnly
)

$ErrorActionPreference = 'Stop'
$referenceRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$repoRoot = (Resolve-Path (Join-Path $referenceRoot '..')).Path
$checks = [Collections.Generic.List[object]]::new()

function Add-Check([string] $Check, [string] $Subject, [bool] $Passed, [string] $Detail) {
    $checks.Add([pscustomobject]@{ Check = $Check; Subject = $Subject; Status = $(if ($Passed) { 'pass' } else { 'fail' }); Detail = $Detail })
    $mark = if ($Passed) { 'ok  ' } else { 'FAIL' }
    Write-Host "[$mark] $Check $Subject $Detail"
}

function Get-Section([string] $Markdown, [string] $Heading) {
    $pattern = '(?ms)^## ' + [regex]::Escape($Heading) + '[ \t]*\r?\n(.*?)(?=^## |\z)'
    $match = [regex]::Match($Markdown, $pattern)
    if (-not $match.Success) { throw "README.md has no '## $Heading' section." }
    return $match.Groups[1].Value
}

function Get-TableIds([string] $Section) {
    return @([regex]::Matches($Section, '(?m)^\|\s*`(Atya\.[A-Za-z0-9.]+)`\s*\|') | ForEach-Object { $_.Groups[1].Value })
}

function Complete-Checks {
    $failed = @($checks | Where-Object Status -eq 'fail')
    if ($ReportDirectory) {
        New-Item -ItemType Directory -Force -Path $ReportDirectory | Out-Null
        $checks | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $ReportDirectory 'composition.json') -Encoding utf8
    }

    Write-Host "$($checks.Count) checks, $($failed.Count) failed."
    if ($failed.Count -gt 0) { exit 1 }
    exit 0
}

if ($PackArtifactOnly) {
    # The candidate leg restores unlocked against unreleased versions, so only the pack-artifact guard applies there.
    if (-not $PackArtifactDirectory) { throw '-PackArtifactOnly needs -PackArtifactDirectory.' }
    $leaked = @(Get-ChildItem -Path $PackArtifactDirectory -Filter 'Atya.Reference.*' -File -ErrorAction SilentlyContinue)
    Add-Check 'not-in-pack-artifact' $PackArtifactDirectory ($leaked.Count -eq 0) ($leaked.Name -join ', ')
    Complete-Checks
}

$readme = Get-Content -Raw -LiteralPath (Join-Path $referenceRoot 'README.md')
$composedIds = Get-TableIds (Get-Section $readme 'Composed packages')
$excluded = @{}
foreach ($match in [regex]::Matches((Get-Section $readme 'Not composed'), '(?m)^\|\s*`(Atya\.[A-Za-z0-9.]+)`\s*\|\s*(.+?)\s*\|\s*$')) {
    $excluded[$match.Groups[1].Value] = $match.Groups[2].Value
}

[xml] $props = Get-Content -Raw -LiteralPath (Join-Path $referenceRoot 'Directory.Packages.props')
$pins = @{}
foreach ($node in $props.SelectNodes('//PackageVersion')) { $pins[$node.GetAttribute('Include')] = $node.GetAttribute('Version') }
$projects = @(Get-ChildItem -Path $referenceRoot -Filter '*.csproj' -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' })

# 1. No prerelease Atya.* version, pinned or resolved.
$prerelease = @($pins.GetEnumerator() | Where-Object { $_.Key -like 'Atya.*' -and $_.Value -match '-' })
Add-Check 'no-prerelease-pin' 'Directory.Packages.props' ($prerelease.Count -eq 0) ($prerelease | ForEach-Object { "$($_.Key) $($_.Value)" } | Join-String -Separator ', ')
foreach ($lock in Get-ChildItem -Path $referenceRoot -Filter 'packages.lock.json' -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' }) {
    $json = Get-Content -Raw -LiteralPath $lock.FullName | ConvertFrom-Json
    $bad = @()
    foreach ($framework in $json.dependencies.PSObject.Properties) {
        foreach ($dependency in $framework.Value.PSObject.Properties) {
            if ($dependency.Name -like 'Atya.*' -and $dependency.Value.resolved -match '-') { $bad += "$($dependency.Name) $($dependency.Value.resolved)" }
        }
    }
    Add-Check 'no-prerelease-resolved' (Split-Path $lock.DirectoryName -Leaf) ($bad.Count -eq 0) ($bad -join ', ')
}

# 2. Every project is explicitly not packable.
foreach ($project in $projects) {
    $text = Get-Content -Raw -LiteralPath $project.FullName
    Add-Check 'not-packable' $project.BaseName ($text -match '<IsPackable>\s*false\s*</IsPackable>') 'IsPackable must be explicitly false'
}

# 3. Every Atya.* reference is pinned, and the README coverage table lists exactly the referenced set.
$referenced = [Collections.Generic.SortedSet[string]]::new()
foreach ($project in $projects) {
    [xml] $xml = Get-Content -Raw -LiteralPath $project.FullName
    foreach ($node in $xml.SelectNodes('//PackageReference')) {
        $id = $node.GetAttribute('Include')
        if ($id -like 'Atya.*') { [void] $referenced.Add($id) }
    }
}
$unpinned = @($referenced | Where-Object { -not $pins.ContainsKey($_) })
Add-Check 'references-pinned' 'projects' ($unpinned.Count -eq 0) ($unpinned -join ', ')
$missingFromReadme = @($referenced | Where-Object { $composedIds -notcontains $_ })
$staleInReadme = @($composedIds | Where-Object { -not $referenced.Contains($_) })
Add-Check 'coverage-table-complete' 'README.md' ($missingFromReadme.Count -eq 0) ("not listed: " + ($missingFromReadme -join ', '))
Add-Check 'coverage-table-current' 'README.md' ($staleInReadme.Count -eq 0) ("listed but not referenced: " + ($staleInReadme -join ', '))
foreach ($id in $composedIds) { Add-Check 'composed' $id ($referenced.Contains($id)) "pinned $($pins[$id])" }

# 4. The pack artifact never contains a reference application.
if ($PackArtifactDirectory) {
    $leaked = @(Get-ChildItem -Path $PackArtifactDirectory -Filter 'Atya.Reference.*' -File -ErrorAction SilentlyContinue)
    Add-Check 'not-in-pack-artifact' $PackArtifactDirectory ($leaked.Count -eq 0) ($leaked.Name -join ', ')
}

if (-not $Fast) {
    # 5. Currency: every pinned Atya.* version is the latest stable on nuget.org.
    foreach ($entry in $pins.GetEnumerator() | Where-Object { $_.Key -like 'Atya.*' } | Sort-Object Key) {
        $url = "https://api.nuget.org/v3-flatcontainer/$($entry.Key.ToLowerInvariant())/index.json"
        $versions = (Invoke-RestMethod -Uri $url -TimeoutSec 60).versions | Where-Object { $_ -notmatch '-' }
        $latest = $versions | Sort-Object { [version] $_ } | Select-Object -Last 1
        Add-Check 'current' $entry.Key ($latest -eq $entry.Value) "pinned $($entry.Value), latest stable $latest"
    }

    # 6. Coverage: every packable library in this repository is composed or excluded with a reason.
    $packable = [Collections.Generic.SortedSet[string]]::new()
    foreach ($csproj in Get-ChildItem -Path (Join-Path $repoRoot 'packages') -Filter '*.csproj' -Recurse -File | Where-Object { $_.FullName -notmatch '[\\/](obj|bin|tests|samples|benchmarks)[\\/]' }) {
        [xml] $xml = Get-Content -Raw -LiteralPath $csproj.FullName
        $isPackable = $xml.SelectSingleNode('//IsPackable')
        $packageId = $xml.SelectSingleNode('//PackageId')
        $id = if ($packageId) { $packageId.InnerText } else { $csproj.BaseName }
        $packs = if ($isPackable) { $isPackable.InnerText -eq 'true' } else { $null -ne $packageId }
        if ($packs -and $id -like 'Atya.*') { [void] $packable.Add($id) }
    }
    foreach ($id in $packable) {
        $isComposed = $composedIds -contains $id
        $isExcluded = $excluded.ContainsKey($id)
        Add-Check 'package-coverage' $id ($isComposed -xor $isExcluded) $(if ($isComposed) { 'composed' } elseif ($isExcluded) { "excluded: $($excluded[$id])" } else { 'neither composed nor excluded' })
    }
    $unknown = @($excluded.Keys | Where-Object { -not $packable.Contains($_) })
    Add-Check 'exclusions-are-real-packages' 'README.md' ($unknown.Count -eq 0) ($unknown -join ', ')
}

Complete-Checks
