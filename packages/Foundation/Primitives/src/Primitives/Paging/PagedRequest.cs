// <copyright file="PagedRequest.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Foundation.Abstractions;
using Atya.Foundation.Guards;

namespace Atya.Foundation.Primitives.Paging;

/// <summary>
/// Represents a one-based paged query request.
/// </summary>
public sealed record PagedRequest : IPagedQuery
{
    private int _pageNumber;
    private int _pageSize;

    /// <summary>
    /// Initializes a new instance of the <see cref="PagedRequest"/> record.
    /// </summary>
    /// <param name="pageNumber">The one-based page number.</param>
    /// <param name="pageSize">The positive page size.</param>
    public PagedRequest(int pageNumber = 1, int pageSize = 20)
    {
        _pageNumber = Guard.AgainstZeroOrNegative(pageNumber);
        _pageSize = Guard.AgainstZeroOrNegative(pageSize);
    }

    /// <summary>
    /// Gets the one-based page number.
    /// </summary>
    public int PageNumber
    {
        get => _pageNumber;
        [Obsolete("The public init accessor is removed in 2.0. Use the constructor or a factory, which validate their inputs.")]
        init => _pageNumber = Guard.AgainstZeroOrNegative(value, nameof(PageNumber));
    }

    /// <summary>
    /// Gets the positive page size.
    /// </summary>
    public int PageSize
    {
        get => _pageSize;
        [Obsolete("The public init accessor is removed in 2.0. Use the constructor or a factory, which validate their inputs.")]
        init => _pageSize = Guard.AgainstZeroOrNegative(value, nameof(PageSize));
    }

    /// <summary>
    /// Gets the number of items to skip before reading this page.
    /// </summary>
    public int Skip => checked((PageNumber - 1) * PageSize);
}
