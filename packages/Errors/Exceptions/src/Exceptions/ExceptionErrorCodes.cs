// <copyright file="ExceptionErrorCodes.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

namespace Atya.Errors.Exceptions;

/// <summary>
/// The default error code of every taxonomy exception. The values are public API: the code is part of the wire contract
/// (ProblemDetails extension <c>errorCode</c>) and consumers match on it, so a value never changes within a major version.
/// An explicit <c>errorCode</c> argument always overrides the default.
/// </summary>
/// <remarks>
/// The table below is asserted by the package tests, one row per exception type.
/// <list type="table">
/// <listheader><term>Exception</term><description>Default code</description></listheader>
/// <item><term><see cref="BusinessRuleViolationException"/></term><description><see cref="BusinessRuleViolation"/></description></item>
/// <item><term><see cref="ConcurrencyException"/></term><description><see cref="ConcurrencyConflict"/></description></item>
/// <item><term><see cref="ConflictException"/></term><description><see cref="Conflict"/></description></item>
/// <item><term><see cref="ForbiddenException"/></term><description><see cref="Forbidden"/></description></item>
/// <item><term><see cref="InfrastructureException"/></term><description><see cref="InfrastructureFailure"/></description></item>
/// <item><term><see cref="NotFoundException"/></term><description><see cref="NotFound"/></description></item>
/// <item><term><see cref="UnauthorizedException"/></term><description><see cref="Unauthorized"/></description></item>
/// <item><term><see cref="ValidationException"/></term><description><see cref="ValidationFailed"/></description></item>
/// </list>
/// </remarks>
public static class ExceptionErrorCodes
{
    /// <summary>Default code of <see cref="BusinessRuleViolationException"/>.</summary>
    public const string BusinessRuleViolation = "business.rule_violation";

    /// <summary>Default code of <see cref="ConcurrencyException"/>.</summary>
    public const string ConcurrencyConflict = "resource.concurrency_conflict";

    /// <summary>Default code of <see cref="ConflictException"/>.</summary>
    public const string Conflict = "resource.conflict";

    /// <summary>Default code of <see cref="ForbiddenException"/>.</summary>
    public const string Forbidden = "auth.forbidden";

    /// <summary>Default code of <see cref="InfrastructureException"/>.</summary>
    public const string InfrastructureFailure = "infrastructure.failure";

    /// <summary>Default code of <see cref="NotFoundException"/>.</summary>
    public const string NotFound = "resource.not_found";

    /// <summary>Default code of <see cref="UnauthorizedException"/>.</summary>
    public const string Unauthorized = "auth.unauthorized";

    /// <summary>Default code of <see cref="ValidationException"/>.</summary>
    public const string ValidationFailed = "validation.failed";
}
