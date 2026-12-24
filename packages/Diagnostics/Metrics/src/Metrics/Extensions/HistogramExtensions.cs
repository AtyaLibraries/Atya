// <copyright file="HistogramExtensions.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>
using System.Diagnostics;
using Atya.Foundation.Guards;

namespace Atya.Diagnostics.Metrics.Extensions;

/// <summary>
/// Provides histogram helpers for duration recording.
/// </summary>
/// <remarks>
/// Each helper has three call shapes: a <c>params</c> array overload kept for compatibility, a
/// <c>params ReadOnlySpan</c> overload that a call such as <c>histogram.RecordDuration(elapsed, tagA, tagB)</c> binds to
/// and that allocates nothing, and a <see cref="TagList"/> overload. Dimensions must be bounded; see
/// <c>docs/TELEMETRY-POLICY.md</c> in the repository.
/// </remarks>
public static class HistogramExtensions
{
    /// <summary>
    /// Records an elapsed duration in milliseconds on a double histogram.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="elapsed">The elapsed duration.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<double> histogram,
        TimeSpan elapsed,
        params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(histogram);
        histogram.Record(elapsed.TotalMilliseconds, Guard.AgainstNull(tags));
    }

    /// <summary>
    /// Records an elapsed duration in milliseconds on a double histogram, without allocating.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="elapsed">The elapsed duration.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<double> histogram,
        TimeSpan elapsed,
        params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(histogram);
        histogram.Record(elapsed.TotalMilliseconds, tags);
    }

    /// <summary>
    /// Records an elapsed duration in milliseconds on a double histogram with a tag list.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="elapsed">The elapsed duration.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<double> histogram,
        TimeSpan elapsed,
        in TagList tags)
    {
        _ = Guard.AgainstNull(histogram);
        histogram.Record(elapsed.TotalMilliseconds, in tags);
    }

    /// <summary>
    /// Records an elapsed duration in rounded milliseconds on a long histogram.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="elapsed">The elapsed duration.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<long> histogram,
        TimeSpan elapsed,
        params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(histogram);
        histogram.Record((long)Math.Round(elapsed.TotalMilliseconds, MidpointRounding.AwayFromZero), Guard.AgainstNull(tags));
    }

    /// <summary>
    /// Records an elapsed duration in rounded milliseconds on a long histogram, without allocating.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="elapsed">The elapsed duration.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<long> histogram,
        TimeSpan elapsed,
        params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(histogram);
        histogram.Record((long)Math.Round(elapsed.TotalMilliseconds, MidpointRounding.AwayFromZero), tags);
    }

    /// <summary>
    /// Records an elapsed duration in rounded milliseconds on a long histogram with a tag list.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="elapsed">The elapsed duration.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<long> histogram,
        TimeSpan elapsed,
        in TagList tags)
    {
        _ = Guard.AgainstNull(histogram);
        histogram.Record((long)Math.Round(elapsed.TotalMilliseconds, MidpointRounding.AwayFromZero), in tags);
    }

    /// <summary>
    /// Records a stopwatch's elapsed duration on a double histogram.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="stopwatch">The stopwatch.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<double> histogram,
        Stopwatch stopwatch,
        params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(stopwatch);
        histogram.RecordDuration(stopwatch.Elapsed, tags);
    }

    /// <summary>
    /// Records a stopwatch's elapsed duration on a double histogram, without allocating.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="stopwatch">The stopwatch.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<double> histogram,
        Stopwatch stopwatch,
        params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(stopwatch);
        histogram.RecordDuration(stopwatch.Elapsed, tags);
    }

    /// <summary>
    /// Records a stopwatch's elapsed duration on a double histogram with a tag list.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="stopwatch">The stopwatch.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<double> histogram,
        Stopwatch stopwatch,
        in TagList tags)
    {
        _ = Guard.AgainstNull(stopwatch);
        histogram.RecordDuration(stopwatch.Elapsed, in tags);
    }

    /// <summary>
    /// Records a stopwatch's elapsed duration on a long histogram.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="stopwatch">The stopwatch.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<long> histogram,
        Stopwatch stopwatch,
        params KeyValuePair<string, object?>[] tags)
    {
        _ = Guard.AgainstNull(stopwatch);
        histogram.RecordDuration(stopwatch.Elapsed, tags);
    }

    /// <summary>
    /// Records a stopwatch's elapsed duration on a long histogram, without allocating.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="stopwatch">The stopwatch.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<long> histogram,
        Stopwatch stopwatch,
        params ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        _ = Guard.AgainstNull(stopwatch);
        histogram.RecordDuration(stopwatch.Elapsed, tags);
    }

    /// <summary>
    /// Records a stopwatch's elapsed duration on a long histogram with a tag list.
    /// </summary>
    /// <param name="histogram">The histogram.</param>
    /// <param name="stopwatch">The stopwatch.</param>
    /// <param name="tags">The tags to attach to the measurement.</param>
    public static void RecordDuration(
        this Histogram<long> histogram,
        Stopwatch stopwatch,
        in TagList tags)
    {
        _ = Guard.AgainstNull(stopwatch);
        histogram.RecordDuration(stopwatch.Elapsed, in tags);
    }
}
