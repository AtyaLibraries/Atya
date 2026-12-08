using System.Data.Common;
using Atya.Data.PostgreSql.Internal;
using Atya.Foundation.Guards;
using Microsoft.Extensions.DependencyInjection;

namespace Atya.Application.Idempotency.PostgreSql;

/// <summary>
/// Dependency injection registration for <see cref="PostgresIdempotencyStore"/>.
/// </summary>
public static class PostgresIdempotencyServiceCollectionExtensions
{
    /// <summary>
    /// Registers the singleton <see cref="IIdempotencyStore"/> (and the concrete <see cref="PostgresIdempotencyStore"/>)
    /// over the <see cref="DbDataSource"/> from dependency injection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional options configuration.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddAtyaPostgresIdempotencyStore(
        this IServiceCollection services,
        Action<PostgresIdempotencyStoreOptions>? configure = null)
    {
        Guard.AgainstNull(services);

        var options = new PostgresIdempotencyStoreOptions();
        configure?.Invoke(options);
        PostgresSupport.ValidateSchema(options.Schema);
        Guard.AgainstNull(options.SerializerOptions);
        if (options.PurgeGrace < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(configure), "PurgeGrace must not be negative.");
        }

        services.AddSingleton(provider =>
        {
            DbDataSource dataSource = options.DataSourceServiceKey is null
                ? provider.GetRequiredService<DbDataSource>()
                : provider.GetRequiredKeyedService<DbDataSource>(options.DataSourceServiceKey);
            return new PostgresIdempotencyStore(dataSource, provider.GetService<TimeProvider>() ?? TimeProvider.System, options);
        });
        services.AddSingleton<IIdempotencyStore>(provider => provider.GetRequiredService<PostgresIdempotencyStore>());
        return services;
    }
}
