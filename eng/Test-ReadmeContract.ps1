<#
.SYNOPSIS
  Fails when a package README lacks a section of the consumer README contract, or when the baseline of known gaps is stale.

.DESCRIPTION
  Every package README (packages/<Family>/<Name>/src/**/README.md) must have these sections:
    Installation, Quick Start (or Basic usage), Error Codes, Why These Dependencies, Links.
  eng/readme-contract.json lists the gaps that are accepted for now, per package. A gap not in the baseline fails
  (new or regressed README); a baseline entry whose section now exists also fails, so the list only ever shrinks and
  cannot rot. Fixing a README means deleting its baseline entry in the same change.

.PARAMETER PackagesRoot
  Directory holding the packages. Defaults to the repository's packages directory.

.PARAMETER BaselinePath
  The baseline file. Defaults to eng/readme-contract.json.
#>
[CmdletBinding()]
param(
    [string] $PackagesRoot = (Join-Path $PSScriptRoot '../packages'),
    [string] $BaselinePath = (Join-Path $PSScriptRoot 'readme-contract.json')
)

$ErrorActionPreference = 'Stop'

$sections = [ordered]@{
    'Installation'           = '^##\s+.*Installation'
    'Quick Start'            = '^##\s+.*(Quick\s+Start|Basic\s+usage)'
    'Error Codes'            = '^##\s+.*Error\s+Codes'
    'Why These Dependencies' = '^##\s+.*Why\s+These\s+Dependencies'
    'Links'                  = '^##\s+.*Links'
}

$baseline = @{}
$raw = Get-Content -Raw -LiteralPath $BaselinePath | ConvertFrom-Json
foreach ($property in $raw.knownGaps.PSObject.Properties) {
    $baseline[$property.Name] = @($property.Value)
}

$root = [IO.Path]::GetFullPath($PackagesRoot)
$failures = [Collections.Generic.List[string]]::new()
$checked = 0

$readmes = Get-ChildItem -LiteralPath $root -Recurse -Filter 'README.md' -File |
    Where-Object { $_.FullName -match '[\\/]src[\\/]' -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } |
    Where-Object { @(Get-ChildItem -LiteralPath $_.Directory.FullName -Filter '*.csproj' -File).Count -gt 0 }

foreach ($readme in $readmes | Sort-Object FullName) {
    $relative = [IO.Path]::GetRelativePath($root, $readme.FullName).Replace('\', '/')
    $key = ($relative -split '/')[0..1] -join '/'
    $headings = @(Get-Content -LiteralPath $readme.FullName | Where-Object { $_ -match '^##\s' })
    $missing = @($sections.Keys | Where-Object {
            $pattern = $sections[$_]
            -not ($headings | Where-Object { $_ -match $pattern })
        })
    $accepted = if ($baseline.ContainsKey($key)) { $baseline[$key] } else { @() }
    $checked++

    foreach ($section in $missing | Where-Object { $_ -notin $accepted }) {
        $failures.Add("${key}: README has no '$section' section (add it; the baseline only lists existing gaps).")
    }

    foreach ($section in $accepted | Where-Object { $_ -notin $missing }) {
        $failures.Add("${key}: '$section' is now present; remove it from the baseline in eng/readme-contract.json.")
    }

    $baseline.Remove($key) | Out-Null
}

foreach ($leftover in $baseline.Keys) {
    $failures.Add("${leftover}: baseline entry has no README to match; remove it from eng/readme-contract.json.")
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "README contract: $($failures.Count) problem(s)."
}

Write-Host "README contract OK: $checked READMEs checked."
exit 0
