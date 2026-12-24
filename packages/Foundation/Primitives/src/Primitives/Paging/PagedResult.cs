// <copyright file="PagedResult.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Collections.ObjectModel;
using Atya.Foundation.Guards;

namespace Atya.Foundation.Primitives.Paging;

/// <summary>
/// Represents one page of items and the associated pagination metadata.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
public sealed record PagedResult<T>
{
    private IReadOnlyCollection<T> _items;
    private int _pageNumber;
    private int _pageSize;
    private int _totalCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="PagedResult{T}"/> record.
    /// </summary>
    /// <param name="items">The items in the current page.</param>
    /// <param name="pageNumber">The one-based current page number.</param>
    /// <param name="pageSize">The positive page size.</param>
    /// <param name="totalCount">The total number of available items.</param>
    public PagedResult(
        IReadOnlyCollection<T> items,
        int pageNumber,
        int pageSize,
        int totalCount)
    {
        _items = Snapshot(items);
        _pageNumber = Guard.AgainstZeroOrNegative(pageNumber);
        _pageSize = Guard.AgainstZeroOrNegative(pageSize);
        _totalCount = Guard.AgainstNegative(totalCount);
    }

    /// <summary>
    /// Gets the items in the current page.
    /// </summary>
    public IReadOnlyCollection<T> Items
    {
        get => _items;
        [Obsolete("The public init accessor is removed in 2.0. Use the constructor or a factory, which validate their inputs.")]
        init => _items = Snapshot(value);
    }

    /// <summary>
    /// Gets the one-based current page number.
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
    /// Gets the total number of available items.
    /// </summary>
    public int TotalCount
    {
        get => _totalCount;
        [Obsolete("The public init accessor is removed in 2.0. Use the constructor or a factory, which validate their inputs.")]
        init => _totalCount = Guard.AgainstNegative(value, nameof(TotalCount));
    }

    /// <summary>
    /// Gets the total number of pages.
    /// </summary>
    public int TotalPages => TotalCount <= 0
        ? 0
        : (int)Math.Ceiling(TotalCount / (double)PageSize);

    /// <summary>
    /// Gets a value indicating whether a previous page exists.
    /// </summary>
    public bool HasPreviousPage => PageNumber > 1;

    /// <summary>
    /// Gets a value indicating whether a next page exists.
    /// </summary>
    public bool HasNextPage => PageNumber < TotalPages;

    /// <summary>
    /// Creates an empty page result.
    /// </summary>
    /// <param name="pageNumber">The one-based page number.</param>
    /// <param name="pageSize">The positive page size.</param>
    /// <returns>An empty page result.</returns>
    public static PagedResult<T> Empty(int pageNumber, int pageSize)
    {
        return new PagedResult<T>(Array.Empty<T>(), pageNumber, pageSize, 0);
    }

    /// <summary>
    /// Determines whether another page has the same metadata and the same items in the same order. Items are compared by
    /// sequence, not by collection instance, so equality and the hash code are stable.
    /// </summary>
    /// <param name="other">The page to compare with.</param>
    /// <returns><see langword="true"/> when both pages are equal.</returns>
    public bool Equals(PagedResult<T>? other)
    {
        return other is not null
            && PageNumber == other.PageNumber
            && PageSize == other.PageSize
            && TotalCount == other.TotalCount
            && Items.SequenceEqual(other.Items);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(PageNumber);
        hash.Add(PageSize);
        hash.Add(TotalCount);
        foreach (var item in Items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    private static ReadOnlyCollection<T> Snapshot(IReadOnlyCollection<T> items)
    {
        // A defensive copy: later changes to the caller's collection must not change this page.
        return Array.AsReadOnly(Guard.AgainstNull(items).ToArray());
    }
}
