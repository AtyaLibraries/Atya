// <copyright file="ValidationItem.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

namespace Atya.Http.Client;

/// <summary>
/// One validation entry of the <c>errors</c> extension emitted by the Atya server.
/// </summary>
internal sealed class ValidationItem
{
    public string? PropertyName { get; set; }

    public string? Message { get; set; }

    public string? ErrorCode { get; set; }
}
