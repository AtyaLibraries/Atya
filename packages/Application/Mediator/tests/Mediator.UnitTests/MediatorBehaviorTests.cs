using Atya.Foundation.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Application.Mediator.UnitTests;

/// <summary>
/// ATYA-063: pipeline behaviors compose around typed handlers, in registration order, and are strictly opt-in.
/// </summary>
public sealed class MediatorBehaviorTests
{
    [Fact]
    public async Task Behaviors_Run_In_Registration_Order_Around_The_Handler()
    {
        Trace trace = new();
        IMediator mediator = CreateMediator(
            trace,
            builder =>
            {
                _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
                _ = builder.AddBehavior<Echo, string, OuterBehavior>();
                _ = builder.AddBehavior<Echo, string, InnerBehavior>();
            });

        Result<string> result = await mediator.Send<Echo, string>(new Echo("x"), TestContext.Current.CancellationToken);

        result.Value.Should().Be("x");
        trace.Entries.Should().Equal("outer in", "inner in", "handler", "inner out", "outer out");
    }

    [Fact]
    public async Task A_Behavior_Can_Short_Circuit_Without_Calling_The_Handler()
    {
        Trace trace = new();
        IMediator mediator = CreateMediator(
            trace,
            builder =>
            {
                _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
                _ = builder.AddBehavior<Echo, string, RejectingBehavior>();
            });

        Result<string> result = await mediator.Send<Echo, string>(new Echo("x"), TestContext.Current.CancellationToken);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("sample.rejected");
        trace.Entries.Should().BeEmpty("the handler never ran");
    }

    [Fact]
    public async Task A_Behavior_Can_Change_The_Result()
    {
        IMediator mediator = CreateMediator(
            new Trace(),
            builder =>
            {
                _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
                _ = builder.AddBehavior<Echo, string, ShoutingBehavior>();
            });

        Result<string> result = await mediator.Send((IRequest<string>)new Echo("hi"), TestContext.Current.CancellationToken);

        result.Value.Should().Be("HI");
    }

    [Fact]
    public async Task The_Cancellation_Token_Reaches_Behaviors_And_The_Handler()
    {
        Trace trace = new();
        IMediator mediator = CreateMediator(
            trace,
            builder =>
            {
                _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
                _ = builder.AddBehavior<Echo, string, OuterBehavior>();
            });
        using CancellationTokenSource source = new();

        _ = await mediator.Send<Echo, string>(new Echo("x"), source.Token);

        trace.Tokens.Should().OnlyContain(token => token == source.Token).And.HaveCount(2);
    }

