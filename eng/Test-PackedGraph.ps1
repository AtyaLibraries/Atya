<#
.SYNOPSIS
  Inspects every packed .nupkg and fails when its dependency graph breaks the dependency policy.

.DESCRIPTION
  Runs after `dotnet pack`. For each package in -PackagesDirectory it reads the nuspec and the package's own
  restore graph (obj/project.assets.json of the project that built it) and enforces, per archetype
  (eng/package-archetypes.json):

    1. Range policy. Every dependency is a floor-only minimum (`1.2.3` means [1.2.3, )). Upper bounds, exact pins
       and wildcards are rejected: the tradeoff is documented in docs/DEPENDENCY-POLICY.md, and ranges are never
       capped mechanically.
    2. Central pins. A dependency whose id has a PackageVersion in Directory.Packages.props carries exactly that
       version as its floor, so the nuspec states the version the package was built and tested against.
    3. Exact intended set. Every direct runtime reference of the project (PackageReference without
       PrivateAssets=all, ProjectReference to a packable project) is in the nuspec, and every nuspec dependency is
       either direct or part of the project's restore closure. A dependency that is neither (a sample or host
       package promoted by central transitive pinning) is a leak.
    4. Forbidden frameworks. No FrameworkReference outside the archetype's allowed list, in the nuspec or anywhere in
       the restore closure (a dependency's transitive FrameworkReference, for example
       Microsoft.AspNetCore.App, reaches every consumer). Non-ASP.NET archetypes also must not depend on a
       Microsoft.AspNetCore.* package.

  Every package must declare an archetype; with -RequireAll every declared package must also have been packed.

.PARAMETER PackagesDirectory
  Directory holding the .nupkg files (the output of `dotnet pack`).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackagesDirectory,
    [string] $ProjectsRoot = (Join-Path $PSScriptRoot '../packages'),
    [string] $ArchetypesPath = (Join-Path $PSScriptRoot 'package-archetypes.json'),
    [string] $CentralPackagesPath = (Join-Path $PSScriptRoot '../Directory.Packages.props'),
    [switch] $RequireAll
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$errors = [Collections.Generic.List[string]]::new()

$archetypeDoc = Get-Content -Raw -LiteralPath $ArchetypesPath | ConvertFrom-Json
$archetypes = @{}
foreach ($property in $archetypeDoc.archetypes.PSObject.Properties) { $archetypes[$property.Name] = $property.Value }
$archetypeOf = @{}
foreach ($property in $archetypeDoc.packages.PSObject.Properties) { $archetypeOf[$property.Name] = $property.Value }

$pins = @{}
[xml] $central = Get-Content -Raw -LiteralPath $CentralPackagesPath
foreach ($node in $central.SelectNodes('//PackageVersion')) { $pins[$node.GetAttribute('Include')] = $node.GetAttribute('Version') }

function Get-Project([string] $Path) {
    [xml] $xml = Get-Content -Raw -LiteralPath $Path
    $id = $null
    $direct = [Collections.Generic.List[string]]::new()
    $projectRefs = [Collections.Generic.List[string]]::new()
    foreach ($node in $xml.SelectNodes('//*')) {
        switch ($node.LocalName) {
            'PackageId' { if (-not $id) { $id = $node.InnerText.Trim() } }
            'PackageReference' {
                if ($node.GetAttribute('PrivateAssets') -ne 'all') { $direct.Add($node.GetAttribute('Include')) }
            }
            'ProjectReference' {
                if ($node.GetAttribute('ReferenceOutputAssembly') -ne 'false') { $projectRefs.Add($node.GetAttribute('Include')) }
            }
        }
    }
    [pscustomobject]@{ Path = $Path; PackageId = $id; Direct = $direct; ProjectRefs = $projectRefs }
}

$projectsById = @{}
$projectsByPath = @{}
foreach ($file in Get-ChildItem -LiteralPath $ProjectsRoot -Recurse -Filter '*.csproj' -File |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and $_.FullName -match '[\\/]src[\\/]' }) {
    $project = Get-Project $file.FullName
    $projectsByPath[[IO.Path]::GetFullPath($file.FullName)] = $project
    if ($project.PackageId) { $projectsById[$project.PackageId] = $project }
}

function Get-Nuspec([string] $NupkgPath) {
    $zip = [IO.Compression.ZipFile]::OpenRead($NupkgPath)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' -and $_.FullName -notmatch '/' } | Select-Object -First 1
        $reader = [IO.StreamReader]::new($entry.Open())
        try { [xml] $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
        return $text
    } finally { $zip.Dispose() }
}

$floorOnly = '^\d+(\.\d+){1,3}(-[0-9A-Za-z][0-9A-Za-z.-]*)?$'
$packed = [Collections.Generic.HashSet[string]]::new()

