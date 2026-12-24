using System.Globalization;

namespace Atya.Foundation.Results.UnitTests;

public sealed class ResultTaskExtensionsTests
{
    private static readonly Error Failed = new("atya.test.failed", "The operation failed.", ErrorKind.Conflict);

    private static Task<Result<int>> Ok(int value) => Task.FromResult(Result.Success(value));

    private static Task<Result<int>> Fail() => Task.FromResult(Result.Failure<int>(Failed));

    private static Task<Result> OkUnit() => Task.FromResult(Result.Success());

    private static Task<Result> FailUnit() => Task.FromResult(Result.Failure(Failed));

    // ----- Task<Result<TValue>> synchronous delegates -----

    [Fact]
    public async Task Map_Success_MapsTheValue()
    {
        var result = await Ok(20).Map(value => value + 1);

        result.Value.Should().Be(21);
    }

    [Fact]
    public async Task Map_Failure_SkipsTheMapperAndKeepsTheError()
    {
        var calls = 0;

        var result = await Fail().Map(value => { calls++; return value; });

        calls.Should().Be(0);
        result.Error.Should().Be(Failed);
    }

    [Fact]
    public async Task Bind_Success_ReturnsTheBinderResult()
    {
        var result = await Ok(2).Bind(value => Result.Success(value.ToString(CultureInfo.InvariantCulture)));

        result.Value.Should().Be("2");
    }

    [Fact]
    public async Task Bind_Success_BinderFailureFlowsThrough()
    {
        var result = await Ok(2).Bind(_ => Result.Failure<string>(Failed));

        result.Error.Should().Be(Failed);
    }

    [Fact]
    public async Task Bind_Failure_SkipsTheBinder()
    {
        var calls = 0;

        var result = await Fail().Bind(value => { calls++; return Result.Success(value); });

        calls.Should().Be(0);
        result.Error.Should().Be(Failed);
    }

