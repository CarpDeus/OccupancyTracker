using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OccupancyTracker.IRepository;
using OccupancyTracker.Models;
using OccupancyTracker.Repository;

namespace OccupancyTracker.Tests.Services;

public sealed class DatastoreConfigurationTests
{
    [Test]
    [TestCase("sqlserver", "Microsoft.EntityFrameworkCore.SqlServer", "Server=localhost;Database=sql-selected;User Id=test;Password=unused")]
    [TestCase("mariadb", "Pomelo.EntityFrameworkCore.MySql", "Server=localhost;Database=maria-selected;User=test;Password=unused")]
    [TestCase("postgresql", "Npgsql.EntityFrameworkCore.PostgreSQL", "Host=localhost;Database=postgres-selected;Username=test;Password=unused")]
    public async Task AddOccupancyDatastore_SelectedProvider_UsesMatchingConnectionAndRepository(string datastore, string provider, string connection)
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Datastore"] = datastore,
            [$"ConnectionStrings:{datastore}"] = connection,
            ["ConnectionStrings:Occupancy"] = "Server=wrong-legacy-server;Database=wrong"
        }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyDatastore().BuildServiceProvider();
        var expectedDatabase = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = connection }["Database"];

        // Act
        await using var context = await services.GetRequiredService<IDbContextFactory<OccupancyContext>>().CreateDbContextAsync();
        await using var repository = await services.GetRequiredService<IRepositorySessionFactory>().CreateAsync();

        // Assert
        (context.Database.ProviderName, context.Database.GetDbConnection().Database, repository.Organizations != null)
            .Should().Be((provider, (string)expectedDatabase, true));
    }

    [Test]
    public void AddOccupancyDatastore_NoDatastore_UsesLegacySqlServerConnection()
    {
        // Arrange
        const string connection = "Server=localhost;Database=legacy;User Id=test;Password=unused";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Occupancy"] = connection
        }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyDatastore().BuildServiceProvider();

        // Act
        using var context = services.GetRequiredService<IDbContextFactory<OccupancyContext>>().CreateDbContext();

        // Assert
        (context.Database.ProviderName, context.Database.GetConnectionString())
            .Should().Be(("Microsoft.EntityFrameworkCore.SqlServer", connection));
    }

    [Test]
    [TestCase("MariaDB")]
    [TestCase("PostgreSQL")]
    [TestCase("SqlServer")]
    public void AddOccupancyDatastore_EmptySelectedConnection_FailsInsteadOfUsingAnotherStore(string datastore)
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Datastore"] = datastore,
            [$"ConnectionStrings:{datastore}"] = " ",
            ["ConnectionStrings:Occupancy"] = "Server=wrong;Database=wrong"
        }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyDatastore().BuildServiceProvider();

        // Act
        Action configure = () => services.GetRequiredService<IDbContextFactory<OccupancyContext>>();

        // Assert
        configure.Should().Throw<InvalidOperationException>().WithMessage($"Connection string '{datastore}'*");
    }

    [Test]
    [TestCase("")]
    [TestCase("SQLite")]
    [TestCase("1")]
    public void AddOccupancyDatastore_UnknownDatastore_FailsWhenFactoryIsResolved(string datastore)
    {
        // Arrange
        const string expectedMessage = "Datastore must be SqlServer, MariaDB, or PostgreSQL.";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Datastore"] = datastore
        }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyDatastore().BuildServiceProvider();

        // Act
        Action configure = () => services.GetRequiredService<IDbContextFactory<OccupancyContext>>();

        // Assert
        configure.Should().Throw<InvalidOperationException>().WithMessage(expectedMessage);
    }

    [Test]
    [TestCase("SqlServer", "20241229153831_InitialCreate", "20261127000000_AddSsoExchangeCodes")]
    [TestCase("MariaDB", "InitialMariaDb", "InitialMariaDb")]
    [TestCase("PostgreSQL", "InitialPostgreSql", "InitialPostgreSql")]
    public void Migrations_SelectedProvider_HasIsolatedHistoryMatchingModel(string datastore, string first, string last)
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Datastore"] = datastore,
            [$"ConnectionStrings:{datastore}"] = datastore == "PostgreSQL"
                ? "Host=localhost;Database=unused" : "Server=localhost;Database=unused"
        }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyDatastore().BuildServiceProvider();
        using var context = services.GetRequiredService<IDbContextFactory<OccupancyContext>>().CreateDbContext();

        // Act
        var migrations = context.Database.GetMigrations().ToArray();
        var pendingModelChanges = context.Database.HasPendingModelChanges();

        // Assert
        (migrations.First().EndsWith(first, StringComparison.Ordinal), migrations.Last().EndsWith(last, StringComparison.Ordinal), pendingModelChanges)
            .Should().Be((true, true, false));
    }

    [Test]
    [TestCase("40001", true)]
    [TestCase("40P01", true)]
    [TestCase("23505", false)]
    public void IsConcurrencyConflict_PostgresError_RecognizesOnlyTransactionConflicts(string sqlState, bool expected)
    {
        // Arrange
        var contexts = new Moq.Mock<IDbContextFactory<OccupancyContext>>();
        var repositories = new RepositorySessionFactory(contexts.Object);
        var error = new DbUpdateException("Save failed", new Npgsql.PostgresException("failure", "ERROR", "ERROR", sqlState));

        // Act
        var result = repositories.IsConcurrencyConflict(error);

        // Assert
        result.Should().Be(expected);
    }
}
