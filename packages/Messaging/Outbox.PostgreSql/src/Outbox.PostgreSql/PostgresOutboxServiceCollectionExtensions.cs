using System.Data.Common;
using Atya.Data.PostgreSql.Internal;
using Atya.Foundation.Guards;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Messaging.Outbox.PostgreSql;

/// <summary>
/// Dependency injection registration for <see cref="PostgresOutboxStore"/>.
/// </summary>
public static class PostgresOutboxServiceCollectionExtensions
{
    /// <summary>
    /// Registers the scoped <see cref="IOutboxStore"/> (and the concrete <see cref="PostgresOutboxStore"/>) over the
    /// <see cref="DbDataSource"/> from dependency injection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="currentTransaction">Resolves the caller's ambient transaction for the scope; a relay-only host passes a delegate that returns <see langword="null"/>.</param>
    /// <param name="configure">Optional options configuration.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddAtyaPostgresOutboxStore(
        this IServiceCollection services,
        Func<IServiceProvider, DbTransaction?> currentTransaction,
        Action<PostgresOutboxStoreOptions>? configure = null)
    {
        Guard.AgainstNull(services);
        Guard.AgainstNull(currentTransaction);

        var options = new PostgresOutboxStoreOptions();
        configure?.Invoke(options);
        PostgresSupport.ValidateSchema(options.Schema);

        services.AddScoped(provider =>
        {
            DbDataSource dataSource = options.DataSourceServiceKey is null
                ? provider.GetRequiredService<DbDataSource>()
                : provider.GetRequiredKeyedService<DbDataSource>(options.DataSourceServiceKey);
            return new PostgresOutboxStore(
                dataSource,
                provider.GetService<TimeProvider>() ?? TimeProvider.System,
                options,
                () => currentTransaction(provider));
        });
        services.AddScoped<IOutboxStore>(provider => provider.GetRequiredService<PostgresOutboxStore>());
        return services;
    }
}
