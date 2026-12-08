# Atya reference applications

Two small golden applications that compose the **published** Atya packages the way an adopter would, plus the readiness
gate that proves they keep composing. This is a *reference composition, not a template*: templates come from ATYA-079,
which builds from these compositions.

| Application | Shows | Entry point |
|---|---|---|
| `src/Atya.Reference.Api` ("Orders") | validation as `Result`s, idempotent commands, paging, RFC 9457 errors with 5xx redaction, correlation, health, telemetry | [`ReferenceApi.cs`](src/Atya.Reference.Api/ReferenceApi.cs) |
| `src/Atya.Reference.Worker` ("Fulfilment") | periodic poller, outbox, relay, in-process bus, idempotent handler, Http.Client to the API | [`ReferenceWorker.cs`](src/Atya.Reference.Worker/ReferenceWorker.cs) |
| `tests/Atya.Reference.Tests` | the scenarios A1-A9 and W1-W5 below, run against both applications | |

Both applications use in-memory stores, which are single-process by design: the worker owns the outbox and its idempotency
store, the API owns its own. They use none of the Deferred packages and no durable provider (ATYA-153).

## Why this lives outside `packages/`

- The applications use **package references**, never project references, and consume the versions an adopter can install
  today. They sit in `reference/`, outside `Atya.slnx`, with their own solution (`Atya.Reference.slnx`) and their own
  `Directory.Packages.props`, so the library pipeline is untouched.
- They are never packed: they are not in `Atya.slnx`; every project sets `<IsPackable>false</IsPackable>`; and
  `eng/Test-ReferenceComposition.ps1` fails if the pack artifact contains an `Atya.Reference.*` package.
- They use the Microsoft SDKs (`Microsoft.NET.Sdk.Web` and `.Worker`), not `Atya.Build.Sdk`, which is the library
  packaging SDK. They share the root `global.json`, build with warnings as errors and keep a `packages.lock.json` per project.
- There is no `nuget.config`. The candidate leg passes its sources on the command line.

## Composed packages

Every row is a package the projects reference. The table is checked against the project files by
`eng/Test-ReferenceComposition.ps1`, so adding a reference without a row fails the gate.

| Package | API | Worker | Exercised by |
|---|---|---|---|
| `Atya.Web.Middleware` | yes | | exception and Result mapping at the edge, correlation boundary |
| `Atya.Errors.ProblemDetails` | yes | | RFC 9457 bodies, 5xx redaction |
| `Atya.Errors.Validation` | yes | | request validation as failure `Result`s |
| `Atya.Errors.Exceptions` | yes | | taxonomy exceptions on the exception path |
| `Atya.Foundation.Results` | yes | yes | every handler returns `Result` / `Result<T>` |
| `Atya.Foundation.Guards` | yes | yes | domain constructors |
| `Atya.Foundation.Primitives` | yes | | strongly typed order id |
| `Atya.Foundation.Serialization` | yes | yes | one `JsonSerializerOptions` for HTTP and messages |
| `Atya.Application.Mediator` | yes | | endpoint to handler dispatch (no pipeline behaviours) |
| `Atya.Application.Idempotency` | yes | yes | `Idempotency-Key` on POST (API); dedupe by `MessageId` (worker) |
| `Atya.Data.Pagination` | yes | | `GET /orders` paging |
| `Atya.Web.HealthChecks` | yes | yes | `/health/live`, `/health/ready` (API); health check service (worker) |
| `Atya.Diagnostics.OpenTelemetry` | yes | yes | tracing and metrics wiring |
| `Atya.Diagnostics.Tracing` | yes | yes | correlation policy and activities |
| `Atya.Diagnostics.Logging` | yes | yes | structured logging, correlation scope |
| `Atya.Diagnostics.Metrics` | yes | yes | bounded-tag counters |
| `Atya.Diagnostics.Observation` | yes | yes | operation observation around handlers and jobs |
| `Atya.Http.Client` | | yes | worker to API calls, ProblemDetails to `Result` |
| `Atya.Hosting.BackgroundServices` | | yes | periodic poller and relay host, validated per-worker options |
| `Atya.Messaging.Abstractions` | | yes | envelopes, publisher and consumer contracts |
| `Atya.Messaging.InMemory` | | yes | the in-process bus |
| `Atya.Messaging.Outbox` | | yes | in-memory outbox store, `OutboxRelay`, contract registry `orders.accepted@1` |
| `Atya.Governance.Testing` | | | test only: `ValidationWireSchema` for the validation wire contract |

## Not composed

Every packable library in `packages/` is either in the table above or here with its reason. The evidence run checks this.

| Package | Reason |
|---|---|
| `Atya.Foundation.Abstractions` | transitive only |
| `Atya.Governance.CodeQuality` | a library analyzer pack, under overhaul in ATYA-025 (Deferred); adopting it in application code is not a documented scenario |
| `Atya.Application.Idempotency.PostgreSql` | durable provider adapter; the reference uses the in-memory store (ATYA-153 owns the durable story) |
| `Atya.Messaging.Outbox.PostgreSql` | durable provider adapter; the reference uses the in-memory store (ATYA-153 owns the durable story) |
| `Atya.Build.Sdk` | build tool, not a runtime library |
| `Atya.Tooling.Cli` | maintainer tool, not a runtime library |

