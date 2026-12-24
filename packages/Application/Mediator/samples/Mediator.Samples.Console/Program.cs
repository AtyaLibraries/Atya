using Atya.Application.Mediator;
using Atya.Foundation.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Application.Mediator.Samples.ConsoleApp;

/// <summary>
/// Runs the sample console application.
/// </summary>
public static class Program
{
    /// <summary>
    /// Sends a sample request through the mediator.
    /// </summary>
    public static async Task Main()
    {
        ServiceCollection services = new();
        services.AddAtyaMediator();

        // Opt-in pipeline behaviors: both run around CreateGreetingHandler, the first registered being the outermost.
        services.AddTransient(typeof(IMediatorBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddTransient<IMediatorBehavior<CreateGreeting, string>, ValidationBehavior>();

        using ServiceProvider provider = services.BuildServiceProvider();
        IMediator mediator = provider.GetRequiredService<IMediator>();

        Result<string> result = await mediator.Send<CreateGreeting, string>(new CreateGreeting("Atya"));

        Console.WriteLine(result.IsSuccess ? result.Value : result.Error.Message);
    }

    /// <summary>
    /// Sample request handled by the generated registration.
    /// </summary>
    public sealed record class CreateGreeting(string Name) : IRequest<string>;

    /// <summary>
    /// Sample behavior that logs every typed request and its outcome.
    /// </summary>
    /// <typeparam name="TRequest">The request type.</typeparam>
    /// <typeparam name="TResponse">The response value type.</typeparam>
    public sealed class LoggingBehavior<TRequest, TResponse> : IMediatorBehavior<TRequest, TResponse>
        where TRequest : class, IRequest<TResponse>
    {
        /// <inheritdoc />
        public async ValueTask<Result<TResponse>> Handle(
            TRequest request,
            MediatorNext<TResponse> continuation,
            CancellationToken cancellationToken)
        {
            Console.WriteLine($"-> {typeof(TRequest).Name}");
            Result<TResponse> result = await continuation();
            Console.WriteLine($"<- {typeof(TRequest).Name}: {(result.IsSuccess ? "ok" : result.Error.Code)}");
            return result;
        }
    }

    /// <summary>
    /// Sample behavior that rejects an invalid request without calling the handler.
    /// </summary>
    public sealed class ValidationBehavior : IMediatorBehavior<CreateGreeting, string>
    {
        /// <inheritdoc />
        public ValueTask<Result<string>> Handle(
            CreateGreeting request,
            MediatorNext<string> continuation,
            CancellationToken cancellationToken) =>
            string.IsNullOrWhiteSpace(request.Name)
                ? ValueTask.FromResult(Result.Failure<string>("greeting.name_required", "A name is required."))
                : continuation();
    }

    /// <summary>
    /// Sample request handler discovered by the source generator.
    /// </summary>
    public sealed class CreateGreetingHandler : IRequestHandler<CreateGreeting, string>
    {
        /// <inheritdoc />
        public ValueTask<Result<string>> Handle(CreateGreeting request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Result.Success($"Hello, {request.Name}."));
    }
}
