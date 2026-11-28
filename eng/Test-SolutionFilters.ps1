<#
.SYNOPSIS
  Checks that every package has a solution filter (packages/<Name>/<Name>.slnf) and that the
  filter lists exactly the projects its solution holds for that package.

.DESCRIPTION
  A filter goes stale when a project is added to the root solution but not to the filter (or the
  other way round). This script fails in both cases, and also when a listed project or the
  solution file does not exist. CI additionally builds every filter.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$errors = [Collections.Generic.List[string]]::new()

function ConvertTo-Slash([string] $Path) { return $Path.Replace('\', '/') }

function Get-SolutionProjects([string] $SolutionPath) {
    # Returns repository-independent project paths, relative to the solution file, with '/'.
    if ($SolutionPath.EndsWith('.slnx', [StringComparison]::OrdinalIgnoreCase)) {
        [xml] $xml = Get-Content -Raw -LiteralPath $SolutionPath
        return @($xml.SelectNodes('//Project') | ForEach-Object { ConvertTo-Slash $_.GetAttribute('Path') })
    }
    $text = Get-Content -Raw -LiteralPath $SolutionPath
    return @([regex]::Matches($text, '= "[^"]+", "([^"]+\.csproj)"') | ForEach-Object { ConvertTo-Slash $_.Groups[1].Value })
}

$packages = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'packages') -Directory | Sort-Object Name)
foreach ($package in $packages) {
    $name = $package.Name
    $filterPath = Join-Path $package.FullName "$name.slnf"
    if (-not (Test-Path -LiteralPath $filterPath -PathType Leaf)) {
        $errors.Add("packages/$name has no $name.slnf solution filter."); continue
    }

    $filter = (Get-Content -Raw -LiteralPath $filterPath | ConvertFrom-Json).solution
    $solutionPath = [IO.Path]::GetFullPath((Join-Path $package.FullName (ConvertTo-Slash $filter.path)))
    if (-not (Test-Path -LiteralPath $solutionPath -PathType Leaf)) {
        $errors.Add("packages/$name/$name.slnf points at a missing solution '$($filter.path)'."); continue
    }
    $solutionDirectory = Split-Path -Parent $solutionPath

    $listed = @($filter.projects | ForEach-Object { ConvertTo-Slash $_ } | Sort-Object)
    foreach ($project in $listed) {
        if (-not (Test-Path -LiteralPath (Join-Path $solutionDirectory $project) -PathType Leaf)) {
            $errors.Add("packages/$name/$name.slnf lists a missing project '$project'.")
        }
    }

    $inSolution = @(Get-SolutionProjects $solutionPath)
    if ($solutionPath -like '*.slnx') {
        $expected = @($inSolution | Where-Object { $_.StartsWith("packages/$name/", [StringComparison]::Ordinal) } | Sort-Object)
    }
    else {
        $expected = @($inSolution | Sort-Object)
    }

    foreach ($project in $expected | Where-Object { $listed -cnotcontains $_ }) {
        $errors.Add("packages/$name/$name.slnf is missing '$project', which its solution contains.")
    }
    foreach ($project in $listed | Where-Object { $expected -cnotcontains $_ }) {
        $errors.Add("packages/$name/$name.slnf lists '$project', which its solution does not contain for this package.")
    }
    if ($expected.Count -eq 0) { $errors.Add("packages/${name}: its solution contains no projects for this package.") }
}

# Every project of the root solution must belong to a package that has a filter.
$root = Join-Path $repoRoot 'Atya.slnx'
foreach ($project in Get-SolutionProjects $root) {
    $segments = $project -split '/'
    if ($segments.Count -lt 3 -or $segments[0] -cne 'packages') { $errors.Add("Atya.slnx contains '$project' outside packages/<Name>/."); continue }
    if (-not (Test-Path -LiteralPath (Join-Path $repoRoot "packages/$($segments[1])/$($segments[1]).slnf") -PathType Leaf)) {
        $errors.Add("Atya.slnx contains '$project' but packages/$($segments[1]) has no solution filter.")
    }
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Host "::error::$_" }
    throw "$($errors.Count) solution filter problem(s)."
}
Write-Host "All $($packages.Count) solution filters match their solutions."
