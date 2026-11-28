// <copyright file="BodyBox.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

namespace Atya.Web.Middleware.Http;

internal sealed class BodyBox
{
    internal BodyBox(object? value)
    {
        Value = value;
    }

    internal object? Value { get; }
}
