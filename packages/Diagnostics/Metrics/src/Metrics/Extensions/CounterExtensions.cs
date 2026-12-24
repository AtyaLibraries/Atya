// <copyright file="CounterExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using System.Diagnostics;
using Atya.Diagnostics.Metrics.Tags;
using Atya.Foundation.Guards;

namespace Atya.Diagnostics.Metrics.Extensions;

/// <summary>
/// Provides counter helpers for common increment and outcome patterns.
/// </summary>
/// <remarks>
/// Each helper has three call shapes. <c>params</c> array overloads are kept for compatibility. The
/// <c>params ReadOnlySpan</c> overloads are what a call such as <c>counter.Increment(tagA, tagB)</c> binds to, and they
/// allocate nothing. The <see cref="TagList"/> overloads suit a caller that already holds a tag list. Dimensions must be
/// bounded; see <c>docs/TELEMETRY-POLICY.md</c> in the repository.
/// </remarks>
public static class CounterExtensions
{
    /// <summary>
    /// Increments a long counter by one.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void Increment(this Counter<long> counter, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        counter.Add(1, Guard.AgainstNull(tags));
    }

    /// <summary>
    /// Increments a long counter by one without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void Increment(this Counter<long> counter, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        counter.Add(1, tags);
    }

    /// <summary>
    /// Increments a long counter by one with a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void Increment(this Counter<long> counter, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        counter.Add(1, in tags);
    }

    /// <summary>
    /// Increments an int counter by one.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void Increment(this Counter<int> counter, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        counter.Add(1, Guard.AgainstNull(tags));
    }

    /// <summary>
    /// Increments an int counter by one without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void Increment(this Counter<int> counter, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        counter.Add(1, tags);
    }

    /// <summary>
    /// Increments an int counter by one with a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void Increment(this Counter<int> counter, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        counter.Add(1, in tags);
    }

    /// <summary>
    /// Increments a long counter by a positive value.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="value">The increment value.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementBy(this Counter<long> counter, long value, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        _ = Guard.AgainstZeroOrNegative(value);
        counter.Add(value, Guard.AgainstNull(tags));
    }

    /// <summary>
    /// Increments a long counter by a positive value without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="value">The increment value.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementBy(this Counter<long> counter, long value, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        _ = Guard.AgainstZeroOrNegative(value);
        counter.Add(value, tags);
    }

    /// <summary>
    /// Increments a long counter by a positive value with a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="value">The increment value.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementBy(this Counter<long> counter, long value, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        _ = Guard.AgainstZeroOrNegative(value);
        counter.Add(value, in tags);
    }

    /// <summary>
    /// Increments an int counter by a positive value.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="value">The increment value.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementBy(this Counter<int> counter, int value, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        _ = Guard.AgainstZeroOrNegative(value);
        counter.Add(value, Guard.AgainstNull(tags));
    }

    /// <summary>
    /// Increments an int counter by a positive value without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="value">The increment value.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementBy(this Counter<int> counter, int value, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        _ = Guard.AgainstZeroOrNegative(value);
        counter.Add(value, tags);
    }

    /// <summary>
    /// Increments an int counter by a positive value with a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="value">The increment value.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementBy(this Counter<int> counter, int value, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        _ = Guard.AgainstZeroOrNegative(value);
        counter.Add(value, in tags);
    }

    /// <summary>
    /// Increments a long counter by one and appends the success outcome tag.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementSuccess(this Counter<long> counter, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, Guard.AgainstNull(tags), MetricTags.OutcomeSuccess());
    }

    /// <summary>
    /// Increments a long counter by one and appends the success outcome tag, without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementSuccess(this Counter<long> counter, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, tags, MetricTags.OutcomeSuccess());
    }

    /// <summary>
    /// Increments a long counter by one and appends the success outcome tag to a copy of a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement; the list is copied, not modified.</param>
    public static void IncrementSuccess(this Counter<long> counter, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, in tags, MetricTags.OutcomeSuccess());
    }

    /// <summary>
    /// Increments an int counter by one and appends the success outcome tag.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementSuccess(this Counter<int> counter, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, Guard.AgainstNull(tags), MetricTags.OutcomeSuccess());
    }

    /// <summary>
    /// Increments an int counter by one and appends the success outcome tag, without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementSuccess(this Counter<int> counter, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, tags, MetricTags.OutcomeSuccess());
    }

    /// <summary>
    /// Increments an int counter by one and appends the success outcome tag to a copy of a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement; the list is copied, not modified.</param>
    public static void IncrementSuccess(this Counter<int> counter, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, in tags, MetricTags.OutcomeSuccess());
    }

    /// <summary>
    /// Increments a long counter by one and appends the failure outcome tag.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementFailure(this Counter<long> counter, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, Guard.AgainstNull(tags), MetricTags.OutcomeFailure());
    }

    /// <summary>
    /// Increments a long counter by one and appends the failure outcome tag, without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementFailure(this Counter<long> counter, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, tags, MetricTags.OutcomeFailure());
    }

    /// <summary>
    /// Increments a long counter by one and appends the failure outcome tag to a copy of a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement; the list is copied, not modified.</param>
    public static void IncrementFailure(this Counter<long> counter, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, in tags, MetricTags.OutcomeFailure());
    }

    /// <summary>
    /// Increments an int counter by one and appends the failure outcome tag.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementFailure(this Counter<int> counter, params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, Guard.AgainstNull(tags), MetricTags.OutcomeFailure());
    }

    /// <summary>
    /// Increments an int counter by one and appends the failure outcome tag, without allocating.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void IncrementFailure(this Counter<int> counter, params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, tags, MetricTags.OutcomeFailure());
    }

    /// <summary>
    /// Increments an int counter by one and appends the failure outcome tag to a copy of a tag list.
    /// </summary>
    /// <param name="counter">The counter.</param>
    /// <param name="tags">The tags to attach to the measurement; the list is copied, not modified.</param>
    public static void IncrementFailure(this Counter<int> counter, in TagList tags)
    {
        _ = Guard.AgainstNull(counter);
        AddWithOutcome(counter, in tags, MetricTags.OutcomeFailure());
    }

    // The tags are copied once into a TagList, which keeps up to eight tags inline on the stack, so the outcome tag
    // costs no array. The helpers are not generic: a generic "one" would box.
    private static void AddWithOutcome(Counter<long> counter, ReadOnlySpan<KeyValuePair<string, object?>> tags, KeyValuePair<string, object?> outcome)
    {
        var list = new TagList(tags)
        {
            outcome,
        };
        counter.Add(1L, in list);
    }

    private static void AddWithOutcome(Counter<long> counter, in TagList tags, KeyValuePair<string, object?> outcome)
    {
        var list = tags;
        list.Add(outcome);
        counter.Add(1L, in list);
    }

    private static void AddWithOutcome(Counter<int> counter, ReadOnlySpan<KeyValuePair<string, object?>> tags, KeyValuePair<string, object?> outcome)
    {
        var list = new TagList(tags)
        {
            outcome,
        };
        counter.Add(1, in list);
    }

    private static void AddWithOutcome(Counter<int> counter, in TagList tags, KeyValuePair<string, object?> outcome)
    {
        var list = tags;
        list.Add(outcome);
        counter.Add(1, in list);
    }
}
