using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OccupancyTracker.Models;

public sealed class MariaDbOccupancyContext(DbContextOptions<MariaDbOccupancyContext> options) : OccupancyContext(options);

public sealed class PostgreSqlOccupancyContext(DbContextOptions<PostgreSqlOccupancyContext> options) : OccupancyContext(options);

public sealed class SqlServerDesignTimeContextFactory : IDesignTimeDbContextFactory<OccupancyContext>
{
    public OccupancyContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("Occupancy")
            ?? throw new InvalidOperationException("Set ConnectionStrings__SqlServer (or ConnectionStrings__Occupancy) for EF tooling.");
        return new(new DbContextOptionsBuilder<OccupancyContext>().UseSqlServer(connectionString).Options);
    }
}

public sealed class MariaDbDesignTimeContextFactory : IDesignTimeDbContextFactory<MariaDbOccupancyContext>
{
    public MariaDbOccupancyContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
        var connectionString = configuration.GetConnectionString("MariaDB")
            ?? throw new InvalidOperationException("Set ConnectionStrings__MariaDB for EF tooling.");
        return new(new DbContextOptionsBuilder<MariaDbOccupancyContext>()
            .UseMySql(connectionString, new MariaDbServerVersion(new Version(10, 11, 0))).Options);
    }
}

public sealed class PostgreSqlDesignTimeContextFactory : IDesignTimeDbContextFactory<PostgreSqlOccupancyContext>
{
    public PostgreSqlOccupancyContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
        var connectionString = configuration.GetConnectionString("PostgreSQL")
            ?? throw new InvalidOperationException("Set ConnectionStrings__PostgreSQL for EF tooling.");
        return new(new DbContextOptionsBuilder<PostgreSqlOccupancyContext>()
            .UseNpgsql(connectionString, postgres => postgres.SetPostgresVersion(14, 0)).Options);
    }
}
