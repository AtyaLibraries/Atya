// <copyright file="AtyaHttpClientLog.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Microsoft.Extensions.Logging;

namespace Atya.Http.Client;

internal static partial class AtyaHttpClientLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "HTTP transport failure for {Target}.")]
    internal static partial void TransportFailure(ILogger logger, Exception exception, string? target);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "HTTP request to {Target} timed out.")]
    internal static partial void Timeout(ILogger logger, Exception exception, string? target);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Problem body status {BodyStatus} differs from transport status {TransportStatus} for {Target}; the transport status is used.")]
    internal static partial void StatusMismatch(ILogger logger, int bodyStatus, int transportStatus, string? target);

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Response body from {Target} exceeded the configured limit.")]
    internal static partial void BodyTooLarge(ILogger logger, string? target);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Outbound correlation id was invalid and was omitted.")]
    internal static partial void InvalidCorrelationId(ILogger logger);
}