    [Fact]
    public async Task Bind_BinderReturnsNull_Throws()
    {
        var act = async () => await Ok(1).Bind<int, int>(_ => null!);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Match_Success_InvokesOnlyTheSuccessHandler()
    {
        var failureCalls = 0;

        var text = await Ok(7).Match(value => "ok " + value, _ => { failureCalls++; return "failed"; });

        text.Should().Be("ok 7");
        failureCalls.Should().Be(0);
    }

    [Fact]
    public async Task Match_Failure_InvokesOnlyTheFailureHandler()
    {
        var successCalls = 0;

        var text = await Fail().Match(_ => { successCalls++; return "ok"; }, error => error.Code);

        text.Should().Be("atya.test.failed");
        successCalls.Should().Be(0);
    }

    // ----- Task<Result<TValue>> asynchronous delegates -----

    [Fact]
    public async Task MapAsync_Success_MapsWithTheAsyncMapper()
    {
        var result = await Ok(20).MapAsync(async value => { await Task.Yield(); return value * 2; });

        result.Value.Should().Be(40);
    }

    [Fact]
    public async Task MapAsync_Failure_SkipsTheMapperAndKeepsTheError()
    {
        var calls = 0;

        var result = await Fail().MapAsync(value => { calls++; return Task.FromResult(value); });

        calls.Should().Be(0);
        result.Error.Should().Be(Failed);
    }

    [Fact]
    public async Task BindAsync_Success_ReturnsTheBinderResult()
    {
        var result = await Ok(3).BindAsync(value => Task.FromResult(Result.Success(value + 1)));

        result.Value.Should().Be(4);
    }

    [Fact]
    public async Task BindAsync_Success_BinderFailureFlowsThrough()
    {
        var result = await Ok(3).BindAsync(_ => Task.FromResult(Result.Failure<int>(Failed)));

        result.Error.Should().Be(Failed);
    }

    [Fact]
    public async Task BindAsync_Failure_SkipsTheBinder()
    {
        var calls = 0;

        var result = await Fail().BindAsync(value => { calls++; return Task.FromResult(Result.Success(value)); });

        calls.Should().Be(0);
        result.Error.Should().Be(Failed);
    }

    [Fact]
    public async Task BindAsync_BinderReturnsNullResult_Throws()
    {
        var act = async () => await Ok(1).BindAsync(_ => Task.FromResult<Result<int>>(null!));

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task MatchAsync_Success_InvokesOnlyTheSuccessHandler()
    {
        var failureCalls = 0;

        var text = await Ok(7).MatchAsync(value => Task.FromResult("ok " + value), _ => { failureCalls++; return Task.FromResult("failed"); });

        text.Should().Be("ok 7");
        failureCalls.Should().Be(0);
    }

    [Fact]
    public async Task MatchAsync_Failure_InvokesOnlyTheFailureHandler()
    {
        var successCalls = 0;

        var text = await Fail().MatchAsync(_ => { successCalls++; return Task.FromResult("ok"); }, error => Task.FromResult(error.Code));

        text.Should().Be("atya.test.failed");
        successCalls.Should().Be(0);
    }

    [Fact]
    public async Task SourceResultIsNull_Throws()
    {
        var act = async () => await Task.FromResult<Result<int>>(null!).Map(value => value);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ThreeAsyncBinds_CompileWithoutTypeAnnotationsAndShortCircuitOnFailure()
    {
        static Task<Result<int>> ParseAsync(string text) => Task.FromResult(int.TryParse(text, CultureInfo.InvariantCulture, out var number)
            ? Result.Success(number)
            : Result.Failure<int>(Failed));
        static Task<Result<int>> DoubleAsync(int value) => Task.FromResult(Result.Success(value * 2));
        static Task<Result<string>> FormatAsync(int value) => Task.FromResult(Result.Success("n=" + value));

        var success = await ParseAsync("21").BindAsync(n => DoubleAsync(n)).BindAsync(n => DoubleAsync(n)).BindAsync(n => FormatAsync(n));
        var failure = await ParseAsync("x").BindAsync(n => DoubleAsync(n)).BindAsync(n => DoubleAsync(n)).BindAsync(n => FormatAsync(n));

        success.Value.Should().Be("n=84");
        failure.Error.Should().Be(Failed);
    }

    // ----- Task<Result> -----

    [Fact]
    public async Task Unit_Map_Success_Maps_And_Failure_SkipsTheMapper()
    {
        var calls = 0;

        var mapped = await OkUnit().Map(() => 5);
        var failed = await FailUnit().Map(() => { calls++; return 5; });

        mapped.Value.Should().Be(5);
        failed.Error.Should().Be(Failed);
        calls.Should().Be(0);
    }

    [Fact]
    public async Task Unit_Bind_Success_Binds_And_Failure_SkipsTheBinder()
    {
        var calls = 0;

        var bound = await OkUnit().Bind(() => Result.Success("x"));
        var failed = await FailUnit().Bind(() => { calls++; return Result.Success("x"); });

        bound.Value.Should().Be("x");
        failed.Error.Should().Be(Failed);
        calls.Should().Be(0);
    }

    [Fact]
    public async Task Unit_Match_InvokesOnlyTheMatchingHandler()
    {
        var success = await OkUnit().Match(() => "ok", error => error.Code);
        var failure = await FailUnit().Match(() => "ok", error => error.Code);

        success.Should().Be("ok");
        failure.Should().Be("atya.test.failed");
    }

    [Fact]
    public async Task Unit_MapAsync_Success_Maps_And_Failure_SkipsTheMapper()
    {
        var calls = 0;

        var mapped = await OkUnit().MapAsync(() => Task.FromResult(9));
        var failed = await FailUnit().MapAsync(() => { calls++; return Task.FromResult(9); });

        mapped.Value.Should().Be(9);
        failed.Error.Should().Be(Failed);
        calls.Should().Be(0);
    }

    [Fact]
    public async Task Unit_BindAsync_Success_Binds_Failure_SkipsTheBinder_And_NullBinderResultThrows()
    {
        var calls = 0;

        var bound = await OkUnit().BindAsync(() => Task.FromResult(Result.Success("y")));
        var failed = await FailUnit().BindAsync(() => { calls++; return Task.FromResult(Result.Success("y")); });
        var act = async () => await OkUnit().BindAsync(() => Task.FromResult<Result<string>>(null!));

        bound.Value.Should().Be("y");
        failed.Error.Should().Be(Failed);
        calls.Should().Be(0);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Unit_MatchAsync_InvokesOnlyTheMatchingHandler()
    {
        var success = await OkUnit().MatchAsync(() => Task.FromResult("ok"), error => Task.FromResult(error.Code));
        var failure = await FailUnit().MatchAsync(() => Task.FromResult("ok"), error => Task.FromResult(error.Code));

        success.Should().Be("ok");
        failure.Should().Be("atya.test.failed");
    }

    [Fact]
    public async Task Unit_SourceResultIsNull_Throws()
    {
        var act = async () => await Task.FromResult<Result>(null!).Map(() => 1);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ----- argument validation  -----

    [Fact]
    public async Task NullDelegates_ThrowArgumentNullException()
    {
        var typed = Ok(1);
        var unit = OkUnit();
        var calls = new Func<Task>[]
        {
            async () => await ResultTaskExtensions.Map<int, int>(null!, value => value),
            async () => await ResultTaskExtensions.Bind<int, int>(null!, value => Result.Success(value)),
            async () => await ResultTaskExtensions.Match<int, int>(null!, value => value, _ => 0),
            async () => await ResultTaskExtensions.MapAsync<int, int>(null!, value => Task.FromResult(value)),
            async () => await ResultTaskExtensions.BindAsync<int, int>(null!, value => Task.FromResult(Result.Success(value))),
            async () => await ResultTaskExtensions.MatchAsync<int, int>(null!, value => Task.FromResult(value), _ => Task.FromResult(0)),
            async () => await ResultTaskExtensions.Map<int>((Task<Result>)null!, () => 1),
            async () => await ResultTaskExtensions.Bind<int>((Task<Result>)null!, () => Result.Success(1)),
            async () => await ResultTaskExtensions.Match<int>((Task<Result>)null!, () => 1, _ => 0),
            async () => await ResultTaskExtensions.MapAsync<int>((Task<Result>)null!, () => Task.FromResult(1)),
            async () => await ResultTaskExtensions.BindAsync<int>((Task<Result>)null!, () => Task.FromResult(Result.Success(1))),
            async () => await ResultTaskExtensions.MatchAsync<int>((Task<Result>)null!, () => Task.FromResult(1), _ => Task.FromResult(0)),
            async () => await typed.Map<int, int>(null!),
            async () => await typed.Bind<int, int>(null!),
            async () => await typed.Match<int, int>(null!, _ => 0),
            async () => await typed.Match<int, int>(_ => 0, null!),
            async () => await typed.MapAsync<int, int>(null!),
            async () => await typed.BindAsync<int, int>(null!),
            async () => await typed.MatchAsync<int, int>(null!, _ => Task.FromResult(0)),
            async () => await typed.MatchAsync<int, int>(_ => Task.FromResult(0), null!),
            async () => await unit.Map<int>(null!),
            async () => await unit.Bind<int>(null!),
            async () => await unit.Match<int>(null!, _ => 0),
            async () => await unit.Match<int>(() => 0, null!),
            async () => await unit.MapAsync<int>(null!),
            async () => await unit.BindAsync<int>(null!),
            async () => await unit.MatchAsync<int>(null!, _ => Task.FromResult(0)),
            async () => await unit.MatchAsync<int>(() => Task.FromResult(0), null!),
        };

        foreach (var call in calls)
        {
            await call.Should().ThrowAsync<ArgumentNullException>();
        }
    }
}
