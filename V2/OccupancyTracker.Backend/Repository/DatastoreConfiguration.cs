using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OccupancyTracker.IRepository;
using OccupancyTracker.Models;

namespace OccupancyTracker.Repository;

public static class DatastoreConfiguration
{
    public static IServiceCollection AddOccupancyDatastore(this IServiceCollection services)
    {
        services.AddDbContextFactory<OccupancyContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("Occupancy");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("Connection string 'Occupancy' not found.");
            options.UseSqlServer(connectionString);
        }, ServiceLifetime.Transient);
        services.AddSingleton<IRepositorySessionFactory, RepositorySessionFactory>();
        services.AddSingleton<IDatabaseMigrator, DatabaseMigrator>();
        return services;
    }
}
