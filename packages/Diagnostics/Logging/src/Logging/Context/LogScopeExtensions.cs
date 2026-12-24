// <copyright file="LogScopeExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using Atya.Diagnostics.Logging.Internal;

namespace Atya.Diagnostics.Logging.Context;

/// <summary>
/// Provides helpers for starting structured logging scopes.
/// </summary>
/// <remarks>
/// Every helper builds its scope state through an <see cref="ILogScopeStateFactory"/>. The overloads without a factory
/// use <see cref="DefaultLogScopeStateFactory.Instance"/>. A logger carries no service provider, so to use the factory
/// registered by <c>AddAtyaLogging</c> (or a replacement registered in dependency injection), inject
/// <see cref="ILogScopeStateFactory"/> and pass it to the overload that takes one.
/// </remarks>
public static class LogScopeExtensions
{
    /// <summary>
    /// Begins a scope from the provided name/value tuples.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="properties">The structured properties to include in the scope.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginPropertyScope(this ILogger logger, params (string Name, object? Value)[] properties)
    {
        return logger.BeginPropertyScope(DefaultLogScopeStateFactory.Instance, properties);
    }

    /// <summary>
    /// Begins a scope from the provided name/value tuples, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="properties">The structured properties to include in the scope.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginPropertyScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, params (string Name, object? Value)[] properties)
    {
        logger = Guard.AgainstNull(logger);
        scopeStateFactory = Guard.AgainstNull(scopeStateFactory);
        properties = Guard.AgainstNull(properties);

        var keyValuePairs = new KeyValuePair<string, object?>[properties.Length];
        for (int index = 0; index < properties.Length; index++)
        {
            keyValuePairs[index] = new KeyValuePair<string, object?>(properties[index].Name, properties[index].Value);
        }

        return Begin(logger, scopeStateFactory, keyValuePairs);
    }

    /// <summary>
    /// Begins a scope from the provided structured properties.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="properties">The structured properties to include in the scope.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginPropertyScope(this ILogger logger, IEnumerable<KeyValuePair<string, object?>> properties)
    {
        return logger.BeginPropertyScope(DefaultLogScopeStateFactory.Instance, properties);
    }

    /// <summary>
    /// Begins a scope from the provided structured properties, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="properties">The structured properties to include in the scope.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginPropertyScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, IEnumerable<KeyValuePair<string, object?>> properties)
    {
        logger = Guard.AgainstNull(logger);
        scopeStateFactory = Guard.AgainstNull(scopeStateFactory);
        properties = Guard.AgainstNull(properties);

        return Begin(logger, scopeStateFactory, properties);
    }

    /// <summary>
    /// Begins a scope from the provided structured properties.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="properties">The structured properties to include in the scope.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginPropertyScope(this ILogger logger, IReadOnlyCollection<LogContextProperty> properties)
    {
        return logger.BeginPropertyScope(DefaultLogScopeStateFactory.Instance, properties);
    }

    /// <summary>
    /// Begins a scope from the provided structured properties, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="properties">The structured properties to include in the scope.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginPropertyScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, IReadOnlyCollection<LogContextProperty> properties)
    {
        logger = Guard.AgainstNull(logger);
        scopeStateFactory = Guard.AgainstNull(scopeStateFactory);
        properties = Guard.AgainstNull(properties);

        return Begin(logger, scopeStateFactory, properties.Select(static property => property.ToKeyValuePair()));
    }

    /// <summary>
    /// Begins a scope with a correlation identifier.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="correlationId">The correlation identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginCorrelationScope(this ILogger logger, string correlationId)
    {
        return logger.BeginCorrelationScope(DefaultLogScopeStateFactory.Instance, correlationId);
    }

    /// <summary>
    /// Begins a scope with a correlation identifier, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="correlationId">The correlation identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginCorrelationScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, string correlationId)
    {
        return BeginRequiredPropertyScope(
            logger,
            scopeStateFactory,
            KnownLogPropertyNames.CorrelationId,
            correlationId,
            nameof(correlationId));
    }

    /// <summary>
    /// Begins a scope with a request identifier.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="requestId">The request identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginRequestScope(this ILogger logger, string requestId)
    {
        return logger.BeginRequestScope(DefaultLogScopeStateFactory.Instance, requestId);
    }

    /// <summary>
    /// Begins a scope with a request identifier, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="requestId">The request identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginRequestScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, string requestId)
    {
        return BeginRequiredPropertyScope(
            logger,
            scopeStateFactory,
            KnownLogPropertyNames.RequestId,
            requestId,
            nameof(requestId));
    }

    /// <summary>
    /// Begins a scope with a distributed trace identifier.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="traceId">The distributed trace identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginTraceScope(this ILogger logger, string traceId)
    {
        return logger.BeginTraceScope(DefaultLogScopeStateFactory.Instance, traceId);
    }

    /// <summary>
    /// Begins a scope with a distributed trace identifier, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="traceId">The distributed trace identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginTraceScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, string traceId)
    {
        return BeginRequiredPropertyScope(
            logger,
            scopeStateFactory,
            KnownLogPropertyNames.TraceId,
            traceId,
            nameof(traceId));
    }