foreach ($nupkg in Get-ChildItem -LiteralPath $PackagesDirectory -Filter '*.nupkg' -File | Sort-Object Name) {
    $nuspec = Get-Nuspec $nupkg.FullName
    $ns = [Xml.XmlNamespaceManager]::new($nuspec.NameTable)
    $ns.AddNamespace('n', $nuspec.DocumentElement.NamespaceURI)
    $id = $nuspec.SelectSingleNode('//n:metadata/n:id', $ns).InnerText
    [void] $packed.Add($id)

    if (-not $archetypeOf.ContainsKey($id)) {
        $errors.Add("$id has no archetype in eng/package-archetypes.json. Declare one (framework-neutral, hosting, aspnetcore-server, tooling or content).")
        continue
    }
    $archetypeName = $archetypeOf[$id]
    if (-not $archetypes.ContainsKey($archetypeName)) { $errors.Add("$id declares the unknown archetype '$archetypeName'."); continue }
    $allowedFrameworks = @($archetypes[$archetypeName].frameworkReferences)
    $webAllowed = $allowedFrameworks -contains 'Microsoft.AspNetCore.App'

    $deps = @($nuspec.SelectNodes('//n:dependencies//n:dependency', $ns) | ForEach-Object { [pscustomobject]@{ Id = $_.GetAttribute('id'); Version = $_.GetAttribute('version') } })

    # 1 and 2: ranges and central pins.
    foreach ($dep in $deps) {
        if ($dep.Version -notmatch $floorOnly) {
            $errors.Add("$id depends on $($dep.Id) with the range '$($dep.Version)'. Dependencies are floor-only minimums (no upper bound, exact pin or wildcard); see docs/DEPENDENCY-POLICY.md.")
        } elseif ($pins.ContainsKey($dep.Id) -and $pins[$dep.Id] -ne $dep.Version) {
            $errors.Add("$id depends on $($dep.Id) $($dep.Version), but Directory.Packages.props pins $($pins[$dep.Id]).")
        }
    }

    # 3: exact intended set, against the project that built the package.
    $project = $projectsById[$id]
    $closure = $null
    $closureFrameworks = @{}
    if ($project) {
        $intended = [Collections.Generic.HashSet[string]]::new([string[]] @($project.Direct))
        foreach ($ref in $project.ProjectRefs) {
            $target = [IO.Path]::GetFullPath((Join-Path (Split-Path $project.Path) $ref.Replace('\', '/')))
            if ($projectsByPath.ContainsKey($target) -and $projectsByPath[$target].PackageId) { [void] $intended.Add($projectsByPath[$target].PackageId) }
        }
        $assetsPath = Join-Path (Split-Path $project.Path) 'obj/project.assets.json'
        if (Test-Path -LiteralPath $assetsPath) {
            $assets = Get-Content -Raw -LiteralPath $assetsPath | ConvertFrom-Json
            $closure = [Collections.Generic.HashSet[string]]::new()
            foreach ($target in $assets.targets.PSObject.Properties) {
                foreach ($library in $target.Value.PSObject.Properties) {
                    [void] $closure.Add(($library.Name -split '/')[0])
                    foreach ($framework in @($library.Value.frameworkReferences)) {
                        if ($framework) { $closureFrameworks[$framework] = ($library.Name -split '/')[0] }
                    }
                }
            }
        } else {
            $errors.Add("${id}: $([IO.Path]::GetRelativePath((Get-Location).Path, $assetsPath)) is missing. Restore the solution before checking the packed graph.")
        }
        $depIds = [Collections.Generic.HashSet[string]]::new([string[]] @($deps | ForEach-Object Id))
        foreach ($want in $intended | Sort-Object) {
            if (-not $depIds.Contains($want)) { $errors.Add("$id does not list its direct reference '$want' in the nuspec.") }
        }
        if ($closure) {
            foreach ($dep in $deps) {
                if (-not $intended.Contains($dep.Id) -and -not $closure.Contains($dep.Id)) {
                    $errors.Add("$id lists '$($dep.Id)' in its nuspec, but it is neither a direct reference nor in the package's restore closure. It leaked in (for example through central transitive pinning).")
                }
            }
        }
    } else {
        $errors.Add("${id}: no project under $ProjectsRoot builds this package, so its intended dependency set cannot be checked.")
    }

    # 4: forbidden frameworks and packages, in the nuspec and in the restore closure.
    foreach ($group in $nuspec.SelectNodes('//n:frameworkReferences//n:frameworkReference', $ns)) {
        $name = $group.GetAttribute('name')
        if ($allowedFrameworks -notcontains $name) {
            $errors.Add("$id ($archetypeName) has a FrameworkReference to '$name', which its archetype does not allow.")
        }
    }
    foreach ($framework in $closureFrameworks.Keys) {
        if ($allowedFrameworks -notcontains $framework) {
            $errors.Add("$id ($archetypeName) pulls in the FrameworkReference '$framework' through '$($closureFrameworks[$framework])', which its archetype does not allow. Every consumer of the package would reference the framework.")
        }
    }
    if (-not $webAllowed) {
        foreach ($dep in $deps | Where-Object { $_.Id -match '^Microsoft\.AspNetCore(\.|$)' }) {
            $errors.Add("$id ($archetypeName) depends on '$($dep.Id)', which only an aspnetcore-server package may do.")
        }
    }
}

if ($packed.Count -eq 0) { throw "No .nupkg files were found in '$PackagesDirectory'." }
if ($RequireAll) {
    foreach ($id in $archetypeOf.Keys | Sort-Object) {
        if (-not $packed.Contains($id)) { $errors.Add("$id declares an archetype but was not packed.") }
    }
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Host "::error::$_" }
    throw "$($errors.Count) packed-graph problem(s)."
}
Write-Host "Packed graph OK: $($packed.Count) packages follow the dependency policy."
