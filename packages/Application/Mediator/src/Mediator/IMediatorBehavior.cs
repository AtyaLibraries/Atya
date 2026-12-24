// <copyright file="IMediatorBehavior.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using Atya.Foundation.Results;

namespace Atya.Application.Mediator;

/// <summary>
/// Invokes the rest of the pipeline: the next behavior, or the request handler when this is the last behavior.
/// </summary>
/// <typeparam name="TResponse">The response value type.</typeparam>
/// <returns>The result produced by the rest of the pipeline.</returns>
public delegate ValueTask<Result<TResponse>> MediatorNext<TResponse>();

/// <summary>
/// Wraps the handler of a typed request, so cross-cutting concerns such as validation, idempotency, logging and
/// metrics compose around handlers without the handlers knowing.
/// </summary>
/// <typeparam name="TRequest">The request type this behavior applies to.</typeparam>
/// <typeparam name="TResponse">The response value type.</typeparam>
/// <remarks>
/// <para>
/// Behaviors are opt-in: a request type with no registered behavior is dispatched exactly as before. Behaviors run in
/// dependency-injection registration order, the first registered being the outermost. A behavior may short-circuit by
/// returning a result without calling the continuation; an exception it throws propagates to the caller.
/// </para>
/// <para>
/// Register a closed pair with <see cref="MediatorRegistrationBuilder.AddBehavior{TRequest, TResponse, TBehavior}"/>, which
/// involves no reflection, or an open generic behavior with
/// <c>services.AddTransient(typeof(IMediatorBehavior&lt;,&gt;), typeof(MyBehavior&lt;,&gt;))</c>.
/// Behaviors apply to typed requests (<see cref="IRequest{TResponse}"/>); untyped requests are not wrapped.
/// </para>
/// </remarks>
public interface IMediatorBehavior<in TRequest, TResponse>
    where TRequest : class, IRequest<TResponse>
{
    /// <summary>
    /// Handles the request, usually by calling <paramref name="continuation"/> once.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="continuation">The rest of the pipeline.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result of the request.</returns>
    public ValueTask<Result<TResponse>> Handle(
        TRequest request,
        MediatorNext<TResponse> continuation,
        CancellationToken cancellationToken);
}
