using Atya.Diagnostics.Logging.Context;
using Logging.UnitTests.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Logging.UnitTests.Context;

/// <summary>
/// ATYA-071: the registered <see cref="ILogScopeStateFactory"/> is what every scope-construction path builds its state
/// with, so replacing the factory in dependency injection changes the scope state of every path.
/// </summary>
public sealed class LogScopeFactoryRoutingTests
{
    [Fact]
    public void Every_Scope_Path_Builds_Its_State_With_The_Registered_Factory()
    {
        var services = new ServiceCollection();
        _ = services.AddAtyaLogging();
        var replacement = new MarkingFactory();
        services.Replace(ServiceDescriptor.Singleton<ILogScopeStateFactory>(replacement));
        using var provider = services.BuildServiceProvider();
        var registered = provider.GetRequiredService<ILogScopeStateFactory>();

        var paths = new (string Name, Func<ILogger, IDisposable> Begin)[]
        {
            ("tuples", logger => logger.BeginPropertyScope(registered, ("a", 1), ("b", 2))),
            ("key/value pairs", logger => logger.BeginPropertyScope(registered, new[] { new KeyValuePair<string, object?>("a", 1) })),
            ("context properties", logger => logger.BeginPropertyScope(registered, new LogContextProperty[] { new("a", 1) })),
            ("correlation", logger => logger.BeginCorrelationScope(registered, "c-1")),
            ("request", logger => logger.BeginRequestScope(registered, "r-1")),
            ("trace", logger => logger.BeginTraceScope(registered, "t-1")),
            ("user", logger => logger.BeginUserScope(registered, "u-1")),
            ("tenant", logger => logger.BeginTenantScope(registered, "te-1")),
            ("operation", logger => logger.BeginOperationScope(registered, "op")),
            ("operation with correlation", logger => logger.BeginOperationScope(registered, "op", "c-1")),
            ("entity", logger => logger.BeginEntityScope(registered, "Order", 7)),
            ("entity with operation", logger => logger.BeginEntityScope(registered, "Order", 7, "op")),
        };

        foreach (var (name, begin) in paths)
        {
            var logger = new TestLogger();
            var callsBefore = replacement.Calls;

            using var scope = begin(logger);

            _ = replacement.Calls.Should().Be(callsBefore + 1, "the '{0}' path must build its state with the registered factory exactly once", name);
            var state = logger.Scopes.Should().ContainSingle().Subject.State.Should().BeOfType<LogScopeState>().Subject;
            _ = state.Should().Contain(x => x.Key == "built.by" && Equals(x.Value, "replacement"), "the '{0}' path must use the factory's product", name);
        }
    }

    [Fact]
    public void The_Default_Overloads_Keep_Building_The_Same_State_Through_The_Default_Factory()
    {
        var logger = new TestLogger();

        using var scope = logger.BeginOperationScope("op", "c-1");

        var state = logger.Scopes.Should().ContainSingle().Subject.State.Should().BeOfType<LogScopeState>().Subject;
        _ = state.Select(x => x.Key).Should().Equal(KnownLogPropertyNames.OperationName, KnownLogPropertyNames.CorrelationId);
    }

    [Fact]
    public void A_Null_Factory_Is_Rejected_By_Every_Factory_Overload()
    {
        var logger = new TestLogger();

        var acts = new Action[]
        {
            () => logger.BeginPropertyScope((ILogScopeStateFactory)null!, ("a", 1)),
            () => logger.BeginCorrelationScope(null!, "c-1"),
            () => logger.BeginEntityScope(null!, "Order", 7),
        };

        foreach (var act in acts)
        {
            _ = act.Should().Throw<ArgumentNullException>();
        }
    }

    [Fact]
    public void AddAtyaLogging_Does_Not_Replace_A_Factory_That_Was_Registered_First()
    {
        var services = new ServiceCollection();
        var custom = new MarkingFactory();
        _ = services.AddSingleton<ILogScopeStateFactory>(custom);
        _ = services.AddAtyaLogging();

        using var provider = services.BuildServiceProvider();

        _ = provider.GetRequiredService<ILogScopeStateFactory>().Should().BeSameAs(custom);
    }

    private sealed class MarkingFactory : ILogScopeStateFactory
    {
        public int Calls { get; private set; }

        public LogScopeState Create(IEnumerable<KeyValuePair<string, object?>> properties)
        {
            Calls++;
            return new LogScopeState(properties.Append(new KeyValuePair<string, object?>("built.by", "replacement")));
        }
    }
}
