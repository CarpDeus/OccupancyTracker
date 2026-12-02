using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OccupancyTracker.IRepository;
using OccupancyTracker.Models;

namespace OccupancyTracker.Repository;

public static class DatastoreConfiguration
{
    public static IServiceCollection AddOccupancyDatastore(this IServiceCollection services)
    {
        services.AddSingleton<IDbContextFactory<OccupancyContext>>(CreateFactory);
        services.AddSingleton<IRepositorySessionFactory, RepositorySessionFactory>();
        services.AddSingleton<IDatabaseMigrator, DatabaseMigrator>();
        return services;
    }

    private static IDbContextFactory<OccupancyContext> CreateFactory(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var datastore = configuration["Datastore"] ?? "SqlServer";
        if (datastore.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            var connectionString = configuration.GetConnectionString("SqlServer")
                ?? configuration.GetConnectionString("Occupancy");
            RequireConnectionString(connectionString, "SqlServer", " (or legacy 'Occupancy')");
            var options = new DbContextOptionsBuilder<OccupancyContext>()
                .UseApplicationServiceProvider(services).UseSqlServer(connectionString).Options;
            return new ContextFactory(() => new OccupancyContext(options));
        }
        else if (datastore.Equals("MariaDB", StringComparison.OrdinalIgnoreCase))
        {
            var connectionString = RequireConnectionString(configuration.GetConnectionString("MariaDB"), "MariaDB");
            var options = new DbContextOptionsBuilder<MariaDbOccupancyContext>().UseApplicationServiceProvider(services)
                .UseMySql(connectionString, new MariaDbServerVersion(new Version(10, 11, 0))).Options;
            return new ContextFactory(() => new MariaDbOccupancyContext(options));
        }
        else if (datastore.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
        {
            var connectionString = RequireConnectionString(configuration.GetConnectionString("PostgreSQL"), "PostgreSQL");
            var options = new DbContextOptionsBuilder<PostgreSqlOccupancyContext>().UseApplicationServiceProvider(services)
                .UseNpgsql(connectionString, postgres => postgres.SetPostgresVersion(14, 0)).Options;
            return new ContextFactory(() => new PostgreSqlOccupancyContext(options));
        }
        else
        {
            throw new InvalidOperationException("Datastore must be SqlServer, MariaDB, or PostgreSQL.");
        }
    }

    private static string RequireConnectionString(string? value, string name, string suffix = "")
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Connection string '{name}'{suffix} must be configured for the selected Datastore.");
        return value;
    }

    private sealed class ContextFactory(Func<OccupancyContext> create) : IDbContextFactory<OccupancyContext>
    {
        public OccupancyContext CreateDbContext() => create();
        public Task<OccupancyContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(create());
        }
    }
}
