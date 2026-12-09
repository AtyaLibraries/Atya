<#
.SYNOPSIS
  Fails when a package's Atya.* references and the Constitution dependency matrix disagree.

.DESCRIPTION
  For every packable project under packages/<Family>/<Name>/src, collects the Atya.* packages it depends on
  (PackageReference, and ProjectReference resolved to the referenced project's PackageId) and compares them with
  eng/dependency-matrix.json, the mirror of the platform matrix. It fails on:
    - a package whose project exists but whose id is not in the matrix (no catalog row: amend the Constitution first);
    - a matrix package with no project;
    - a reference that is not an allowed edge;
    - an allowed edge that no project reference uses (the matrix and the code have drifted).
  Guards, Abstractions and Results may be referenced by any package without an entry (Constitution
  dependencyRules); they are never reported as missing either. A ProjectReference to a project with no
  PackageId (a source generator or analyzer) is not a package edge and is ignored.

.PARAMETER PackagesRoot
  Directory searched for projects. Defaults to the repository's packages directory.

.PARAMETER MatrixPath
  The matrix mirror. Defaults to eng/dependency-matrix.json.
#>
[CmdletBinding()]
param(
    [string] $PackagesRoot = (Join-Path $PSScriptRoot '../packages'),
    [string] $MatrixPath = (Join-Path $PSScriptRoot 'dependency-matrix.json')
)

$ErrorActionPreference = 'Stop'
$errors = [Collections.Generic.List[string]]::new()

$matrix = Get-Content -Raw -LiteralPath $MatrixPath | ConvertFrom-Json
$alwaysAllowed = @($matrix.alwaysAllowed)
$allowedById = @{}
foreach ($package in $matrix.packages) { $allowedById[$package.id] = @($package.allowedDependencies) }

function Get-ProjectInfo([string] $Path) {
    [xml] $xml = Get-Content -Raw -LiteralPath $Path
    $packageId = $null
    $references = [Collections.Generic.List[object]]::new()
    foreach ($node in $xml.SelectNodes('//*')) {
        switch ($node.LocalName) {
            'PackageId' { if (-not $packageId) { $packageId = $node.InnerText.Trim() } }
            'PackageReference' { $references.Add([pscustomobject]@{ Kind = 'Package'; Target = $node.GetAttribute('Include') }) }
            'ProjectReference' {
                if ($node.GetAttribute('ReferenceOutputAssembly') -ne 'false') {
                    $references.Add([pscustomobject]@{ Kind = 'Project'; Target = $node.GetAttribute('Include') })
                }
            }
        }
    }
    [pscustomobject]@{ Path = $Path; PackageId = $packageId; References = $references }
}

$projects = @(Get-ChildItem -LiteralPath $PackagesRoot -Recurse -Filter '*.csproj' -File |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and $_.FullName -match '[\\/]src[\\/]' } |
    ForEach-Object { Get-ProjectInfo $_.FullName })
if ($projects.Count -eq 0) { throw "No projects were found under '$PackagesRoot'." }

$idByPath = @{}
foreach ($project in $projects) { $idByPath[[IO.Path]::GetFullPath($project.Path)] = $project.PackageId }

$seen = [Collections.Generic.HashSet[string]]::new()
foreach ($project in $projects | Where-Object PackageId | Sort-Object PackageId) {
    $id = $project.PackageId
    [void] $seen.Add($id)
    $relative = [IO.Path]::GetRelativePath((Get-Location).Path, $project.Path).Replace('\', '/')

    $used = [Collections.Generic.SortedSet[string]]::new()
    foreach ($reference in $project.References) {
        if ($reference.Kind -eq 'Package') {
            if ($reference.Target -like 'Atya.*') { [void] $used.Add($reference.Target) }
        } else {
            $target = [IO.Path]::GetFullPath((Join-Path (Split-Path $project.Path) $reference.Target.Replace('\', '/')))
            if (-not (Test-Path -LiteralPath $target -PathType Leaf)) {
                $errors.Add("$relative ($id) has a ProjectReference to '$($reference.Target)', which does not exist.")
                continue
            }
            if (-not $idByPath.ContainsKey($target)) { $idByPath[$target] = (Get-ProjectInfo $target).PackageId }
            # A project with no PackageId (a source generator or analyzer) is not a package edge.
            if ($idByPath[$target]) { [void] $used.Add($idByPath[$target]) }
        }
    }

    if (-not $allowedById.ContainsKey($id)) {
        $errors.Add("$relative builds package '$id', which has no row in eng/dependency-matrix.json. Amend the Constitution catalog in platform first, then run eng/Update-DependencyMatrix.ps1.")
        continue
    }

    $allowed = $allowedById[$id]
    foreach ($edge in $used) {
        if ($allowed -notcontains $edge -and $alwaysAllowed -notcontains $edge) {
            $errors.Add("$relative ($id) references '$edge', which is not an allowed edge. Remove the reference, or amend the matrix in platform and run eng/Update-DependencyMatrix.ps1.")
        }
    }
    foreach ($edge in $allowed) {
        if (-not $used.Contains($edge) -and $alwaysAllowed -notcontains $edge) {
            $errors.Add("$relative ($id): the matrix allows '$edge' but the project does not reference it. The matrix and the project have drifted; correct the stale matrix row in platform.")
        }
    }
}

foreach ($id in $allowedById.Keys | Sort-Object) {
    if (-not $seen.Contains($id)) {
        $errors.Add("The matrix lists '$id' but no project under $PackagesRoot builds it.")
    }
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Host "::error::$_" }
    throw "$($errors.Count) dependency matrix problem(s)."
}
Write-Host "Dependency matrix OK: $($seen.Count) packages match eng/dependency-matrix.json."