    [Fact]
    public async Task An_Exception_From_A_Behavior_Reaches_The_Caller()
    {
        IMediator mediator = CreateMediator(
            new Trace(),
            builder =>
            {
                _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
                _ = builder.AddBehavior<Echo, string, ThrowingBehavior>();
            });

        Func<Task> act = async () => await mediator.Send<Echo, string>(new Echo("x"), TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
    }

    [Fact]
    public async Task A_Behavior_Only_Wraps_Its_Own_Request_Type()
    {
        Trace trace = new();
        IMediator mediator = CreateMediator(
            trace,
            builder =>
            {
                _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
                _ = builder.AddRequestHandler<Other, string, OtherHandler>();
                _ = builder.AddBehavior<Echo, string, OuterBehavior>();
            });

        _ = await mediator.Send<Other, string>(new Other(), TestContext.Current.CancellationToken);

        trace.Entries.Should().BeEmpty("no behavior is registered for Other");
    }

    [Fact]
    public async Task An_Open_Generic_Behavior_Wraps_Every_Typed_Request()
    {
        Trace trace = new();
        ServiceCollection services = new();
        _ = services.AddSingleton(trace);
        _ = services.AddTransient(typeof(IMediatorBehavior<,>), typeof(CountingBehavior<,>));
        services.AddAtyaMediator(builder =>
        {
            _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
            _ = builder.AddRequestHandler<Other, string, OtherHandler>();
        });
        IMediator mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();

        _ = await mediator.Send<Echo, string>(new Echo("x"), TestContext.Current.CancellationToken);
        _ = await mediator.Send<Other, string>(new Other(), TestContext.Current.CancellationToken);

        trace.Entries.Should().Equal("count Echo", "handler", "count Other");
    }

    [Fact]
    public async Task Scoped_Behaviors_Are_Shared_Within_A_Scope()
    {
        ServiceCollection services = new();
        _ = services.AddSingleton(new Trace());
        services.AddAtyaMediator(builder =>
        {
            _ = builder.AddRequestHandler<Echo, string, EchoHandler>();
            _ = builder.AddBehavior<Echo, string, ScopedBehavior>(MediatorHandlerLifetime.Scoped);
        });
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();

        _ = await first.ServiceProvider.GetRequiredService<IMediator>().Send<Echo, string>(new Echo("a"), TestContext.Current.CancellationToken);
        _ = await first.ServiceProvider.GetRequiredService<IMediator>().Send<Echo, string>(new Echo("b"), TestContext.Current.CancellationToken);
        _ = await second.ServiceProvider.GetRequiredService<IMediator>().Send<Echo, string>(new Echo("c"), TestContext.Current.CancellationToken);

        provider.GetRequiredService<Trace>().Entries.Where(e => e != "handler").Should().Equal("scoped 1", "scoped 2", "scoped 1");
    }

    [Fact]
    public async Task Without_Behaviors_Dispatch_Is_Unchanged()
    {
        Trace trace = new();
        IMediator mediator = CreateMediator(trace, builder => builder.AddRequestHandler<Echo, string, EchoHandler>());

        Result<string> result = await mediator.Send<Echo, string>(new Echo("plain"), TestContext.Current.CancellationToken);

        result.Value.Should().Be("plain");
        trace.Entries.Should().Equal("handler");
    }

    private static IMediator CreateMediator(Trace trace, Action<MediatorRegistrationBuilder> configure)
    {
        ServiceCollection services = new();
        _ = services.AddSingleton(trace);
        services.AddAtyaMediator(configure);
        return services.BuildServiceProvider().GetRequiredService<IMediator>();
    }

    private sealed class Trace
    {
        public List<string> Entries { get; } = [];

        public List<CancellationToken> Tokens { get; } = [];
    }

    private sealed record class Echo(string Value) : IRequest<string>;

    private sealed record class Other : IRequest<string>;

    private sealed class EchoHandler(Trace trace) : IRequestHandler<Echo, string>
    {
        public ValueTask<Result<string>> Handle(Echo request, CancellationToken cancellationToken)
        {
            trace.Entries.Add("handler");
            trace.Tokens.Add(cancellationToken);
            return ValueTask.FromResult(Result.Success(request.Value));
        }
    }

    private sealed class OtherHandler : IRequestHandler<Other, string>
    {
        public ValueTask<Result<string>> Handle(Other request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Result.Success("other"));
    }

    private sealed class OuterBehavior(Trace trace) : IMediatorBehavior<Echo, string>
    {
        public async ValueTask<Result<string>> Handle(Echo request, MediatorNext<string> continuation, CancellationToken cancellationToken)
        {
            trace.Entries.Add("outer in");
            trace.Tokens.Add(cancellationToken);
            Result<string> result = await continuation();
            trace.Entries.Add("outer out");
            return result;
        }
    }

    private sealed class InnerBehavior(Trace trace) : IMediatorBehavior<Echo, string>
    {
        public async ValueTask<Result<string>> Handle(Echo request, MediatorNext<string> continuation, CancellationToken cancellationToken)
        {
            trace.Entries.Add("inner in");
            Result<string> result = await continuation();
            trace.Entries.Add("inner out");
            return result;
        }
    }

    private sealed class RejectingBehavior : IMediatorBehavior<Echo, string>
    {
        public ValueTask<Result<string>> Handle(Echo request, MediatorNext<string> continuation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Result.Failure<string>("sample.rejected", "Rejected."));
    }

    private sealed class ShoutingBehavior : IMediatorBehavior<Echo, string>
    {
        public async ValueTask<Result<string>> Handle(Echo request, MediatorNext<string> continuation, CancellationToken cancellationToken)
        {
            Result<string> result = await continuation();
            return result.IsSuccess ? Result.Success(result.Value.ToUpperInvariant()) : result;
        }
    }

    private sealed class ThrowingBehavior : IMediatorBehavior<Echo, string>
    {
        public ValueTask<Result<string>> Handle(Echo request, MediatorNext<string> continuation, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("boom");
    }

    private sealed class CountingBehavior<TRequest, TResponse>(Trace trace) : IMediatorBehavior<TRequest, TResponse>
        where TRequest : class, IRequest<TResponse>
    {
        public ValueTask<Result<TResponse>> Handle(TRequest request, MediatorNext<TResponse> continuation, CancellationToken cancellationToken)
        {
            trace.Entries.Add($"count {typeof(TRequest).Name}");
            return continuation();
        }
    }

    private sealed class ScopedBehavior(Trace trace) : IMediatorBehavior<Echo, string>
    {
        private int _calls;

        public ValueTask<Result<string>> Handle(Echo request, MediatorNext<string> continuation, CancellationToken cancellationToken)
        {
            _calls++;
            trace.Entries.Add($"scoped {_calls}");
            return continuation();
        }
    }
}
