<#
.SYNOPSIS
  Runs every unit-test project under a directory and enforces the coverage gate per package.

.DESCRIPTION
  Each package keeps its own coverage gate (it used to be one CI job per repository). A test
  project is a '*.UnitTests.csproj'. Coverage is read from that project's own Cobertura report,
  so one package cannot hide behind another.

.EXAMPLE
  ./eng/Invoke-PackageTests.ps1 -EnforceCoverage
  ./eng/Invoke-PackageTests.ps1 -Root packages/Atya.Templates.NuGetPackage -EnforceCoverage -NoBuild
#>
[CmdletBinding()]
param(
    [string] $Root = 'packages',
    [string] $Configuration = 'Release',
    [string] $ResultsDirectory = 'artifacts/test-results',
    [double] $LineMinimum = 90,
    [double] $BranchMinimum = 80,
    [string[]] $ExcludePackage = @(),
    [switch] $EnforceCoverage,
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $repoRoot

$runSettings = Join-Path $ResultsDirectory 'coverage.runsettings'
New-Item -ItemType Directory -Path $ResultsDirectory -Force | Out-Null
@'
<?xml version="1.0" encoding="utf-8"?>
<RunSettings>
  <DataCollectionRunSettings>
    <DataCollectors>
      <DataCollector friendlyName="XPlat Code Coverage">
        <Configuration>
          <Format>cobertura</Format>
          <SkipAutoProps>true</SkipAutoProps>
          <ExcludeByAttribute>Obsolete,GeneratedCodeAttribute,CompilerGeneratedAttribute,ExcludeFromCodeCoverageAttribute</ExcludeByAttribute>
          <ExcludeByFile>**/*.g.cs,**/*.Designer.cs</ExcludeByFile>
        </Configuration>
      </DataCollector>
    </DataCollectors>
  </DataCollectionRunSettings>
</RunSettings>
'@ | Set-Content -Path $runSettings -Encoding UTF8

function Get-PackageKey([string] $RelativeProjectPath) {
    # packages/<Family>/<Name>/tests/... -> '<Family>/<Name>'; a flat package (a template) -> '<Name>'.
    $segments = $RelativeProjectPath -split '/'
    $tests = [Array]::IndexOf($segments, 'tests')
    return ($segments[1..($tests - 1)] -join '/')
}

$projects = @(Get-ChildItem -Path $Root -Recurse -Filter '*.UnitTests.csproj' -File |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj|\.template\.variants)[\\/]' } |
    Where-Object { $ExcludePackage -notcontains (Get-PackageKey ([IO.Path]::GetRelativePath($repoRoot, $_.FullName).Replace('\', '/'))) } |
    Sort-Object FullName)
if ($projects.Count -eq 0) { throw "No unit-test projects found under '$Root'." }

$invariant = [Globalization.CultureInfo]::InvariantCulture
$failures = @()
foreach ($project in $projects) {
    $relative = [IO.Path]::GetRelativePath($repoRoot, $project.FullName).Replace('\', '/')
    $package = Get-PackageKey $relative
    $name = [IO.Path]::GetFileNameWithoutExtension($project.Name)
    $out = Join-Path $ResultsDirectory "$package/$name"
    Write-Host "::group::test $relative"
    $arguments = @('test', $project.FullName, '--configuration', $Configuration, '--logger', 'trx;LogFileName=test-results.trx',
        '--settings', $runSettings, '--collect', 'XPlat Code Coverage', '--results-directory', $out, '--verbosity', 'minimal')
    if ($NoBuild) { $arguments += '--no-build' }
    & dotnet @arguments
    $exit = $LASTEXITCODE
    Write-Host '::endgroup::'
    if ($exit -ne 0) { $failures += "${relative}: tests failed"; continue }

    if ($EnforceCoverage) {
        $report = @(Get-ChildItem -Path $out -Recurse -Filter coverage.cobertura.xml -File |
            Where-Object { $_.FullName -notmatch '[\\/]In[\\/]' })
        if ($report.Count -ne 1) { $failures += "${relative}: expected one Cobertura report, found $($report.Count)"; continue }
        [xml] $coverage = Get-Content -Raw -LiteralPath $report[0].FullName
        $element = $coverage.DocumentElement
        if ($null -eq $element -or $element.LocalName -ne 'coverage' -or [int] $element.GetAttribute('lines-valid') -eq 0) {
            $failures += "${relative}: coverage is not measurable"; continue
        }
        $line = [math]::Round([double]::Parse($element.GetAttribute('line-rate'), $invariant) * 100, 2)
        $branch = [math]::Round([double]::Parse($element.GetAttribute('branch-rate'), $invariant) * 100, 2)
        Write-Host "$package coverage: line $line% (min $LineMinimum%), branch $branch% (min $BranchMinimum%)"
        if ($line -lt $LineMinimum) { $failures += "${relative}: line coverage $line% is below $LineMinimum%" }
        if ($branch -lt $BranchMinimum) { $failures += "${relative}: branch coverage $branch% is below $BranchMinimum%" }
    }
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "$($failures.Count) package test or coverage failure(s)."
}
Write-Host "All $($projects.Count) test projects passed."
