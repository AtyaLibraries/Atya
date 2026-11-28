using System.Text.Json;
using Atya.Errors.Exceptions;
using Atya.Errors.Exceptions.Models;
using Atya.Foundation.Results;
using Atya.Governance.Testing.Contracts;
using Atya.Http.Client;
using Atya.Web.Middleware.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using AtyaResult = Atya.Foundation.Results.Result;

namespace Atya.Governance.Testing.UnitTests;

/// <summary>
/// Cross-package contract: a real Atya server (Web.Middleware + ProblemDetails) observed through a real
/// <see cref="AtyaHttpClient"/>, against the golden fixture <see cref="ValidationWireSchema.GoldenJson"/>.
/// </summary>
public sealed class ValidationWireContractTests
{
    private static readonly (string Target, string Code, string Message)[] s_expected =
    [
        ("email", "atya.contract.email_required", "Email is required."),
        ("email", "atya.contract.email_malformed", "Email is malformed."),
        ("age", "atya.contract.age_not_positive", "Age must be positive."),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ValidationWireContract_Result_Path_Matches_The_Golden_Fixture_And_The_Client_Rebuilds_Details()
    {
        using var host = await StartAsync();

        var (body, result) = await CallAsync(host, "/result");

        ValidationWireSchema.AssertConforms(body);
        AssertDetails(result);
    }

    [Fact]
    public void ValidationWireContract_Negative_Control_Fails_When_A_Producer_Diverges()
    {
        var diverged = """{"errors":{"email":[{"propertyName":"email","message":"Email is required.","errorCode":"atya.contract.other"}]}}""";
        var missing = """{"title":"x"}""";

        var divergedAct = () => ValidationWireSchema.AssertConforms(diverged);
        var missingAct = () => ValidationWireSchema.AssertConforms(missing);

        divergedAct.Should().Throw<InvalidOperationException>();
        missingAct.Should().Throw<InvalidOperationException>();
    }

    // CHARACTERIZATION of today's behaviour. The exception producer writes a JSON array under "errors", which does
    // not match the golden object map; the client happens to tolerate both shapes. ATYA-052 (Deferred) migrates the
    // exception producer to the one validation schema. When it lands, the wire assertions below MUST flip to
    // AssertConforms(body) and this test must be renamed to *_Matches_The_Golden_Fixture.
    [Fact]
    public async Task ValidationWireContract_Exception_Path_Today_Writes_An_Array_That_Does_Not_Match_The_Fixture_ATYA_052()
    {
        using var host = await StartAsync();

        var (body, result) = await CallAsync(host, "/exception");

        var conforms = () => ValidationWireSchema.AssertConforms(body);
        conforms.Should().Throw<InvalidOperationException>();
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("errors").ValueKind.Should().Be(JsonValueKind.Array);

        // The client tolerates the array shape, so today the rebuilt details are identical in count, targets and codes.
        AssertDetails(result);
    }

    private static void AssertDetails(AtyaResult result)
    {
        result.IsFailure.Should().BeTrue();
        result.Error.Details.Should().HaveCount(s_expected.Length);
        result.Error.Details.Select(d => (d.Target, d.Code, d.Message)).Should().BeEquivalentTo(s_expected);
        result.Error.Details.Should().OnlyContain(d => d.Kind == ErrorKind.Validation);
    }

    private static async Task<(string Body, AtyaResult Result)> CallAsync(IHost host, string path)
    {
        var http = host.GetTestClient();
        using var raw = await http.GetAsync(path, Ct);
        ((int)raw.StatusCode).Should().BeInRange(400, 499);
        var body = await raw.Content.ReadAsStringAsync(Ct);

        var client = new AtyaHttpClient(http, Options.Create(new AtyaHttpClientOptions()), NullLogger<AtyaHttpClient>.Instance);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        return (body, await client.SendAsync(request, Ct));
    }

    private static async Task<IHost> StartAsync()
    {
        var host = new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services => services.AddAtyaWebMiddleware());
                web.Configure(app =>
                {
                    app.UseAtyaWebMiddleware();
                    app.Run(context => context.Request.Path.Value switch
                    {
                        "/result" => ResultFailure().ToHttpResult(context).ExecuteAsync(context),
                        _ => throw new ValidationException(
                            "Validation failed.",
                            [
                                new ValidationExceptionItem("email", "Email is required.", "atya.contract.email_required"),
                                new ValidationExceptionItem("email", "Email is malformed.", "atya.contract.email_malformed"),
                                new ValidationExceptionItem("age", "Age must be positive.", "atya.contract.age_not_positive"),
                            ]),
                    });
                });
            })
            .Build();
        await host.StartAsync(Ct);
        return host;
    }

    private static AtyaResult ResultFailure()
    {
        return AtyaResult.Failure(new Error(
            "atya.contract.validation_failed",
            "Validation failed.",
            target: null,
            // The parent is deliberately not validation-kind: a validation-kind parent is itself emitted as an
            // entry under the empty target, which is not part of the golden shape.
            details: s_expected
                .Select(e => new Error(e.Code, e.Message, e.Target, kind: ErrorKind.Validation))
                .ToArray(),
            kind: ErrorKind.Failure));
    }
}
