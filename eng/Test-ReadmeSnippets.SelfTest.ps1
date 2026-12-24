<#
.SYNOPSIS
  Proves eng/Test-ReadmeSnippets.ps1 compiles marked snippets, fails on a broken one, and ignores unmarked fragments.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'Test-ReadmeSnippets.ps1'
$scratch = Join-Path ([IO.Path]::GetTempPath()) "readme-snippets-$([guid]::NewGuid().ToString('N'))"

function New-Package([string] $name, [string] $readme) {
    $dir = Join-Path $scratch "packages/Fam/$name/src/$name"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $dir "$name.csproj") -Value '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>'
    Set-Content -LiteralPath (Join-Path $dir 'README.md') -Value $readme
}

function Invoke-Snippets {
    try {
        & $script -PackagesRoot (Join-Path $scratch 'packages') -WorkRoot (Join-Path $scratch 'work') *> $null
        return $true
    }
    catch {
        return $false
    }
}

try {
    New-Package 'Good' "# Good`n`n<!-- compile -->`n``````csharp`nConsole.WriteLine(1 + 1);`n```````n"
    New-Package 'Fragment' "# Fragment`n`n``````csharp`nservices.DoesNotExist();`n```````n"
    if (-not (Invoke-Snippets)) { throw 'A compiling marked snippet and an unmarked fragment must pass.' }

    New-Package 'Broken' "# Broken`n`n<!-- compile -->`n``````csharp`nvar x = ;`n```````n"
    if (Invoke-Snippets) { throw 'A broken marked snippet must fail.' }

    New-Package 'Broken' "# Broken`n`n<!-- compile -->`nno fence here`n"
    if (Invoke-Snippets) { throw 'A marker without a csharp fence must fail.' }

    Write-Host 'README snippets self-test passed.'
}
finally {
    if (Test-Path $scratch) { Remove-Item -Recurse -Force $scratch }
}

exit 0
