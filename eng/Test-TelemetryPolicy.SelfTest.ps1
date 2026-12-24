<#
.SYNOPSIS
  Proves that eng/Test-TelemetryPolicy.ps1 passes on a clean tree and fails on each kind of violation.

.DESCRIPTION
  Builds a throw-away Diagnostics tree, runs the real check against it, then seeds one defect at a time: a
  high-cardinality metric label, a resource attribute on a span, the service identity copied into tracing options, a
  stale baseline entry, and an unbaselined violation. It also asserts the cases that must stay green: a high-cardinality
  attribute on a span (allowed), a baselined violation, and a resource attribute in the resource-layer file.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$checker = Join-Path $PSScriptRoot 'Test-TelemetryPolicy.ps1'
$failures = [Collections.Generic.List[string]]::new()

function Write-Source([string] $Root, [string] $Relative, [string] $Text) {
    $path = Join-Path $Root "packages/$Relative"
    New-Item -ItemType Directory -Path (Split-Path $path) -Force | Out-Null
    Set-Content -LiteralPath $path -Value $Text -Encoding utf8
}

function New-Tree {
    $root = Join-Path ([IO.Path]::GetTempPath()) ('telemetry-selftest-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $root | Out-Null
    Write-Source $root 'Diagnostics/Metrics/src/Metrics/Tags/Tags.cs' 'public static class Tags { public const string Operation = "operation"; public const string Outcome = "outcome"; }'
    Write-Source $root 'Diagnostics/Tracing/src/Tracing/Tags/Tags.cs' 'public static class SpanTags { public const string UserId = "user.id"; public const string CorrelationId = "correlation.id"; }'
    Write-Source $root 'Diagnostics/OpenTelemetry/src/OpenTelemetry/Internal/ResourceBuilderFactory.cs' 'class R { void M(B b) { b.Add("service.name", "x"); b.Add("deployment.environment.name", "y"); } }'
    Write-Source $root 'Diagnostics/Observation/src/Observation/Registration.cs' 'class O { void M(TracingOptions tracingOptions) { tracingOptions.ActivitySourceName = "x"; } }'
    @{
        forbiddenMetricDimensions = @('user.id', 'tenant.id', 'correlation.id')
        resourceAttributePrefixes = @('service.', 'deployment.', 'host.')
        resourceLayerFiles = @('Diagnostics/OpenTelemetry/src/OpenTelemetry/Internal/ResourceBuilderFactory.cs')
        knownViolations = @()
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'policy.json') -Encoding utf8
    return $root
}

function Set-Baseline([string] $Root, [object[]] $Entries) {
    $path = Join-Path $Root 'policy.json'
    $doc = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
    $doc.knownViolations = @($Entries)
    $doc | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $path -Encoding utf8
}

function Invoke-Checker([string] $Root) {
    $output = & pwsh -NoProfile -File $checker -PackagesRoot (Join-Path $Root 'packages') -PolicyPath (Join-Path $Root 'policy.json') 2>&1 | Out-String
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

Assert-Case 'a clean tree passes (span-level high-cardinality ids and resource-layer attributes are allowed)' { param($r) } $true ''

Assert-Case 'a seeded high-cardinality metric label fails' {
    param($r) Write-Source $r 'Diagnostics/Metrics/src/Metrics/Tags/Bad.cs' 'class Bad { void M(Counter<long> c) { c.Add(1, new KeyValuePair<string, object?>("user.id", "u-1")); } }'
} $false "'user.id' is an unbounded metric dimension"

Assert-Case 'an unbounded dimension in any file that uses a Meter instrument fails' {
    param($r) Write-Source $r 'Diagnostics/Observation/src/Observation/UsesMeter.cs' 'class U { void M(Histogram<double> h) { h.Record(1, new("tenant.id", "t")); } }'
} $false "'tenant.id' is an unbounded metric dimension"

Assert-Case 'a resource attribute used as a span tag fails' {
    param($r) Write-Source $r 'Diagnostics/Tracing/src/Tracing/Activities/Bad.cs' 'class Bad { void M(Activity a) { a.SetTag("service.name", "orders"); } }'
} $false "'service.name' is a resource attribute used as a span or metric tag"

Assert-Case 'copying the service identity into tracing options fails' {
    param($r) Write-Source $r 'Diagnostics/Observation/src/Observation/Registration.cs' 'class O { void M(TracingOptions tracingOptions, ObservationIdentity identity) { tracingOptions.ServiceName = identity.ServiceName; } }'
} $false 'copies the service identity into tracing options'

Assert-Case 'a baselined violation passes' {
    param($r)
    Write-Source $r 'Diagnostics/Tracing/src/Tracing/Tags/Legacy.cs' 'class L { const string N = "service.name"; }'
    Set-Baseline $r @(@{ rule = 'R1'; file = 'Diagnostics/Tracing/src/Tracing/Tags/Legacy.cs'; literal = 'service.name'; reason = 'x' })
} $true ''

Assert-Case 'a stale baseline entry fails' {
    param($r) Set-Baseline $r @(@{ rule = 'R1'; file = 'Diagnostics/Tracing/src/Tracing/Tags/Gone.cs'; literal = 'service.name'; reason = 'x' })
} $false 'no longer exists'

Assert-Case 'a violation outside the baseline still fails when other entries are baselined' {
    param($r)
    Write-Source $r 'Diagnostics/Tracing/src/Tracing/Tags/Legacy.cs' 'class L { const string N = "service.name"; const string V = "service.version"; }'
    Set-Baseline $r @(@{ rule = 'R1'; file = 'Diagnostics/Tracing/src/Tracing/Tags/Legacy.cs'; literal = 'service.name'; reason = 'x' })
} $false "'service.version' is a resource attribute"

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Host "::error::$_" }
    throw "$($failures.Count) self-test case(s) failed."
}
Write-Host 'All telemetry policy self-tests passed.'
# The negative cases leave a non-zero $LASTEXITCODE from the child checker; CI's pwsh wrapper would report it.
exit 0
