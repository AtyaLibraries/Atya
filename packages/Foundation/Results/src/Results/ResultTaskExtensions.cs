namespace Atya.Foundation.Results;

/// <summary>
/// Combinators for <c>Task&lt;Result&lt;TValue&gt;&gt;</c> and <c>Task&lt;Result&gt;</c>, so an asynchronous chain reads like the
/// synchronous one. The delegate flavour is in the name and no method is overloaded: <c>Map</c>, <c>Bind</c> and <c>Match</c>
/// take synchronous delegates, <c>MapAsync</c>, <c>BindAsync</c> and <c>MatchAsync</c> take asynchronous ones. A lambda
/// therefore never has two candidate overloads, and a chain of async binds compiles without type annotations.
/// </summary>
/// <remarks>
/// <para>
/// Every await uses <c>ConfigureAwait(false)</c>. The combinators take no <see cref="CancellationToken"/> by design: capture the
/// token in the delegate. A failed result short-circuits: the delegate is not invoked and the error flows through unchanged.
/// </para>
/// <para>
/// A null delegate throws <see cref="ArgumentNullException"/> immediately, not through the returned task. A binder that returns
/// <see langword="null"/> instead of a result throws <see cref="InvalidOperationException"/> through the returned task.
/// </para>
/// </remarks>
public static class ResultTaskExtensions
{
    private const string NullResult = "The awaited result was null.";
    private const string NullBinderResult = "A result binder must return a result.";

    // ----- Task<Result<TValue>>, synchronous delegates -----

    /// <summary>Maps the success value of an awaited result with a synchronous mapper.</summary>
    public static Task<Result<TNext>> Map<TValue, TNext>(this Task<Result<TValue>> source, Func<TValue, TNext> mapper)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(mapper);
        return Core(source, mapper);

