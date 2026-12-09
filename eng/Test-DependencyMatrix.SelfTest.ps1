<#
.SYNOPSIS
  Proves that eng/Test-DependencyMatrix.ps1 passes on a consistent tree and fails on each kind of drift.

.DESCRIPTION
  Builds a throw-away tree of fake packages in a temp directory, runs the real check against it, then seeds one
  defect at a time (a forbidden edge by PackageReference, by ProjectReference, a stale matrix edge, a package with
  no matrix row, a matrix row with no project) and asserts that the check fails with the expected message.
  It also asserts the cases that must stay green (an analyzer ProjectReference, an always-allowed Guards edge).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$checker = Join-Path $PSScriptRoot 'Test-DependencyMatrix.ps1'
$failures = [Collections.Generic.List[string]]::new()

function New-Project([string] $Root, [string] $Name, [string[]] $PackageRefs = @(), [string[]] $ProjectRefs = @(), [string] $PackageId = $Name) {
    $dir = Join-Path $Root "packages/Fam/$Name/src/$Name"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    $items = @()
    foreach ($r in $PackageRefs) { $items += "    <PackageReference Include=`"$r`" />" }
    foreach ($r in $ProjectRefs) { $items += "    <ProjectReference Include=`"$r`" />" }
    $id = if ($PackageId) { "    <PackageId>$PackageId</PackageId>" } else { '' }
    $xml = "<Project Sdk=`"Microsoft.NET.Sdk`">`n  <PropertyGroup>`n$id`n  </PropertyGroup>`n  <ItemGroup>`n$($items -join "`n")`n  </ItemGroup>`n</Project>`n"
    Set-Content -LiteralPath (Join-Path $dir "$Name.csproj") -Value $xml -Encoding utf8
}

function New-Matrix([string] $Root, [hashtable] $Allowed) {
    $packages = @($Allowed.Keys | Sort-Object | ForEach-Object { [ordered]@{ id = $_; allowedDependencies = @($Allowed[$_]) } })
    $doc = [ordered]@{
        alwaysAllowed = @('Atya.Foundation.Abstractions', 'Atya.Foundation.Guards', 'Atya.Foundation.Results')
        packages = $packages
    }
    $doc | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Root 'matrix.json') -Encoding utf8
}

function New-Tree {
    $root = Join-Path ([IO.Path]::GetTempPath()) ("matrix-selftest-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $root | Out-Null
    # A -> B (PackageReference), B -> Guards (always allowed) and an analyzer ProjectReference with no PackageId.
    New-Project $root 'Atya.Fix.B' -PackageRefs @('Atya.Foundation.Guards', 'Microsoft.Extensions.Logging.Abstractions') -ProjectReferences @()
    New-Project $root 'Atya.Fix.Gen' -PackageId ''
    New-Project $root 'Atya.Fix.A' -PackageRefs @('Atya.Fix.B') -ProjectRefs @('../../../Atya.Fix.Gen/src/Atya.Fix.Gen/Atya.Fix.Gen.csproj')
    New-Project $root 'Atya.Fix.C'
    New-Matrix $root @{ 'Atya.Fix.A' = @('Atya.Fix.B'); 'Atya.Fix.B' = @(); 'Atya.Fix.C' = @() }
    return $root
}

function Invoke-Checker([string] $Root) {
    Push-Location $Root
    try {
        $output = & pwsh -NoProfile -File $checker -PackagesRoot (Join-Path $Root 'packages') -MatrixPath (Join-Path $Root 'matrix.json') 2>&1 | Out-String
        return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
    } finally { Pop-Location }
}

function Assert-Case([string] $Name, [scriptblock] $Mutate, [bool] $ShouldPass, [string] $ExpectedText) {
    $root = New-Tree
    try {
        & $Mutate $root
        $result = Invoke-Checker $root
        $passed = $result.ExitCode -eq 0
        if ($passed -ne $ShouldPass) {
            $failures.Add("[$Name] expected $(if ($ShouldPass) { 'pass' } else { 'failure' }) but exit code was $($result.ExitCode): $($result.Output.Trim())")
        } elseif (-not $ShouldPass -and $result.Output -notmatch [regex]::Escape($ExpectedText)) {
            $failures.Add("[$Name] failed, but not with '$ExpectedText': $($result.Output.Trim())")
        } else {
            Write-Host "ok   $Name"
        }
    } finally { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}

Assert-Case 'a consistent tree passes' { param($r) } $true ''

Assert-Case 'an analyzer ProjectReference without a PackageId is ignored' { param($r) } $true ''

Assert-Case 'an unlisted PackageReference edge fails' {
    param($r) New-Project $r 'Atya.Fix.A' -PackageRefs @('Atya.Fix.B', 'Atya.Fix.C') -ProjectRefs @('../../../Atya.Fix.Gen/src/Atya.Fix.Gen/Atya.Fix.Gen.csproj')
} $false "references 'Atya.Fix.C', which is not an allowed edge"

Assert-Case 'an unlisted ProjectReference edge fails' {
    param($r) New-Project $r 'Atya.Fix.A' -PackageRefs @('Atya.Fix.B') -ProjectRefs @('../../../Atya.Fix.C/src/Atya.Fix.C/Atya.Fix.C.csproj')
} $false "references 'Atya.Fix.C', which is not an allowed edge"

Assert-Case 'a matrix edge that the project does not use fails (drift)' {
    param($r) New-Matrix $r @{ 'Atya.Fix.A' = @('Atya.Fix.B', 'Atya.Fix.C'); 'Atya.Fix.B' = @(); 'Atya.Fix.C' = @() }
} $false "the matrix allows 'Atya.Fix.C' but the project does not reference it"

Assert-Case 'a package with no matrix row fails' {
    param($r) New-Project $r 'Atya.Fix.D'
} $false "'Atya.Fix.D', which has no row"

Assert-Case 'a matrix row with no project fails' {
    param($r) New-Matrix $r @{ 'Atya.Fix.A' = @('Atya.Fix.B'); 'Atya.Fix.B' = @(); 'Atya.Fix.C' = @(); 'Atya.Fix.Ghost' = @() }
} $false "lists 'Atya.Fix.Ghost' but no project"

Assert-Case 'a ProjectReference that does not exist fails' {
    param($r) New-Project $r 'Atya.Fix.A' -PackageRefs @('Atya.Fix.B') -ProjectRefs @('../../../Nope/src/Nope/Nope.csproj')
} $false 'which does not exist'

Assert-Case 'a reverse edge (B to A) fails' {
    param($r) New-Project $r 'Atya.Fix.B' -PackageRefs @('Atya.Foundation.Guards', 'Atya.Fix.A')
} $false "references 'Atya.Fix.A', which is not an allowed edge"

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "$($failures.Count) self-test case(s) failed."
}
Write-Host 'All dependency matrix self-tests passed.'
# The negative cases leave a non-zero $LASTEXITCODE from the child checker; CI's pwsh wrapper would report it.
exit 0
