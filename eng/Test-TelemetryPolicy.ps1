<#
.SYNOPSIS
  Fails when the Diagnostics packages break the shared telemetry policy (docs/TELEMETRY-POLICY.md).

.DESCRIPTION
  Scans the library sources under packages/Diagnostics/*/src for three violations, with a baseline of known ones:
    M1  A forbidden (unbounded) metric dimension, for example user.id, in a metrics context.
    R1  A resource attribute (service.*, deployment.*, host.*, ...) used as a span or metric tag.
    I1  Diagnostics.Observation or Diagnostics.OpenTelemetry copying the service identity into tracing options, which
        would put it on every span. The identity lives only at the resource layer.
  eng/telemetry-policy.json lists the rule inputs and the knownViolations that are accepted until a tracked task removes
  them. Every baseline entry must still match something: a stale entry fails, so the baseline cannot rot.

.PARAMETER PackagesRoot
  Directory holding the packages. Defaults to the repository's packages directory.

.PARAMETER PolicyPath
  The policy file. Defaults to eng/telemetry-policy.json.
#>
[CmdletBinding()]
param(
    [string] $PackagesRoot = (Join-Path $PSScriptRoot '../packages'),
    [string] $PolicyPath = (Join-Path $PSScriptRoot 'telemetry-policy.json')
)

$ErrorActionPreference = 'Stop'
$policy = Get-Content -Raw -LiteralPath $PolicyPath | ConvertFrom-Json
$forbidden = @($policy.forbiddenMetricDimensions)
$prefixes = @($policy.resourceAttributePrefixes)
$resourceLayerFiles = @($policy.resourceLayerFiles)
$baseline = @($policy.knownViolations)
$metricsContext = [regex]'\b(Counter|Histogram|UpDownCounter|ObservableGauge|TagList|MetricTags|IMeterAccessor)\b'
$identityToTracing = [regex]'[Tt]racingOptions\.Service(Name|Version)\s*='
$stringLiteral = [regex]'"((?:[^"\\]|\\.)*)"'

$root = [IO.Path]::GetFullPath($PackagesRoot)
$violations = [Collections.Generic.List[object]]::new()

$files = Get-ChildItem -LiteralPath $root -Recurse -Filter '*.cs' -File |
    Where-Object { $_.FullName -match '[\\/]Diagnostics[\\/][^\\/]+[\\/]src[\\/]' -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }

foreach ($file in $files) {
    $relative = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
    $lines = @(Get-Content -LiteralPath $file.FullName)
    $text = $lines -join "`n"
    $inMetrics = $relative -like 'Diagnostics/Metrics/src/*' -or $metricsContext.IsMatch($text)
    $isResourceLayer = $resourceLayerFiles -contains $relative

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line.TrimStart().StartsWith('//')) { continue }

        if (($relative -like 'Diagnostics/Observation/src/*' -or $relative -like 'Diagnostics/OpenTelemetry/src/*') -and $identityToTracing.IsMatch($line)) {
            $violations.Add([pscustomobject]@{ Rule = 'I1'; File = $relative; Line = $i + 1; Literal = $identityToTracing.Match($line).Value })
        }

        foreach ($match in $stringLiteral.Matches($line)) {
            $literal = $match.Groups[1].Value
            if ($inMetrics -and $forbidden -contains $literal) {
                $violations.Add([pscustomobject]@{ Rule = 'M1'; File = $relative; Line = $i + 1; Literal = $literal })
            }
            if (-not $isResourceLayer -and ($prefixes | Where-Object { $literal.StartsWith($_, [StringComparison]::Ordinal) })) {
                $violations.Add([pscustomobject]@{ Rule = 'R1'; File = $relative; Line = $i + 1; Literal = $literal })
            }
        }
    }
}

$errors = [Collections.Generic.List[string]]::new()
$matched = [Collections.Generic.HashSet[int]]::new()
foreach ($violation in $violations) {
    $index = -1
    for ($b = 0; $b -lt $baseline.Count; $b++) {
        if ($baseline[$b].rule -eq $violation.Rule -and $baseline[$b].file -eq $violation.File -and $baseline[$b].literal -eq $violation.Literal) { $index = $b; break }
    }
    if ($index -ge 0) { [void] $matched.Add($index); continue }

    $explanation = switch ($violation.Rule) {
        'M1' { "'$($violation.Literal)' is an unbounded metric dimension (see docs/TELEMETRY-POLICY.md, classification F). Use a bounded dimension, or keep the value on spans and logs." }
        'R1' { "'$($violation.Literal)' is a resource attribute used as a span or metric tag. Service and host identity live only at the resource layer." }
        'I1' { "'$($violation.Literal)' copies the service identity into tracing options, which would stamp it on every span. The identity lives only at the resource layer." }
    }
    $errors.Add("$($violation.File):$($violation.Line) [$($violation.Rule)] $explanation")
}
for ($b = 0; $b -lt $baseline.Count; $b++) {
    if (-not $matched.Contains($b)) {
        $entry = $baseline[$b]
        $errors.Add("eng/telemetry-policy.json: the known violation [$($entry.rule)] '$($entry.literal)' in $($entry.file) no longer exists. Remove the stale baseline entry.")
    }
}

if ($errors.Count -gt 0) {
    $errors | ForEach-Object { Write-Host "::error::$_" }
    throw "$($errors.Count) telemetry policy problem(s)."
}
Write-Host "Telemetry policy OK: $($files.Count) files scanned, $($baseline.Count) known violations all still tracked."
