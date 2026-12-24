namespace Atya.Foundation.Results.UnitTests;

public sealed class ResultInstanceAsyncTests
{
    private static readonly Error Failed = new("atya.test.failed", "The operation failed.", ErrorKind.NotFound);

    [Fact]
    public async Task Typed_MapAsync_Success_Maps_And_Failure_SkipsTheMapper()
    {
        var calls = 0;

        var mapped = await Result.Success(4).MapAsync(async value => { await Task.Yield(); return value + 1; });
        var failed = await Result.Failure<int>(Failed).MapAsync(value => { calls++; return Task.FromResult(value); });

        mapped.Value.Should().Be(5);
        failed.Error.Should().Be(Failed);
        calls.Should().Be(0);
    }

    [Fact]
    public async Task Typed_BindAsync_Success_Binds_Failure_SkipsTheBinder_And_NullResultThrows()
    {
        var calls = 0;

        var bound = await Result.Success(4).BindAsync(value => Task.FromResult(Result.Success(value * 3)));
        var boundFailure = await Result.Success(4).BindAsync(_ => Task.FromResult(Result.Failure<int>(Failed)));
        var skipped = await Result.Failure<int>(Failed).BindAsync(value => { calls++; return Task.FromResult(Result.Success(value)); });
        var act = async () => await Result.Success(4).BindAsync(_ => Task.FromResult<Result<int>>(null!));

        bound.Value.Should().Be(12);
        boundFailure.Error.Should().Be(Failed);
        skipped.Error.Should().Be(Failed);
        calls.Should().Be(0);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Typed_MatchAsync_InvokesOnlyTheMatchingHandler()
    {
        var success = await Result.Success(1).MatchAsync(value => Task.FromResult("ok " + value), error => Task.FromResult(error.Code));
        var failure = await Result.Failure<int>(Failed).MatchAsync(value => Task.FromResult("ok " + value), error => Task.FromResult(error.Code));

        success.Should().Be("ok 1");
        failure.Should().Be("atya.test.failed");
    }

    [Fact]
    public async Task Unit_MapAsync_Success_Maps_And_Failure_SkipsTheMapper()
    {
        var calls = 0;

        var mapped = await Result.Success().MapAsync(() => Task.FromResult(7));
        var failed = await Result.Failure(Failed).MapAsync(() => { calls++; return Task.FromResult(7); });

        mapped.Value.Should().Be(7);
        failed.Error.Should().Be(Failed);
        calls.Should().Be(0);
    }

    [Fact]
    public async Task Unit_BindAsync_Success_Binds_Failure_SkipsTheBinder_And_NullResultThrows()
    {
        var calls = 0;

        var bound = await Result.Success().BindAsync(() => Task.FromResult(Result.Success("v")));
        var skipped = await Result.Failure(Failed).BindAsync(() => { calls++; return Task.FromResult(Result.Success("v")); });
        var act = async () => await Result.Success().BindAsync(() => Task.FromResult<Result<string>>(null!));

        bound.Value.Should().Be("v");
        skipped.Error.Should().Be(Failed);
        calls.Should().Be(0);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Unit_MatchAsync_InvokesOnlyTheMatchingHandler()
    {
        var success = await Result.Success().MatchAsync(() => Task.FromResult("ok"), error => Task.FromResult(error.Code));
        var failure = await Result.Failure(Failed).MatchAsync(() => Task.FromResult("ok"), error => Task.FromResult(error.Code));

        success.Should().Be("ok");
        failure.Should().Be("atya.test.failed");
    }

    [Fact]
    public void NullDelegates_ThrowArgumentNullExceptionImmediately()
    {
        var typed = Result.Success(1);
        var unit = Result.Success();
        var calls = new Action[]
        {
            () => _ = typed.MapAsync<int>(null!),
            () => _ = typed.BindAsync<int>(null!),
            () => _ = typed.MatchAsync<int>(null!, _ => Task.FromResult(0)),
            () => _ = typed.MatchAsync<int>(_ => Task.FromResult(0), null!),
            () => _ = unit.MapAsync<int>(null!),
            () => _ = unit.BindAsync<int>(null!),
            () => _ = unit.MatchAsync<int>(null!, _ => Task.FromResult(0)),
            () => _ = unit.MatchAsync<int>(() => Task.FromResult(0), null!),
        };

        foreach (var call in calls)
        {
            call.Should().Throw<ArgumentNullException>();
        }
    }

    [Fact]
    public async Task ChainStartingFromAnInstance_ContinuesWithTheTaskExtensions()
    {
        var result = await Result.Success(1)
            .BindAsync(value => Task.FromResult(Result.Success(value + 1)))
            .BindAsync(value => Task.FromResult(Result.Success(value * 10)))
            .MapAsync(value => Task.FromResult("n=" + value));

        result.Value.Should().Be("n=20");
    }
}
