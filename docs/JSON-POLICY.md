# JSON policy: Atya.Foundation.Serialization and the four Web-option sites

`Atya.Foundation.Serialization` owns the fleet's *general* JSON policy (`JsonSerializerConfiguration`): camelCase property names, dictionary keys untouched (the fix of Atya#43), case-insensitive reading, nulls omitted when writing, and enums written as camelCase strings. Messaging.Outbox uses it for message payloads.

Four sites build their own `JsonSerializerDefaults.Web` options on purpose. ATYA-137 evaluated adopting the shared policy at each one by serializing representative payloads with both option sets, and **every site would change its wire format or its reading tolerance, so none was changed and no new dependency edge was added**.

| Site | What the shared policy would change |
|---|---|
| `AtyaProblemDetailsExceptionHandler` (ProblemDetails) | a null `errorCode` in the `errors` entries would be omitted (`"errorCode":null` today); an enum extension value would become a string (`1` today) |
| `AtyaHealthCheckResponseWriter` (HealthChecks), detailed payload | a missing `description` or `exception` would be omitted (an explicit `null` today, as the README shows). The minimal payload `{"status":"Healthy"}` is identical under both |
| `AtyaHttpClientOptions.JsonSerializerOptions` (Http.Client) | request bodies would omit nulls and write enums as strings; responses would stop accepting numbers sent as strings (`"id":"7"`) |
| `ProblemErrorMapper` (Http.Client, reading only) | numbers sent as strings (`"status":"400"`) would stop being read, which weakens tolerance for non-Atya servers |

These are pinned by characterization tests in each package (`TryHandleAsync_Fallback_Keeps_Explicit_Nulls_And_Numeric_Enums_On_The_Wire`, `WriteDetailedJsonAsync_Should_Keep_Explicit_Nulls_For_Missing_Description_And_Exception`, `DefaultJsonOptions_KeepExplicitNulls_NumericEnums_AndTolerantNumberReading`), so a later adoption has to be a deliberate wire change.

## Revisiting

A site can adopt the shared policy only in a major version of its package (nulls and enums are part of the wire contract), or behind an option that defaults to today's behaviour. The Admin product family, a new adopter with no legacy wire format, may use `JsonSerializerConfiguration` directly.
