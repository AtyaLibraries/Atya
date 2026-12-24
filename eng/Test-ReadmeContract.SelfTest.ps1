<#
.SYNOPSIS
  Proves eng/Test-ReadmeContract.ps1 fails on a README gap, on a stale baseline entry and on an orphan entry, and
  passes on a conforming README.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'Test-ReadmeContract.ps1'
$scratch = Join-Path ([IO.Path]::GetTempPath()) "readme-contract-$([guid]::NewGuid().ToString('N'))"
$full = @'
# Pkg

## Installation
## Quick Start
## Error Codes
## Why These Dependencies
## Links
'@

function New-Package([string] $name, [string] $readme) {
    $dir = Join-Path $scratch "packages/Fam/$name/src/$name"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $dir "$name.csproj") -Value '<Project />'
    Set-Content -LiteralPath (Join-Path $dir 'README.md') -Value $readme
}

function Invoke-Contract([string] $baselineJson) {
    $baselinePath = Join-Path $scratch 'baseline.json'
    Set-Content -LiteralPath $baselinePath -Value $baselineJson
    try {
        & $script -PackagesRoot (Join-Path $scratch 'packages') -BaselinePath $baselinePath *> $null
        return $true
    }
    catch {
        return $false
    }
}

try {
    New-Package 'Good' $full
    if (-not (Invoke-Contract '{"knownGaps":{}}')) { throw 'A conforming README must pass.' }

    New-Package 'Bad' ($full -replace '## Links', '## Other')
    if (Invoke-Contract '{"knownGaps":{}}') { throw 'A README without Links must fail.' }
    if (-not (Invoke-Contract '{"knownGaps":{"Fam/Bad":["Links"]}}')) { throw 'A baselined gap must pass.' }
    if (Invoke-Contract '{"knownGaps":{"Fam/Bad":["Links","Installation"]}}') { throw 'A stale baseline section must fail.' }
    if (Invoke-Contract '{"knownGaps":{"Fam/Bad":["Links"],"Fam/Gone":["Links"]}}') { throw 'An orphan baseline entry must fail.' }

    Set-Content -LiteralPath (Join-Path $scratch 'packages/Fam/Bad/src/Bad/README.md') -Value $full
    if (Invoke-Contract '{"knownGaps":{"Fam/Bad":["Links"]}}') { throw 'A fixed README with a leftover baseline entry must fail.' }

    Write-Host 'README contract self-test passed.'
}
finally {
    if (Test-Path $scratch) { Remove-Item -Recurse -Force $scratch }
}

exit 0