    /// <summary>
    /// Begins a scope with a user identifier.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="userId">The user identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginUserScope(this ILogger logger, string userId)
    {
        return logger.BeginUserScope(DefaultLogScopeStateFactory.Instance, userId);
    }

    /// <summary>
    /// Begins a scope with a user identifier, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="userId">The user identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginUserScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, string userId)
    {
        return BeginRequiredPropertyScope(
            logger,
            scopeStateFactory,
            KnownLogPropertyNames.UserId,
            userId,
            nameof(userId));
    }

    /// <summary>
    /// Begins a scope with a tenant identifier.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginTenantScope(this ILogger logger, string tenantId)
    {
        return logger.BeginTenantScope(DefaultLogScopeStateFactory.Instance, tenantId);
    }

    /// <summary>
    /// Begins a scope with a tenant identifier, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginTenantScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, string tenantId)
    {
        return BeginRequiredPropertyScope(
            logger,
            scopeStateFactory,
            KnownLogPropertyNames.TenantId,
            tenantId,
            nameof(tenantId));
    }

    /// <summary>
    /// Begins a scope with operation metadata and optional correlation identifier.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="operationName">The operation name.</param>
    /// <param name="correlationId">The optional correlation identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginOperationScope(this ILogger logger, string operationName, string? correlationId = null)
    {
        return logger.BeginOperationScope(DefaultLogScopeStateFactory.Instance, operationName, correlationId);
    }

    /// <summary>
    /// Begins a scope with operation metadata and optional correlation identifier, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="operationName">The operation name.</param>
    /// <param name="correlationId">The optional correlation identifier.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginOperationScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, string operationName, string? correlationId = null)
    {
        logger = Guard.AgainstNull(logger);
        scopeStateFactory = Guard.AgainstNull(scopeStateFactory);
        operationName = Guard.AgainstNullOrWhiteSpace(operationName);

        if (correlationId is null)
        {
            return Begin(logger, scopeStateFactory, [new KeyValuePair<string, object?>(KnownLogPropertyNames.OperationName, operationName)]);
        }

        correlationId = Guard.AgainstNullOrWhiteSpace(correlationId, nameof(correlationId));
        return Begin(
            logger,
            scopeStateFactory,
            [
                new KeyValuePair<string, object?>(KnownLogPropertyNames.OperationName, operationName),
                new KeyValuePair<string, object?>(KnownLogPropertyNames.CorrelationId, correlationId)
            ]);
    }

    /// <summary>
    /// Begins a scope with entity metadata and optional operation name.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="entityType">The entity type.</param>
    /// <param name="entityId">The entity identifier.</param>
    /// <param name="operationName">The optional operation name.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginEntityScope(this ILogger logger, string entityType, object? entityId, string? operationName = null)
    {
        return logger.BeginEntityScope(DefaultLogScopeStateFactory.Instance, entityType, entityId, operationName);
    }

    /// <summary>
    /// Begins a scope with entity metadata and optional operation name, building its state with the supplied factory.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="scopeStateFactory">The factory that builds the scope state, normally the registered <see cref="ILogScopeStateFactory"/>.</param>
    /// <param name="entityType">The entity type.</param>
    /// <param name="entityId">The entity identifier.</param>
    /// <param name="operationName">The optional operation name.</param>
    /// <returns>An <see cref="IDisposable"/> that ends the scope on dispose.</returns>
    public static IDisposable BeginEntityScope(this ILogger logger, ILogScopeStateFactory scopeStateFactory, string entityType, object? entityId, string? operationName = null)
    {
        logger = Guard.AgainstNull(logger);
        scopeStateFactory = Guard.AgainstNull(scopeStateFactory);
        entityType = Guard.AgainstNullOrWhiteSpace(entityType);

        if (operationName is not null)
        {
            operationName = Guard.AgainstNullOrWhiteSpace(operationName, nameof(operationName));
        }

        KeyValuePair<string, object?>[] properties = operationName is null
            ?
            [
                new KeyValuePair<string, object?>(KnownLogPropertyNames.EntityType, entityType),
                new KeyValuePair<string, object?>(KnownLogPropertyNames.EntityId, entityId)
            ]
            :
            [
                new KeyValuePair<string, object?>(KnownLogPropertyNames.EntityType, entityType),
                new KeyValuePair<string, object?>(KnownLogPropertyNames.EntityId, entityId),
                new KeyValuePair<string, object?>(KnownLogPropertyNames.OperationName, operationName)
            ];

        return Begin(logger, scopeStateFactory, properties);
    }

    private static IDisposable BeginRequiredPropertyScope(
        ILogger logger,
        ILogScopeStateFactory scopeStateFactory,
        string propertyName,
        string value,
        string parameterName)
    {
        logger = Guard.AgainstNull(logger);
        scopeStateFactory = Guard.AgainstNull(scopeStateFactory);
        value = Guard.AgainstNullOrWhiteSpace(value, parameterName);

        return Begin(logger, scopeStateFactory, [new KeyValuePair<string, object?>(propertyName, value)]);
    }

    private static IDisposable Begin(
        ILogger logger,
        ILogScopeStateFactory scopeStateFactory,
        IEnumerable<KeyValuePair<string, object?>> properties)
    {
        LogScopeState state = scopeStateFactory.Create(properties);
        return logger.BeginScope(state) ?? NullScope.Instance;
    }
}
