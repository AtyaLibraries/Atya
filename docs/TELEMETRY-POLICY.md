# Telemetry policy

The conventions that the Diagnostics packages (`Logging`, `Metrics`, `Tracing`, `Observation`, `OpenTelemetry`) follow, and the checks that enforce what can be enforced. The packages document these conventions themselves; there is no separate constants package.

## 1. Identity lives at the resource layer

- `Atya.Diagnostics.Observation` owns the service identity: `ObservationIdentity` (service name and version, ActivitySource name, Meter name), normalized and validated once.
- `Atya.Diagnostics.OpenTelemetry` projects that identity into the OpenTelemetry **resource** (`service.name`, `service.version`) and adds only resource enrichment: namespace, instance id, deployment environment and custom resource attributes. It cannot override the identity.
- A resource attribute (`service.*`, `deployment.*`, `host.*`, `telemetry.sdk.*`, `cloud.*`, `k8s.*`, `process.runtime*`) is never repeated as a span tag or a metric dimension. The resource already travels with every signal; repeating it only costs bytes and, on metrics, series.
- Observation and OpenTelemetry never copy the identity into `TracingOptions.ServiceName` or `ServiceVersion` (that would stamp every span). Those two options remain only as an opt-in compatibility surface of `Diagnostics.Tracing`.

## 2. Names

- The ActivitySource and the Meter default to the service name (`ObservationOptions.ActivitySourceName`, `MeterName`); set them explicitly only to separate libraries inside one service.
- Attribute and dimension keys are lower-case, dot-separated (`error.type`, `dependency.system`), and follow the current OpenTelemetry semantic conventions where one exists. Do not invent a key for something a convention already names.
- Instrument names are lower-case and dot-separated with a unit (`orders.placed`, unit `{order}`); no service name prefix, because the Meter and the resource already carry it.

## 3. Cardinality classification

Every metric dimension is classified before it is used. The classification is about **metrics**; spans and logs may carry identifiers, subject to the privacy rule in section 5.

| Class | Meaning | Examples | On metrics |
|---|---|---|---|
| **S** safe | a small closed set decided by code | `operation`, `outcome`, `status`, `error.type`, `dependency.system`, `message.type`, `entity.type` | allowed |
| **C** conditional | bounded in practice, but the bound is the caller's | a route template, a region, a customer tier | allowed if the bound is stated and at most about 100 values |
| **F** forbidden | unbounded or per request | `user.id`, `tenant.id`, `entity.id`, `session.id`, `request.id`, `correlation.id`, `trace.id`, `url.full`, `client.address`, `db.query.text`, `exception.message`, e-mail addresses | never |

Budget: a metric instrument carries at most five dimensions, and the product of their value counts stays small. Hashing or bucketing a class F value (for example, a tenant tier instead of a tenant id) is a deliberate caller decision; there is no shipped helper for it yet.

## 4. Log scopes, event ids and messaging

- Event ids come from `LoggingEventIds` (ranges of 100 by area: 1000 operation lifecycle, 1100 validation, 1200 retry, 1300 dependency, 1400 resource, 1500 unexpected). A new area takes the next free hundred and a name that is unique in the package.
- Log scope keys follow the same key rules as section 2; scopes carry correlation and operation context, not secrets.
- Messaging telemetry follows the OpenTelemetry messaging semantic conventions when a transport adapter exists. No transport adapter is shipped yet, so there is nothing to enforce.

## 5. Privacy

No credentials, tokens, connection strings, full SQL text or personal data in resource attributes, tags, scopes or event messages. SQL text capture stays off by default.

## What CI enforces

`eng/Test-TelemetryPolicy.ps1` scans `packages/Diagnostics/*/src` on every pull request (job `telemetry policy`) and fails on:

- **M1**: a class F string literal in a metrics context (`Diagnostics.Metrics`, or any file that uses `Counter`, `Histogram`, `TagList` and similar);
- **R1**: a resource attribute prefix used as a tag, outside the one resource-layer file (`OpenTelemetry/.../ResourceBuilderFactory.cs`);
- **I1**: Observation or OpenTelemetry assigning the identity to tracing options.

`eng/telemetry-policy.json` holds the lists and the **known violations** that exist today, each with its reason. A baseline entry must still match: when the code is fixed, the stale entry fails the build until it is removed, so the baseline only ever shrinks. Today's entries are the public `MetricTags.TenantId`, `UserId` and `EntityId` helpers (tracked by ATYA-070, Metrics cardinality defaults) and the opt-in `service.name` and `service.version` span tags in `Diagnostics.Tracing`. `eng/Test-TelemetryPolicy.SelfTest.ps1` seeds each violation in a throw-away tree and asserts the check fails.

Not enforced by the lint, and reviewed instead: the dimension budget, class C bounds, naming, and the privacy rule.
