// <copyright file="ExceptionMetadataPolicy.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;

namespace Atya.Errors.Exceptions;

/// <summary>
/// Defines exception metadata as bounded diagnostic data and projects it for a serialization boundary.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AtyaException.Metadata"/> holds whatever the throwing code put there. It is diagnostic data, not a payload:
/// before it reaches a serializer (a response body, a log sink, a message) pass it through <see cref="Apply"/> (or
/// <see cref="AtyaException.GetBoundedMetadata"/>). The projection never mutates the source and never throws for odd values.
/// </para>
/// <list type="bullet">
/// <item><description>Keys: only <see cref="AllowedKeys"/> when it is set (ordinal), longer keys are dropped, and at most <see cref="MaxEntries"/> entries
/// are kept, in ordinal key order so the output is deterministic.</description></item>
/// <item><description>Scalars (string, bool, the numeric types, <see cref="Guid"/>, date and time types, <see cref="TimeSpan"/>) are kept; strings longer than
/// <see cref="MaxStringLength"/> are truncated; an enum becomes its name; <see langword="null"/> stays null.</description></item>
/// <item><description>Dictionaries and sequences are projected recursively up to <see cref="MaxDepth"/> levels and <see cref="MaxCollectionItems"/> items per
/// collection. Anything deeper, and any other object, is replaced by its type name: an arbitrary object's <c>ToString()</c> or public
/// members are never read, so secrets held in a rich object do not leak.</description></item>
/// </list>
/// </remarks>
public sealed class ExceptionMetadataPolicy
{
    /// <summary>Gets the default policy: 16 entries, 64-character keys, 256-character strings, depth 3, 16 items per collection, every key allowed.</summary>
    public static ExceptionMetadataPolicy Default { get; } = new();

    /// <summary>Gets the maximum number of entries kept at the top level (and in a nested dictionary).</summary>
    public int MaxEntries { get; init; } = 16;

    /// <summary>Gets the maximum length of a key; entries with a longer key are dropped.</summary>
    public int MaxKeyLength { get; init; } = 64;

    /// <summary>Gets the maximum length of a string value; longer strings are truncated.</summary>
    public int MaxStringLength { get; init; } = 256;

    /// <summary>Gets the maximum nesting of dictionaries and sequences below the top level.</summary>
    public int MaxDepth { get; init; } = 3;

    /// <summary>Gets the maximum number of items kept in one sequence.</summary>
    public int MaxCollectionItems { get; init; } = 16;

    /// <summary>Gets the keys that may pass (ordinal comparison), or <see langword="null"/> to allow every key.</summary>
    public IReadOnlySet<string>? AllowedKeys { get; init; }

    /// <summary>
    /// Projects <paramref name="metadata"/> into bounded, serializer-safe data.
    /// </summary>
    /// <param name="metadata">The metadata to project.</param>
    /// <returns>A new read-only dictionary; empty when nothing passes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metadata"/> is null.</exception>
    /// <exception cref="InvalidOperationException">A limit of this policy is not positive.</exception>
    public IReadOnlyDictionary<string, object?> Apply(IReadOnlyDictionary<string, object?> metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ThrowIfInvalid();

        return ProjectDictionary(metadata.Select(static pair => new KeyValuePair<string, object?>(pair.Key, pair.Value)), depth: 0);
    }

    private static IEnumerable<KeyValuePair<string, object?>> ReadDictionary(IDictionary dictionary)
    {
        foreach (DictionaryEntry entry in dictionary)
        {
            yield return new KeyValuePair<string, object?>(Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty, entry.Value);
        }
    }

    private void ThrowIfInvalid()
    {
        if (MaxEntries < 1 || MaxKeyLength < 1 || MaxStringLength < 1 || MaxDepth < 0 || MaxCollectionItems < 1)
        {
            throw new InvalidOperationException("Every limit of an exception metadata policy must be positive (MaxDepth may be zero).");
        }
    }

    private ReadOnlyDictionary<string, object?> ProjectDictionary(IEnumerable<KeyValuePair<string, object?>> entries, int depth)
    {
        var projected = new SortedDictionary<string, object?>(StringComparer.Ordinal);

        foreach (var (key, value) in entries)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > MaxKeyLength)
            {
                continue;
            }

            if (depth == 0 && AllowedKeys is not null && !AllowedKeys.Contains(key))
            {
                continue;
            }

            projected[key] = ProjectValue(value, depth);
        }

        var kept = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var pair in projected.Take(MaxEntries))
        {
            kept[pair.Key] = pair.Value;
        }

        return new ReadOnlyDictionary<string, object?>(kept);
    }

    private object? ProjectValue(object? value, int depth)
    {
        switch (value)
        {
            case null:
                return null;
            case string text:
                return text.Length <= MaxStringLength ? text : text[..MaxStringLength];
            case bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
                or Guid or DateTime or DateTimeOffset or TimeSpan or DateOnly or TimeOnly:
                return value;
            case char character:
                return character.ToString();
            case Enum enumeration:
                return enumeration.ToString();
            case IDictionary dictionary when depth < MaxDepth:
                return ProjectDictionary(ReadDictionary(dictionary), depth + 1);
            case IEnumerable sequence when value is not IDictionary && depth < MaxDepth:
                return sequence.Cast<object?>().Take(MaxCollectionItems).Select(item => ProjectValue(item, depth + 1)).ToArray();
            default:
                return value.GetType().Name;
        }
    }
}
