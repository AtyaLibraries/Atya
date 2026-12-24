// <copyright file="ValidationErrorsShapeTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Text.Json;
using Atya.Errors.Exceptions;
using Atya.Errors.Exceptions.Models;
using Atya.Errors.ProblemDetails.Constants;
using Atya.Errors.ProblemDetails.Extensions;
using Atya.Errors.ProblemDetails.Mappings;
using Atya.Errors.ProblemDetails.Options;
using Atya.Governance.Testing.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ProblemDetails.UnitTests;

/// <summary>ATYA-052: the exception path can write the same <c>errors</c> map as the Result path, opt in, default unchanged.</summary>
public sealed class ValidationErrorsShapeTests
{
    // The validation wire golden fixture (Atya.Governance.Testing ValidationWireSchema.GoldenJson).
    private const string GoldenJson = """
        {
          "email": [
            { "propertyName": "email", "message": "Email is required.", "errorCode": "atya.contract.email_required" },
            { "propertyName": "email", "message": "Email is malformed.", "errorCode": "atya.contract.email_malformed" }
          ],
          "age": [
            { "propertyName": "age", "message": "Age must be positive.", "errorCode": "atya.contract.age_not_positive" }
          ]
        }
        """;

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static ValidationException GoldenException() => new(
        "Validation failed.",
        [
            new ValidationExceptionItem("email", "Email is required.", "atya.contract.email_required", "a@b.test"),
            new ValidationExceptionItem("email", "Email is malformed.", "atya.contract.email_malformed", "a@b.test"),
            new ValidationExceptionItem("age", "Age must be positive.", "atya.contract.age_not_positive", -1),
        ]);

    private static string ErrorsJson(AtyaProblemDetailsOptions options, ValidationException? exception = null)
    {
        var mapper = DefaultExceptionToProblemDetailsMapper.Create(options);
        var problem = mapper.Map(exception ?? GoldenException(), new DefaultHttpContext());
        return JsonSerializer.Serialize(problem.Extensions[ProblemDetailsExtensionNames.Errors], Web);
    }

    [Fact]
    public void Default_IsTheArray_AsBefore_ForwardCompatibilityNotYetFlipped()
    {
        new AtyaProblemDetailsOptions().ValidationErrorsShape.Should().Be(ValidationErrorsShape.Array);

        using var document = JsonDocument.Parse(ErrorsJson(new AtyaProblemDetailsOptions()));

        document.RootElement.ValueKind.Should().Be(JsonValueKind.Array);
        document.RootElement.GetArrayLength().Should().Be(3);
    }

    [Fact]
    public void TargetMap_MatchesTheGoldenValidationWireShape()
    {
        var json = ErrorsJson(new AtyaProblemDetailsOptions { ValidationErrorsShape = ValidationErrorsShape.TargetMap });

        JsonAssert.Equal(GoldenJson, json);
    }

    [Theory]
    [InlineData(ValidationErrorsShape.Array)]
    [InlineData(ValidationErrorsShape.TargetMap)]
    public void AttemptedValues_AreNeverWrittenByDefault_InEitherShape(ValidationErrorsShape shape)
    {
        var json = ErrorsJson(new AtyaProblemDetailsOptions { ValidationErrorsShape = shape });

        json.Should().NotContain("attemptedValue").And.NotContain("a@b.test");
    }

    [Theory]
    [InlineData(ValidationErrorsShape.Array)]
    [InlineData(ValidationErrorsShape.TargetMap)]
    public void AttemptedValues_AreWritten_OnlyWhenThePolicyIsExplicit(ValidationErrorsShape shape)
    {
        var json = ErrorsJson(new AtyaProblemDetailsOptions { ValidationErrorsShape = shape, IncludeValidationAttemptedValues = true });

        json.Should().Contain("\"attemptedValue\":\"a@b.test\"").And.Contain("\"attemptedValue\":-1");
    }

    [Fact]
    public void TargetMap_KeepsTheOrderOfEntriesOfOneTarget_AndKeysBlankNamesByTheEmptyString()
    {
        var exception = new ValidationException(
            "Validation failed.",
            [
                new ValidationExceptionItem("name", "first", "a"),
                new ValidationExceptionItem(" ", "no target", "b"),
                new ValidationExceptionItem("name", "second", "c"),
            ]);

        using var document = JsonDocument.Parse(ErrorsJson(new AtyaProblemDetailsOptions { ValidationErrorsShape = ValidationErrorsShape.TargetMap }, exception));
        var root = document.RootElement;

        root.GetProperty("name").EnumerateArray().Select(item => item.GetProperty("message").GetString()).Should().Equal("first", "second");
        root.GetProperty(string.Empty).EnumerateArray().Single().GetProperty("message").GetString().Should().Be("no target");
    }

    [Fact]
    public void TargetMap_UsesTheConfiguredExtensionMemberNames()
    {
        var options = new AtyaProblemDetailsOptions { ValidationErrorsShape = ValidationErrorsShape.TargetMap };
        options.ExtensionNames.ValidationPropertyName = "field";
        options.ExtensionNames.ValidationMessage = "text";

        using var document = JsonDocument.Parse(ErrorsJson(options));
        var first = document.RootElement.GetProperty("age").EnumerateArray().Single();

        first.GetProperty("field").GetString().Should().Be("age");
        first.GetProperty("text").GetString().Should().Be("Age must be positive.");
        first.TryGetProperty("propertyName", out _).Should().BeFalse();
    }

    [Fact]
    public void AnUndefinedShape_IsRejectedByOptionsValidation()
    {
        var services = new ServiceCollection();
        services.AddAtyaProblemDetails(options => options.ValidationErrorsShape = (ValidationErrorsShape)42);
        using var provider = services.BuildServiceProvider();

        var act = () => provider.GetRequiredService<IOptions<AtyaProblemDetailsOptions>>().Value;

        act.Should().Throw<OptionsValidationException>().WithMessage("*ValidationErrorsShape*");
    }

    [Theory]
    [InlineData(ValidationErrorsShape.Array, JsonValueKind.Array)]
    [InlineData(ValidationErrorsShape.TargetMap, JsonValueKind.Object)]
    public async Task Pipeline_WritesTheConfiguredShape_OnTheWire(ValidationErrorsShape shape, JsonValueKind expected)
    {
        using var host = await new HostBuilder()
            .ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services => services.AddAtyaProblemDetails(options => options.ValidationErrorsShape = shape));
                web.Configure(app =>
                {
                    app.UseAtyaProblemDetails();
                    app.Run(_ => throw GoldenException());
                });
            })
            .StartAsync(TestContext.Current.CancellationToken);

        using var response = await host.GetTestClient().GetAsync("/", TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        ((int)response.StatusCode).Should().Be(400);
        document.RootElement.GetProperty("errors").ValueKind.Should().Be(expected);
        if (shape == ValidationErrorsShape.TargetMap)
        {
            JsonAssert.Equal(GoldenJson, document.RootElement.GetProperty("errors").GetRawText());
        }
    }
}