        static async Task<Result<TNext>> Core(Task<Result<TValue>> source, Func<TValue, TNext> mapper) =>
            (await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult)).Map(mapper);
    }

    /// <summary>Binds the success value of an awaited result to a synchronous binder.</summary>
    public static Task<Result<TNext>> Bind<TValue, TNext>(this Task<Result<TValue>> source, Func<TValue, Result<TNext>> binder)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binder);
        return Core(source, binder);

        static async Task<Result<TNext>> Core(Task<Result<TValue>> source, Func<TValue, Result<TNext>> binder) =>
            (await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult)).Bind(binder);
    }

    /// <summary>Folds an awaited result with synchronous handlers.</summary>
    public static Task<TResult> Match<TValue, TResult>(
        this Task<Result<TValue>> source,
        Func<TValue, TResult> onSuccess,
        Func<Error, TResult> onFailure)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);
        return Core(source, onSuccess, onFailure);

        static async Task<TResult> Core(Task<Result<TValue>> source, Func<TValue, TResult> onSuccess, Func<Error, TResult> onFailure) =>
            (await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult)).Match(onSuccess, onFailure);
    }

    // ----- Task<Result<TValue>>, asynchronous delegates -----

    /// <summary>Maps the success value of an awaited result with an asynchronous mapper.</summary>
    public static Task<Result<TNext>> MapAsync<TValue, TNext>(this Task<Result<TValue>> source, Func<TValue, Task<TNext>> mapper)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(mapper);
        return Core(source, mapper);

        static async Task<Result<TNext>> Core(Task<Result<TValue>> source, Func<TValue, Task<TNext>> mapper)
        {
            var result = await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult);
            return result.IsFailure
                ? Result.Failure<TNext>(result.Error)
                : Result.Success(await mapper(result.Value).ConfigureAwait(false));
        }
    }

    /// <summary>Binds the success value of an awaited result to an asynchronous binder.</summary>
    public static Task<Result<TNext>> BindAsync<TValue, TNext>(this Task<Result<TValue>> source, Func<TValue, Task<Result<TNext>>> binder)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binder);
        return Core(source, binder);

        static async Task<Result<TNext>> Core(Task<Result<TValue>> source, Func<TValue, Task<Result<TNext>>> binder)
        {
            var result = await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult);
            return result.IsFailure
                ? Result.Failure<TNext>(result.Error)
                : await binder(result.Value).ConfigureAwait(false) ?? throw new InvalidOperationException(NullBinderResult);
        }
    }

    /// <summary>Folds an awaited result with asynchronous handlers.</summary>
    public static Task<TResult> MatchAsync<TValue, TResult>(
        this Task<Result<TValue>> source,
        Func<TValue, Task<TResult>> onSuccess,
        Func<Error, Task<TResult>> onFailure)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);
        return Core(source, onSuccess, onFailure);

        static async Task<TResult> Core(Task<Result<TValue>> source, Func<TValue, Task<TResult>> onSuccess, Func<Error, Task<TResult>> onFailure)
        {
            var result = await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult);
            return result.IsSuccess
                ? await onSuccess(result.Value).ConfigureAwait(false)
                : await onFailure(result.Error).ConfigureAwait(false);
        }
    }

    // ----- Task<Result>, synchronous delegates -----

    /// <summary>Maps an awaited successful result to a value with a synchronous mapper.</summary>
    public static Task<Result<TValue>> Map<TValue>(this Task<Result> source, Func<TValue> mapper)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(mapper);
        return Core(source, mapper);

        static async Task<Result<TValue>> Core(Task<Result> source, Func<TValue> mapper) =>
            (await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult)).Map(mapper);
    }

    /// <summary>Binds an awaited successful result to a synchronous binder.</summary>
    public static Task<Result<TValue>> Bind<TValue>(this Task<Result> source, Func<Result<TValue>> binder)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binder);
        return Core(source, binder);

        static async Task<Result<TValue>> Core(Task<Result> source, Func<Result<TValue>> binder) =>
            (await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult)).Bind(binder);
    }

    /// <summary>Folds an awaited result with synchronous handlers.</summary>
    public static Task<TResult> Match<TResult>(this Task<Result> source, Func<TResult> onSuccess, Func<Error, TResult> onFailure)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);
        return Core(source, onSuccess, onFailure);

        static async Task<TResult> Core(Task<Result> source, Func<TResult> onSuccess, Func<Error, TResult> onFailure) =>
            (await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult)).Match(onSuccess, onFailure);
    }

    // ----- Task<Result>, asynchronous delegates -----

    /// <summary>Maps an awaited successful result to a value with an asynchronous mapper.</summary>
    public static Task<Result<TValue>> MapAsync<TValue>(this Task<Result> source, Func<Task<TValue>> mapper)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(mapper);
        return Core(source, mapper);

        static async Task<Result<TValue>> Core(Task<Result> source, Func<Task<TValue>> mapper)
        {
            var result = await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult);
            return result.IsFailure
                ? Result.Failure<TValue>(result.Error)
                : Result.Success(await mapper().ConfigureAwait(false));
        }
    }

    /// <summary>Binds an awaited successful result to an asynchronous binder.</summary>
    public static Task<Result<TValue>> BindAsync<TValue>(this Task<Result> source, Func<Task<Result<TValue>>> binder)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(binder);
        return Core(source, binder);

        static async Task<Result<TValue>> Core(Task<Result> source, Func<Task<Result<TValue>>> binder)
        {
            var result = await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult);
            return result.IsFailure
                ? Result.Failure<TValue>(result.Error)
                : await binder().ConfigureAwait(false) ?? throw new InvalidOperationException(NullBinderResult);
        }
    }

    /// <summary>Folds an awaited result with asynchronous handlers.</summary>
    public static Task<TResult> MatchAsync<TResult>(this Task<Result> source, Func<Task<TResult>> onSuccess, Func<Error, Task<TResult>> onFailure)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);
        return Core(source, onSuccess, onFailure);

        static async Task<TResult> Core(Task<Result> source, Func<Task<TResult>> onSuccess, Func<Error, Task<TResult>> onFailure)
        {
            var result = await source.ConfigureAwait(false) ?? throw new InvalidOperationException(NullResult);
            return result.IsSuccess
                ? await onSuccess().ConfigureAwait(false)
                : await onFailure(result.Error).ConfigureAwait(false);
        }
    }
}
