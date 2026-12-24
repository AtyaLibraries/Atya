// <copyright file="ValidationExceptionItem.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Foundation.Guards;

namespace Atya.Errors.Exceptions.Models;

/// <summary>
/// Represents a single validation failure item used by <see cref="ValidationException"/>.
/// </summary>
/// <param name="PropertyName">The related property or logical field name.</param>
/// <param name="Message">The validation failure message.</param>
/// <param name="ErrorCode">The optional machine-readable validation error code.</param>
/// <param name="AttemptedValue">The optional attempted value that failed validation.</param>
#pragma warning disable SA1313 // Positional record parameters define PascalCase public API properties.
public sealed record ValidationExceptionItem(
    string PropertyName,
    string Message,
    string? ErrorCode = null,
    object? AttemptedValue = null)
{
    /// <summary>
    /// Creates an item after validating its fields. Prefer this over the constructor, which stays for compatibility and accepts blank
    /// or null fields.
    /// </summary>
    /// <param name="propertyName">The target property; must not be null or blank.</param>
    /// <param name="message">The message; must not be null or blank.</param>
    /// <param name="errorCode">An optional error code; when supplied it must not be blank.</param>
    /// <param name="attemptedValue">The rejected value, if it is safe to carry. It is diagnostic data and is not serialized by default.</param>
    /// <returns>The validated item.</returns>
    /// <exception cref="ArgumentException">A required field is null or blank, or <paramref name="errorCode"/> is blank.</exception>
    public static ValidationExceptionItem Create(
        string propertyName,
        string message,
        string? errorCode = null,
        object? attemptedValue = null)
    {
        if (errorCode is not null && string.IsNullOrWhiteSpace(errorCode))
        {
            throw new ArgumentException("An error code, when supplied, must not be blank.", nameof(errorCode));
        }

        return new ValidationExceptionItem(
            Guard.AgainstNullOrWhiteSpace(propertyName),
            Guard.AgainstNullOrWhiteSpace(message),
            errorCode?.Trim(),
            attemptedValue);
    }
}
#pragma warning restore SA1313
