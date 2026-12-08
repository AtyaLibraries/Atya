<#
.SYNOPSIS
  Builds the reference-gate report (Markdown and JSON) from the evidence run's outputs.

.DESCRIPTION
  Inputs, all produced by the evidence workflow:
    composition.json   eng/Test-ReferenceComposition.ps1 (fast, currency, coverage checks)
    provenance.json    eng/Test-ReferenceProvenance.ps1 (one row per restored Atya.* package)
    *.trx              the scenario results (A1-A9, W1-W5) from dotnet test --logger trx
  Writes reference-gate-report.md and reference-gate-report.json to -ReportDirectory. Exits 1 when any row failed, so a
  green report is evidence that the gate passed.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ReportDirectory,
    [Parameter(Mandatory)] [string] $TrxDirectory
)

$ErrorActionPreference = 'Stop'
$composition = @(Get-Content -Raw -LiteralPath (Join-Path $ReportDirectory 'composition.json') | ConvertFrom-Json)
$provenance = @(Get-Content -Raw -LiteralPath (Join-Path $ReportDirectory 'provenance.json') | ConvertFrom-Json)

$scenarios = [Collections.Generic.List[object]]::new()
foreach ($trx in Get-ChildItem -Path $TrxDirectory -Filter '*.trx' -Recurse -File) {
    [xml] $xml = Get-Content -Raw -LiteralPath $trx.FullName
    $ns = [Xml.XmlNamespaceManager]::new($xml.NameTable)
    $ns.AddNamespace('t', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')
    foreach ($result in $xml.SelectNodes('//t:UnitTestResult', $ns)) {
        $name = $result.GetAttribute('testName').Split('.')[-1]
        $scenarios.Add([pscustomobject]@{
            Id = $name.Split('_')[0]
            Test = $name
            Status = $(if ($result.GetAttribute('outcome') -eq 'Passed') { 'pass' } else { 'fail' })
            Duration = $result.GetAttribute('duration')
        })
    }
}

$expected = @('A1', 'A2', 'A3', 'A4', 'A5', 'A6', 'A7', 'A8', 'A9', 'W1', 'W2', 'W3', 'W4', 'W5')
$missing = @($expected | Where-Object { $_ -notin $scenarios.Id })

$failedScenarios = @($scenarios | Where-Object Status -eq 'fail')
$failedComposition = @($composition | Where-Object Status -eq 'fail')
$failedProvenance = @($provenance | Where-Object Status -eq 'fail')
$passed = ($failedScenarios.Count + $failedComposition.Count + $failedProvenance.Count + $missing.Count) -eq 0

$commit = if ($env:GITHUB_SHA) { $env:GITHUB_SHA } else { (& git rev-parse HEAD) }
$run = if ($env:GITHUB_RUN_ID) { "$($env:GITHUB_SERVER_URL)/$($env:GITHUB_REPOSITORY)/actions/runs/$($env:GITHUB_RUN_ID)" } else { 'local' }
$report = [ordered]@{
    result = $(if ($passed) { 'pass' } else { 'fail' })
    commit = $commit
    run = $run
    generatedAt = [DateTime]::UtcNow.ToString('o')
    scenarios = $scenarios
    missingScenarios = $missing
    composition = $composition
    provenance = $provenance
}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $ReportDirectory 'reference-gate-report.json') -Encoding utf8

$md = [Collections.Generic.List[string]]::new()
$md.Add("# Reference gate report: $(if ($passed) { 'PASS' } else { 'FAIL' })")
$md.Add('')
$md.Add("- Commit: ``$commit``")
$md.Add("- Run: $run")
$md.Add("- Generated: $($report.generatedAt)")
$md.Add('')
$md.Add('## Scenarios')
$md.Add('')
$md.Add('| Scenario | Test | Result |')
$md.Add('|---|---|---|')
foreach ($row in $scenarios | Sort-Object { $_.Id.Substring(0, 1) }, { [int] $_.Id.Substring(1) }, Test) { $md.Add("| $($row.Id) | ``$($row.Test)`` | $($row.Status) |") }
foreach ($id in $missing) { $md.Add("| $id | (not found) | fail |") }
$md.Add('')
foreach ($section in @(
        @{ Title = 'Currency (every pin is the latest stable on nuget.org)'; Rows = @($composition | Where-Object Check -eq 'current') },
        @{ Title = 'Package coverage (every packable library is composed or excluded with a reason)'; Rows = @($composition | Where-Object Check -in 'package-coverage', 'exclusions-are-real-packages') },
        @{ Title = 'Composition guards'; Rows = @($composition | Where-Object Check -notin 'current', 'package-coverage', 'exclusions-are-real-packages', 'composed') })) {
    $md.Add("## $($section.Title)")
    $md.Add('')
    $md.Add('| Check | Subject | Result | Detail |')
    $md.Add('|---|---|---|---|')
    foreach ($row in $section.Rows) { $md.Add("| $($row.Check) | $($row.Subject) | $($row.Status) | $($row.Detail) |") }
    $md.Add('')
}
$md.Add('## Provenance (per restored Atya.* package)')
$md.Add('')
$md.Add('| Package | Version | Check | Result | Detail |')
$md.Add('|---|---|---|---|---|')
foreach ($row in $provenance) { $md.Add("| $($row.Package) | $($row.Version) | $($row.Check) | $($row.Status) | $($row.Detail) |") }
$md | Set-Content -LiteralPath (Join-Path $ReportDirectory 'reference-gate-report.md') -Encoding utf8

Write-Host "Report: $(if ($passed) { 'PASS' } else { 'FAIL' }) ($($scenarios.Count) scenario results, $($composition.Count) composition checks, $($provenance.Count) provenance rows)."
if (-not $passed) { exit 1 }
