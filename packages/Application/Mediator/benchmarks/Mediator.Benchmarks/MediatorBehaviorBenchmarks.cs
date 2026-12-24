using Atya.Foundation.Results;
using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Application.Mediator.Benchmarks;

/// <summary>
/// Measures the cost of the pipeline-behavior chain: no behavior (the unchanged fast path), one and three.
/// </summary>
[MemoryDiagnoser]
public class MediatorBehaviorBenchmarks
{
    private IMediator _mediator = null!;
    private EchoQuery _request = null!;

    /// <summary>
    /// Gets or sets the number of behaviors in the chain.
    /// </summary>
    [Params(0, 1, 3)]
    public int Behaviors { get; set; }

    /// <summary>
    /// Builds the mediator with the configured number of behaviors.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _request = new EchoQuery("atya");
        ServiceCollection services = new();
        services.AddAtyaMediator(builder =>
        {
            _ = builder.AddRequestHandler<EchoQuery, string, EchoHandler>();
            for (int i = 0; i < Behaviors; i++)
            {
                _ = builder.AddBehavior<EchoQuery, string, PassThroughBehavior>();
            }
        });
        _mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();
    }

    /// <summary>
    /// Sends a request through the configured chain.
    /// </summary>
    /// <returns>The result.</returns>
    [Benchmark]
    public ValueTask<Result<string>> Send() =>
        _mediator.Send<EchoQuery, string>(_request, CancellationToken.None);

    /// <summary>Benchmark request.</summary>
    /// <param name="Value">The value to echo.</param>
    public sealed record class EchoQuery(string Value) : IRequest<string>;

    /// <summary>Benchmark handler.</summary>
    public sealed class EchoHandler : IRequestHandler<EchoQuery, string>
    {
        /// <inheritdoc />
        public ValueTask<Result<string>> Handle(EchoQuery request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Result.Success(request.Value));
    }

    /// <summary>Benchmark behavior that only calls the next step.</summary>
    public sealed class PassThroughBehavior : IMediatorBehavior<EchoQuery, string>
    {
        /// <inheritdoc />
        public ValueTask<Result<string>> Handle(
            EchoQuery request,
            MediatorNext<string> continuation,
            CancellationToken cancellationToken) => continuation();
    }
}
