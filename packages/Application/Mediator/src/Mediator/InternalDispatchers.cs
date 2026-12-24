using Atya.Foundation.Results;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Application.Mediator;

/// <summary>
/// Stateless dispatcher for an untyped request. It resolves the handler from the provider it is given.
/// </summary>
internal abstract class MediatorRequestDispatcher
{
    public abstract ValueTask<Result> Dispatch(IServiceProvider services, object request, CancellationToken cancellationToken);
}

/// <summary>
/// Stateless dispatcher for a typed request.
/// </summary>
internal abstract class MediatorResponseDispatcher
{
    public abstract ValueTask<object> Dispatch(IServiceProvider services, object request, CancellationToken cancellationToken);
}

/// <remarks>
/// Dispatchers resolve the concrete handler type, not the forwarding interface registration: a forwarding factory that
/// returns an already tracked instance would make the container dispose that instance twice.
/// </remarks>
internal sealed class MediatorRequestDispatcher<TRequest, THandler> : MediatorRequestDispatcher
    where TRequest : class, IRequest
    where THandler : class, IRequestHandler<TRequest>
{
    public override ValueTask<Result> Dispatch(IServiceProvider services, object request, CancellationToken cancellationToken) =>
        services.GetRequiredService<THandler>().Handle((TRequest)request, cancellationToken);
}

internal sealed class MediatorResponseDispatcher<TRequest, TResponse, THandler> : MediatorResponseDispatcher
    where TRequest : class, IRequest<TResponse>
    where THandler : class, IRequestHandler<TRequest, TResponse>
{
    // 0 = not yet known, 1 = behaviors are registered, 2 = none are. Registrations are fixed once a provider is built,
    // so the answer is computed once and the no-behavior path pays nothing for the seam.
    private int _behaviorState;

    public override async ValueTask<object> Dispatch(IServiceProvider services, object request, CancellationToken cancellationToken)
    {
        TRequest typedRequest = (TRequest)request;
        THandler handler = services.GetRequiredService<THandler>();
        if (HasBehaviors(services))
        {
            // Kept in its own method so the closures it needs are only allocated when behaviors exist.
            IReadOnlyList<IMediatorBehavior<TRequest, TResponse>> behaviors = ResolveBehaviors(services);
            if (behaviors.Count > 0)
            {
                Result<TResponse> chained = await RunChain(behaviors, handler, typedRequest, cancellationToken).ConfigureAwait(false);
                return chained;
            }
        }

        Result<TResponse> direct = await handler.Handle(typedRequest, cancellationToken).ConfigureAwait(false);
        return direct;
    }

    private static ValueTask<Result<TResponse>> RunChain(
        IReadOnlyList<IMediatorBehavior<TRequest, TResponse>> behaviors,
        THandler handler,
        TRequest request,
        CancellationToken cancellationToken)
    {
        MediatorNext<TResponse> next = () => handler.Handle(request, cancellationToken);
        for (int i = behaviors.Count - 1; i >= 0; i--)
        {
            IMediatorBehavior<TRequest, TResponse> behavior = behaviors[i];
            MediatorNext<TResponse> inner = next;
            next = () => behavior.Handle(request, inner, cancellationToken);
        }

        return next();
    }

    private static IReadOnlyList<IMediatorBehavior<TRequest, TResponse>> ResolveBehaviors(IServiceProvider services)
    {
        IEnumerable<IMediatorBehavior<TRequest, TResponse>> resolved = services.GetServices<IMediatorBehavior<TRequest, TResponse>>();
        return resolved as IReadOnlyList<IMediatorBehavior<TRequest, TResponse>> ?? [.. resolved];
    }

    private bool HasBehaviors(IServiceProvider services)
    {
        int state = Volatile.Read(ref _behaviorState);
        if (state == 0)
        {
            bool registered = services.GetService<IServiceProviderIsService>()
                ?.IsService(typeof(IMediatorBehavior<TRequest, TResponse>)) ?? true;
            state = registered ? 1 : 2;
            Volatile.Write(ref _behaviorState, state);
        }

        return state == 1;
    }
}

/// <summary>A registration produced by <see cref="MediatorRegistrationBuilder"/>.</summary>
internal sealed class MediatorMapEntry
{
    public MediatorMapEntry(Type requestType, Type? responseType, object dispatcher)
    {
        RequestType = requestType;
        ResponseType = responseType;
        Dispatcher = dispatcher;
    }

    public Type RequestType { get; }

    public Type? ResponseType { get; }

    public object Dispatcher { get; }
}
