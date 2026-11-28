// <copyright file="AtyaHttpErrorTarget.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

namespace Atya.Http.Client;

/// <summary>
/// Chooses how much of the request URI appears in <c>Error.Target</c> and logs.
/// </summary>
public enum AtyaHttpErrorTarget
{
    /// <summary>
    /// Scheme, host and port only.
    /// </summary>
    Origin = 0,

    /// <summary>
    /// Scheme, host, port and path. This is the default.
    /// </summary>
    OriginAndPath = 1,
}
