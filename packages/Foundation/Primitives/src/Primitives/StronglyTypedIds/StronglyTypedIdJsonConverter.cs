// <copyright file="StronglyTypedIdJsonConverter.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Text.Json;
using System.Text.Json.Serialization;
using Atya.Foundation.Guards;

namespace Atya.Foundation.Primitives.StronglyTypedIds;

/// <summary>
/// A JSON converter that writes a strongly typed identifier as its bare underlying value (<c>"abc"</c>, <c>42</c>,
/// <c>"3f2504e0-..."</c>) and reads it back through a factory, so an identifier is a scalar on the wire instead of
/// <c>{"value":...}</c>. It works for the record class shape (<see cref="StronglyTypedId{TValue}"/>) and for a
/// <c>readonly record struct</c> identifier alike, because the accessors are supplied by the caller.
/// </summary>
/// <typeparam name="TId">The identifier type.</typeparam>
/// <typeparam name="TValue">The underlying value type.</typeparam>
public sealed class StronglyTypedIdJsonConverter<TId, TValue> : JsonConverter<TId>
    where TValue : notnull
{
    private readonly Func<TId, TValue> _getValue;
    private readonly Func<TValue, TId> _create;

    /// <summary>
    /// Initializes a new instance of the <see cref="StronglyTypedIdJsonConverter{TId, TValue}"/> class.
    /// </summary>
    /// <param name="getValue">Reads the underlying value of an identifier.</param>
    /// <param name="create">Creates an identifier from an underlying value. It is expected to validate; its
    /// <see cref="ArgumentException"/> is reported as a <see cref="JsonException"/>.</param>
    public StronglyTypedIdJsonConverter(Func<TId, TValue> getValue, Func<TValue, TId> create)
    {
        _getValue = Guard.AgainstNull(getValue);
        _create = Guard.AgainstNull(create);
    }

    /// <inheritdoc />
    public override TId? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = JsonSerializer.Deserialize<TValue>(ref reader, options);
        if (value is null)
        {
            throw new JsonException($"A {typeof(TId).Name} cannot be null.");
        }

        try
        {
            return _create(value);
        }
        catch (ArgumentException exception)
        {
            throw new JsonException($"The value is not a valid {typeof(TId).Name}: {exception.Message}", exception);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, TId value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, _getValue(value), options);
    }
}

/// <summary>
/// Creates a <see cref="StronglyTypedIdJsonConverter{TId, TValue}"/> for every type that derives from
/// <see cref="StronglyTypedId{TValue}"/> and has a public constructor taking the underlying value (the shape of a positional
/// record). Opt in with <c>options.Converters.Add(new StronglyTypedIdJsonConverterFactory())</c>, or put
/// <c>[JsonConverter(typeof(StronglyTypedIdJsonConverterFactory))]</c> on one identifier type.
/// </summary>
/// <remarks>
/// The factory uses reflection, so it is not trim- or NativeAOT-safe. For those hosts register
/// <see cref="StronglyTypedIdJsonConverter{TId, TValue}"/> with explicit delegates instead.
/// </remarks>
public sealed class StronglyTypedIdJsonConverterFactory : JsonConverterFactory
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        return TryGetValueType(typeToConvert, out var valueType)
            && typeToConvert.GetConstructor([valueType]) is not null;
    }

    /// <inheritdoc />
    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        if (!TryGetValueType(typeToConvert, out var valueType))
        {
            return null;
        }

        var constructor = typeToConvert.GetConstructor([valueType])
            ?? throw new NotSupportedException($"{typeToConvert.Name} needs a public constructor that takes its {valueType.Name} value.");
        var value = typeToConvert.GetProperty(nameof(StronglyTypedId<int>.Value))!;
        var converterType = typeof(StronglyTypedIdJsonConverter<,>).MakeGenericType(typeToConvert, valueType);

        var getValue = typeof(StronglyTypedIdJsonConverterFactory)
            .GetMethod(nameof(CreateGetter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(typeToConvert, valueType)
            .Invoke(null, [value])!;
        var create = typeof(StronglyTypedIdJsonConverterFactory)
            .GetMethod(nameof(CreateFactory), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .MakeGenericMethod(typeToConvert, valueType)
            .Invoke(null, [constructor])!;

        return (JsonConverter)Activator.CreateInstance(converterType, getValue, create)!;
    }

    private static Func<TId, TValue> CreateGetter<TId, TValue>(System.Reflection.PropertyInfo property)
    {
        return id => (TValue)property.GetValue(id)!;
    }

    private static Func<TValue, TId> CreateFactory<TId, TValue>(System.Reflection.ConstructorInfo constructor)
    {
        return value =>
        {
            try
            {
                return (TId)constructor.Invoke([value]);
            }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        };
    }

    private static bool TryGetValueType(Type type, out Type valueType)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(StronglyTypedId<>))
            {
                valueType = current.GetGenericArguments()[0];
                return true;
            }
        }

        valueType = typeof(object);
        return false;
    }
}
