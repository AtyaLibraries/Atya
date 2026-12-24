// <copyright file="ExceptionErrorCodesTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Reflection;
using Atya.Errors.Exceptions;
using Atya.Errors.Exceptions.Models;

namespace Exceptions.UnitTests;

public sealed class ExceptionErrorCodesTests
{
    private static readonly (Type Type, Func<AtyaException> Default, string Constant, string StableValue)[] s_table =
    [
        (typeof(BusinessRuleViolationException), () => new BusinessRuleViolationException("Failed."), ExceptionErrorCodes.BusinessRuleViolation, "business.rule_violation"),
        (typeof(ConcurrencyException), () => new ConcurrencyException("Failed."), ExceptionErrorCodes.ConcurrencyConflict, "resource.concurrency_conflict"),
        (typeof(ConflictException), () => new ConflictException("Failed."), ExceptionErrorCodes.Conflict, "resource.conflict"),
        (typeof(ForbiddenException), () => new ForbiddenException("Failed."), ExceptionErrorCodes.Forbidden, "auth.forbidden"),
        (typeof(InfrastructureException), () => new InfrastructureException("Failed."), ExceptionErrorCodes.InfrastructureFailure, "infrastructure.failure"),
        (typeof(NotFoundException), () => new NotFoundException("Failed."), ExceptionErrorCodes.NotFound, "resource.not_found"),
        (typeof(UnauthorizedException), () => new UnauthorizedException("Failed."), ExceptionErrorCodes.Unauthorized, "auth.unauthorized"),
        (typeof(ValidationException), () => new ValidationException("Failed.", [new ValidationExceptionItem("P", "m")]), ExceptionErrorCodes.ValidationFailed, "validation.failed"),
    ];

    [Fact]
    public void TheDocumentedTable_IsTheStableValue_AndIsWhatEveryExceptionUsesByDefault()
    {
        foreach (var (type, create, constant, stableValue) in s_table)
        {
            constant.Should().Be(stableValue, "default codes are API and never change within a major version ({0})", type.Name);
            create().ErrorCode.Should().Be(constant, type.Name);
        }
    }

    [Fact]
    public void EveryTaxonomyExceptionHasExactlyOneRowInTheTable()
    {
        var taxonomy = typeof(AtyaException).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, IsPublic: true } && typeof(AtyaException).IsAssignableFrom(type))
            .ToList();

        s_table.Select(row => row.Type).Should().BeEquivalentTo(taxonomy);
    }

    [Fact]
    public void TheConstants_AreNotBlank_AreUnique_AndMatchTheTable()
    {
        var values = typeof(ExceptionErrorCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        values.Should().OnlyContain(value => !string.IsNullOrWhiteSpace(value));
        values.Should().OnlyHaveUniqueItems();
        values.Should().BeEquivalentTo(s_table.Select(row => row.Constant));
    }

    [Fact]
    public void AnExplicitCode_OverridesTheDefault_AndABlankOneFallsBackToNull()
    {
        new NotFoundException("Missing.", "customer.not_found").ErrorCode.Should().Be("customer.not_found");
        new NotFoundException("Missing.", errorCode: null).ErrorCode.Should().BeNull();
        new NotFoundException("Missing.", errorCode: "  ").ErrorCode.Should().BeNull();
    }
}
