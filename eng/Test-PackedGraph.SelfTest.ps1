<#
.SYNOPSIS
  Proves that eng/Test-PackedGraph.ps1 passes on a consistent packed package and fails on each kind of violation.

.DESCRIPTION
  Builds a throw-away tree (central pins, archetypes, a project with its restore graph, a packed .nupkg), runs the
  real check against it, then seeds one violation at a time and asserts that the check fails with the expected
  message: an upper-bound range, a wildcard, a version that differs from the central pin, a leaked dependency that is
  not in the restore closure, a missing direct dependency, a FrameworkReference in a framework-neutral nuspec, a
  transitive FrameworkReference in the restore closure, an ASP.NET Core package dependency, and a package with no
  archetype. It also asserts the cases that must stay green (promoted transitive pins in the closure; an
  aspnetcore-server package with Microsoft.AspNetCore.App).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$checker = Join-Path $PSScriptRoot 'Test-PackedGraph.ps1'
$failures = [Collections.Generic.List[string]]::new()

function New-Nupkg([string] $Directory, [string] $Id, [object[]] $Dependencies, [string[]] $FrameworkReferences = @()) {
    New-Item -ItemType Directory -Path $Directory -Force | Out-Null
    $deps = ($Dependencies | ForEach-Object { "      <dependency id=`"$($_[0])`" version=`"$($_[1])`" exclude=`"Build,Analyzers`" />" }) -join "`n"
    $frameworks = ''
    if ($FrameworkReferences.Count -gt 0) {
        $items = ($FrameworkReferences | ForEach-Object { "      <frameworkReference name=`"$_`" />" }) -join "`n"
        $frameworks = "    <frameworkReferences>`n      <group targetFramework=`"net10.0`">`n$items`n      </group>`n    </frameworkReferences>`n"
    }
    $nuspec = "<?xml version=`"1.0`" encoding=`"utf-8`"?>`n<package xmlns=`"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd`">`n  <metadata>`n    <id>$Id</id>`n    <version>1.0.0</version>`n    <dependencies>`n    <group targetFramework=`"net10.0`">`n$deps`n    </group>`n    </dependencies>`n$frameworks  </metadata>`n</package>`n"
    $path = Join-Path $Directory "$Id.1.0.0.nupkg"
    if (Test-Path $path) { Remove-Item $path }
    $zip = [IO.Compression.ZipFile]::Open($path, 'Create')
    try {
        $entry = $zip.CreateEntry("$Id.nuspec")
        $writer = [IO.StreamWriter]::new($entry.Open())
        try { $writer.Write($nuspec) } finally { $writer.Dispose() }
    } finally { $zip.Dispose() }
}

function New-Assets([string] $ProjectDir, [hashtable] $Libraries) {
    New-Item -ItemType Directory -Path (Join-Path $ProjectDir 'obj') -Force | Out-Null
    $targets = [ordered]@{}
    foreach ($name in $Libraries.Keys) {
        $entry = [ordered]@{ type = 'package' }
        if ($Libraries[$name]) { $entry['frameworkReferences'] = @($Libraries[$name]) }
        $targets[$name] = $entry
    }
    @{ targets = @{ 'net10.0' = $targets } } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $ProjectDir 'obj/project.assets.json') -Encoding utf8
}

function New-Project([string] $Root, [string] $Id, [string[]] $PackageRefs) {
    $dir = Join-Path $Root "packages/Fam/$Id/src/$Id"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    $items = ($PackageRefs | ForEach-Object { "    <PackageReference Include=`"$_`" />" }) -join "`n"
    Set-Content -LiteralPath (Join-Path $dir "$Id.csproj") -Encoding utf8 -Value "<Project Sdk=`"Microsoft.NET.Sdk`">`n  <PropertyGroup>`n    <PackageId>$Id</PackageId>`n  </PropertyGroup>`n  <ItemGroup>`n$items`n  </ItemGroup>`n</Project>`n"
    return $dir
}

function New-Tree {
    $root = Join-Path ([IO.Path]::GetTempPath()) ('graph-selftest-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $root | Out-Null
    Set-Content -LiteralPath (Join-Path $root 'Directory.Packages.props') -Encoding utf8 -Value @'
<Project>
  <ItemGroup>
    <PackageVersion Include="Microsoft.Extensions.Logging.Abstractions" Version="10.0.15" />
    <PackageVersion Include="Microsoft.Extensions.Options" Version="10.0.15" />
  </ItemGroup>
</Project>
'@
    @{
        archetypes = @{
            'framework-neutral' = @{ frameworkReferences = @() }
            'aspnetcore-server' = @{ frameworkReferences = @('Microsoft.AspNetCore.App') }
        }
        packages = @{ 'Atya.Fix.N' = 'framework-neutral'; 'Atya.Fix.S' = 'aspnetcore-server' }
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'archetypes.json') -Encoding utf8

    $libs = @{ 'Microsoft.Extensions.Logging.Abstractions/10.0.15' = $null; 'Microsoft.Extensions.Options/10.0.15' = $null }
    $neutral = New-Project $root 'Atya.Fix.N' @('Microsoft.Extensions.Logging.Abstractions')
    New-Assets $neutral $libs
    $server = New-Project $root 'Atya.Fix.S' @('Microsoft.Extensions.Logging.Abstractions')
    New-Assets $server $libs

    # Options is not a direct reference: central transitive pinning promoted it, and it is in the restore closure.
    $deps = @(@('Microsoft.Extensions.Logging.Abstractions', '10.0.15'), @('Microsoft.Extensions.Options', '10.0.15'))
    New-Nupkg (Join-Path $root 'out') 'Atya.Fix.N' $deps
    New-Nupkg (Join-Path $root 'out') 'Atya.Fix.S' $deps @('Microsoft.AspNetCore.App')
    return $root
}

function Invoke-Checker([string] $Root) {
    $output = & pwsh -NoProfile -File $checker `
        -PackagesDirectory (Join-Path $Root 'out') -ProjectsRoot (Join-Path $Root 'packages') `
        -ArchetypesPath (Join-Path $Root 'archetypes.json') -CentralPackagesPath (Join-Path $Root 'Directory.Packages.props') -RequireAll 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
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

$logging = @('Microsoft.Extensions.Logging.Abstractions', '10.0.15')
$options = @('Microsoft.Extensions.Options', '10.0.15')

Assert-Case 'a consistent package, with a promoted transitive pin and an aspnetcore-server package, passes' { param($r) } $true ''

Assert-Case 'an upper-bound range fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @(@('Microsoft.Extensions.Logging.Abstractions', '[10.0.15, 11.0.0)'), $options)
} $false "range '[10.0.15, 11.0.0)'"

Assert-Case 'an exact pin fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @(@('Microsoft.Extensions.Logging.Abstractions', '[10.0.15]'), $options)
} $false "range '[10.0.15]'"

Assert-Case 'a wildcard fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @(@('Microsoft.Extensions.Logging.Abstractions', '10.*'), $options)
} $false "range '10.*'"

Assert-Case 'a floor that differs from the central pin fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @(@('Microsoft.Extensions.Logging.Abstractions', '10.0.1'), $options)
} $false 'pins 10.0.15'

Assert-Case 'a dependency that leaked in from outside the restore closure fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @($logging, $options, @('Sample.Only.Package', '1.0.0'))
} $false "lists 'Sample.Only.Package'"

Assert-Case 'a direct reference missing from the nuspec fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @($options)
} $false "does not list its direct reference 'Microsoft.Extensions.Logging.Abstractions'"

Assert-Case 'a FrameworkReference in a framework-neutral nuspec fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @($logging, $options) @('Microsoft.AspNetCore.App')
} $false "FrameworkReference to 'Microsoft.AspNetCore.App'"

Assert-Case 'a transitive FrameworkReference in the restore closure of a framework-neutral package fails' {
    param($r)
    New-Assets (Join-Path $r 'packages/Fam/Atya.Fix.N/src/Atya.Fix.N') @{ 'Microsoft.Extensions.Logging.Abstractions/10.0.15' = $null; 'Microsoft.Extensions.Options/10.0.15' = $null; 'Some.WebInstrumentation/1.0.0' = 'Microsoft.AspNetCore.App' }
} $false "pulls in the FrameworkReference 'Microsoft.AspNetCore.App' through 'Some.WebInstrumentation'"

Assert-Case 'an ASP.NET Core package dependency of a framework-neutral package fails' {
    param($r)
    New-Assets (Join-Path $r 'packages/Fam/Atya.Fix.N/src/Atya.Fix.N') @{ 'Microsoft.Extensions.Logging.Abstractions/10.0.15' = $null; 'Microsoft.Extensions.Options/10.0.15' = $null; 'Microsoft.AspNetCore.Http.Abstractions/2.3.0' = $null }
    New-Nupkg (Join-Path $r 'out') 'Atya.Fix.N' @($logging, $options, @('Microsoft.AspNetCore.Http.Abstractions', '2.3.0'))
} $false "depends on 'Microsoft.AspNetCore.Http.Abstractions'"

Assert-Case 'a package without an archetype fails' {
    param($r) New-Nupkg (Join-Path $r 'out') 'Atya.Fix.Undeclared' @($logging)
} $false 'has no archetype'

Assert-Case 'a declared package that was not packed fails (-RequireAll)' {
    param($r) Remove-Item (Join-Path $r 'out/Atya.Fix.S.1.0.0.nupkg')
} $false 'declares an archetype but was not packed'

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "$($failures.Count) self-test case(s) failed."
}
Write-Host 'All packed-graph self-tests passed.'
# The negative cases leave a non-zero $LASTEXITCODE from the child checker; CI's pwsh wrapper would report it.
exit 0