## Scenarios

`tests/Atya.Reference.Tests` runs the API in-process (`ReferenceApi.Create` on a `TestServer`) and the worker as a real
`IHost` whose HTTP client talks to it. Endpoints that exist only to provoke failures are added by the test host through
the `configurePipeline` extension point; the golden application never ships them. Waiting is bounded polling, never a
fixed sleep.

| # | Scenario | Asserts |
|---|---|---|
| A1 | create, replay the same `Idempotency-Key`, same key with a different body | `201`; the replay returns an identical body and the handler ran once; a different payload gives `409` with `payload_mismatch` |
| A2 | validation as a failure `Result` | the `errors` member conforms to `ValidationWireSchema`; the Atya `Http.Client` rebuilds every detail; an invalid `POST /orders` body reaches the client with every field error |
| A3 | validation as a thrown `ValidationException` | the Atya `Http.Client` rebuilds every detail with the same targets and codes (full client round trip) |
| A4 | 5xx secrecy | a thrown exception and an `Unexpected` failure give `500`; no message text, secret, exception type or stack in the body; the trace and correlation ids are present; no secret in logs below Error |
| A5 | not found | `404` with the stable `type` and `errorCode` |
| A6 | client cancellation | the handler's token is cancelled and no Error-level log is written |
| A7 | health | live and ready return minimal bodies; flipping the application check makes ready `503`, still minimal, while live stays `200` |
| A8 | correlation | an inbound valid id is honoured and echoed (also in the ProblemDetails body and the log scope); an oversized id is replaced; the worker's call carries its id and the API echoes it |
| A9 | telemetry | server spans use the route template; the worker's client span is the parent of the API's server span; Atya metrics carry bounded tags only |
| W1 | worker end to end | placed order, poll, outbox, relay, bus, handler, fulfil; the order is `fulfilled` and the outbox row is `Published` exactly once |
| W2 | duplicate delivery | the envelope is delivered twice; the fulfil side effect happens once (worker and API idempotency) |
| W3 | poison message | the relay retries with backoff, the row is `Failed` after `MaxAttempts`, and the worker stays healthy |
| W4 | lifecycle | invalid per-worker options fail host start with a clear error; `StopAsync` stops both periodic services with no unobserved exceptions |
| W5 | downstream failure | the API answering `503` becomes an `Unavailable` failure `Result`; the worker retries and recovers without crashing |

### Observations recorded while building the scenarios

- `ValidationResult.ToResult()` produces a validation-kind parent error, and the wire carries that parent as one extra
  targetless entry (key `""`) next to the field entries. Every field error is present and the golden shape's entries are
  unchanged; the golden fixture endpoint uses a non-validation parent so that the `errors` member is exactly the fixture.
- A `Failure`-kind parent maps to `422`; a `Validation`-kind parent maps to `400`.
- The client span in A9 needs real loopback HTTP: `HttpClient`'s own diagnostics, which the OpenTelemetry `HttpClient`
  instrumentation listens to, are bypassed by an in-process handler. A9 therefore runs the API on Kestrel and
  loopback; the other scenarios run on `TestServer`.

## The readiness gate

- **Published leg (blocking)**: the `reference` job in [`ci.yml`](../.github/workflows/ci.yml) restores the reference
  solution in locked mode from nuget.org, builds with warnings as errors (including NU1605, NU1608 and NU1107), runs the
  scenarios, and runs `eng/Test-ReferenceComposition.ps1 -Fast`.
- **Candidate leg (advisory)**: the `reference-candidate` job restores against the packages packed from `main`
  (`eng/New-CandidateVersions.ps1`), builds and tests. It is `continue-on-error` because a deliberate breaking major cannot
  compile against the published and candidate sets at once; it makes the break visible so the reference moves in the same
  release wave.
- **Evidence run**: [`reference-gate.yml`](../.github/workflows/reference-gate.yml), dispatchable and weekly. It runs the
  published leg and then the checks that must not turn `main` red when a release lands: currency (every pin is the latest
  stable), coverage (this README against `packages/`), and provenance (`eng/Test-ReferenceProvenance.ps1`: the nuget.org
  signature, the nuspec repository and commit, and the release tag that points at that commit). It uploads the
  `reference-gate-report` artifact (Markdown and JSON), which is the evidence attached to Atya.Roadmap#32.

Renovate proposes a bump after every release; that pull request is itself a gate run on the new version.

## Running locally

```powershell
dotnet restore reference/Atya.Reference.slnx --locked-mode
dotnet test reference/tests/Atya.Reference.Tests/Atya.Reference.Tests.csproj -c Release
pwsh reference/eng/Test-ReferenceComposition.ps1 -Fast
```
