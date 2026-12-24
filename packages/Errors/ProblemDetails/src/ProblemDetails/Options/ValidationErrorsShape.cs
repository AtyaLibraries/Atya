// <copyright file="ValidationErrorsShape.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

namespace Atya.Errors.ProblemDetails.Options;

/// <summary>
/// The wire shape of the <c>errors</c> extension member that the exception path writes for an
/// <see cref="Atya.Errors.Exceptions.ValidationException"/>.
/// </summary>
/// <remarks>
/// The Result path always writes <see cref="TargetMap"/>, the golden validation wire shape (an object keyed by target whose values are
/// arrays of <c>{ propertyName, message, errorCode }</c>). The exception path writes <see cref="Array"/> by default for compatibility;
/// the default becomes <see cref="TargetMap"/> in the next major version.
/// </remarks>
public enum ValidationErrorsShape
{
    /// <summary>
    /// A flat JSON array of validation items. This is today's exception-path output and the default until the next major version.
    /// </summary>
    Array = 0,

    /// <summary>
    /// An object keyed by property name (target) whose values are arrays of items, the same shape the Result path writes. Entries for
    /// the same property keep their order; a blank property name is keyed by the empty string.
    /// </summary>
    TargetMap = 1,
}
