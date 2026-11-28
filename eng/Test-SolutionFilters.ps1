<#
.SYNOPSIS
  Checks that every package has a solution filter (<package>/<Name>.slnf) and that the filter
  lists exactly the projects its solution holds for that package.

.DESCRIPTION
  A package is a directory under packages/ with a src folder: packages/<Family>/<Name> for the
  library packages, packages/<Name> for a package that keeps its own solution. A filter goes
  stale when a project is added to the root solution but not to the filter (or the other way
  round). This script fails in both cases, and also when a listed project or the solution file
  does not exist. CI additionally builds every filter.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$errors = [Collections.Generic.List[string]]::new()

function ConvertTo-Slash([string] $Path) { return $Path.Replace('\', '/') }

function Get-SolutionProjects([string] $SolutionPath) {
    # Project paths relative to the solution file, with '/'.
    if ($SolutionPath.EndsWith('.slnx', [StringComparison]::OrdinalIgnoreCase)) {
        [xml] $xml = Get-Content -Raw -LiteralPath $SolutionPath
        return @($xml.SelectNodes('//Project') | ForEach-Object { ConvertTo-Slash $_.GetAttribute('Path') })
    }
    $text = Get-Content -Raw -LiteralPath $SolutionPath
    return @([regex]::Matches($text, '= "[^"]+", "([^"]+\.csproj)"') | ForEach-Object { ConvertTo-Slash $_.Groups[1].Value })
}

$packagesRoot = Join-Path $repoRoot 'packages'
$packages = @(Get-ChildItem -LiteralPath $packagesRoot -Directory -Recurse -Depth 1 |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'src') -PathType Container } |
    Sort-Object FullName)
if ($packages.Count -eq 0) { throw 'No packages were found under packages/.' }

foreach ($package in $packages) {
    $relative = ConvertTo-Slash ([IO.Path]::GetRelativePath($repoRoot, $package.FullName))
    $name = $package.Name
    $filterPath = Join-Path $package.FullName "$name.slnf"
    if (-not (Test-Path -LiteralPath $filterPath -PathType Leaf)) {
        $errors.Add("$relative has no $name.slnf solution filter."); continue
    }

    $filter = (Get-Content -Raw -LiteralPath $filterPath | ConvertFrom-Json).solution
    $solutionPath = [IO.Path]::GetFullPath((Join-Path $package.FullName (ConvertTo-Slash $filter.path)))
    if (-not (Test-Path -LiteralPath $solutionPath -PathType Leaf)) {
        $errors.Add("$relative/$name.slnf points at a missing solution '$($filter.path)'."); continue
    }
    $solutionDirectory = Split-Path -Parent $solutionPath

    $listed = @($filter.projects | ForEach-Object { ConvertTo-Slash $_ } | Sort-Object)
    foreach ($project in $listed) {
        if (-not (Test-Path -LiteralPath (Join-Path $solutionDirectory $project) -PathType Leaf)) {
            $errors.Add("$relative/$name.slnf lists a missing project '$project'.")
        }
    }

    $inSolution = @(Get-SolutionProjects $solutionPath)
    if ($solutionPath -like '*.slnx') {
        $expected = @($inSolution | Where-Object { $_.StartsWith("$relative/", [StringComparison]::Ordinal) } | Sort-Object)
    }
    else {
        $expected = @($inSolution | Sort-Object)
    }

    foreach ($project in $expected | Where-Object { $listed -cnotcontains $_ }) {
        $errors.Add("$relative/$name.slnf is missing '$project', which its solution contains.")
    }
    foreach ($project in $listed | Where-Object { $expected -cnotcontains $_ }) {
        $errors.Add("$relative/$name.slnf lists '$project', which its solution does not contain for this package.")
    }
    if ($expected.Count -eq 0) { $errors.Add("${relative}: its solution contains no projects for this package.") }
}

# Every project of the root solution must sit inside a package that has a filter.
$root = Join-Path $repoRoot 'Atya.slnx'
$packageRelatives = @($packages | ForEach-Object { ConvertTo-Slash ([IO.Path]::GetRelativePath($repoRoot, $_.FullName)) })
foreach ($project in Get-SolutionProjects $root) {
    $owner = @($packageRelatives | Where-Object { $project.StartsWith("$_/", [StringComparison]::Ordinal) })
    if ($owner.Count -ne 1) { $errors.Add("Atya.slnx contains '$project', which is not inside exactly one package with a solution filter.") }
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Host "::error::$_" }
    throw "$($errors.Count) solution filter problem(s)."
}
Write-Host "All $($packages.Count) solution filters match their solutions."
