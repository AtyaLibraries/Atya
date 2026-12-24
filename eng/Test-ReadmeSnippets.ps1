<#
.SYNOPSIS
  Compiles the README code snippets that are marked as complete programs, so documented examples cannot rot.

.DESCRIPTION
  A fenced csharp block that is directly preceded by the marker line `<!-- compile -->` in a package README must be a
  complete top-level program. For each such block this script generates a console project that references the
  package's own project, and builds it. A failing build fails the check, naming the README and the compiler error.
  Unmarked blocks (fragments that assume surrounding code) are not compiled.

.PARAMETER PackagesRoot
  Directory holding the packages. Defaults to the repository's packages directory.

.PARAMETER WorkRoot
  Where the generated projects are written. It must be inside the repository so Directory.Packages.props applies.

.PARAMETER ListOnly
  Lists the marked snippets without building (used by the self-test).
#>
[CmdletBinding()]
param(
    [string] $PackagesRoot = (Join-Path $PSScriptRoot '../packages'),
    [string] $WorkRoot = (Join-Path $PSScriptRoot '../artifacts/readme-snippets'),
    [switch] $ListOnly
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($PackagesRoot)
$marker = '<!-- compile -->'
$snippets = [Collections.Generic.List[object]]::new()

$readmes = Get-ChildItem -LiteralPath $root -Recurse -Filter 'README.md' -File |
    Where-Object { $_.FullName -match '[\\/]src[\\/]' -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }

foreach ($readme in $readmes | Sort-Object FullName) {
    $lines = @(Get-Content -LiteralPath $readme.FullName)
    $project = Get-ChildItem -LiteralPath $readme.Directory.FullName -Filter '*.csproj' -File | Select-Object -First 1

    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Trim() -ne $marker) { continue }

        if ($i + 1 -ge $lines.Count -or $lines[$i + 1].Trim() -notmatch '^```csharp\s*$') {
            throw "$($readme.FullName): the '$marker' marker at line $($i + 1) must be followed by a ```csharp fence."
        }

        $body = [Collections.Generic.List[string]]::new()
        for ($j = $i + 2; $j -lt $lines.Count -and $lines[$j].Trim() -ne '```'; $j++) { $body.Add($lines[$j]) }

        if ($null -eq $project) { throw "$($readme.FullName): no project next to the README to reference." }

        $snippets.Add([pscustomobject]@{
                Readme  = [IO.Path]::GetRelativePath($root, $readme.FullName).Replace('\', '/')
                Line    = $i + 1
                Project = $project.FullName
                Code    = ($body -join "`n")
            })
    }
}

if ($ListOnly) {
    $snippets | ForEach-Object { "$($_.Readme):$($_.Line)" }
    exit 0
}

$work = [IO.Path]::GetFullPath($WorkRoot)
if (Test-Path -LiteralPath $work) { Remove-Item -Recurse -Force -LiteralPath $work }
$failures = [Collections.Generic.List[string]]::new()
$index = 0

foreach ($snippet in $snippets) {
    $index++
    $dir = Join-Path $work ('snippet{0:D2}' -f $index)
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $dir 'Program.cs') -Value $snippet.Code
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <RestorePackagesWithLockFile>false</RestorePackagesWithLockFile>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="$($snippet.Project)" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath (Join-Path $dir 'Snippet.csproj')

    $output = & dotnet build (Join-Path $dir 'Snippet.csproj') --configuration Release --verbosity quiet 2>&1
    if ($LASTEXITCODE -ne 0) {
        $errors = ($output | Where-Object { $_ -match ' error ' } | Select-Object -First 5) -join "`n"
        $failures.Add("$($snippet.Readme):$($snippet.Line) does not compile:`n$errors")
    }
    else {
        Write-Host "compiled $($snippet.Readme):$($snippet.Line)"
    }
}

if (Test-Path -LiteralPath $work) { Remove-Item -Recurse -Force -LiteralPath $work }

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "README snippets: $($failures.Count) of $($snippets.Count) failed to compile."
}

Write-Host "README snippets OK: $($snippets.Count) compiled."
exit 0
