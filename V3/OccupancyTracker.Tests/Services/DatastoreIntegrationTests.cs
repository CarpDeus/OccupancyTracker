using System.Data;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using OccupancyTracker.IRepository;
using OccupancyTracker.Models;
using OccupancyTracker.Repository;

namespace OccupancyTracker.Tests.Services;

public sealed class DatastoreIntegrationTests
{
    [Test]
    [Explicit("Requires an empty disposable database for each selected provider; see V3/README.md.")]
    [TestCase("SqlServer")]
    [TestCase("MariaDB")]
    [TestCase("PostgreSQL")]
    public async Task Repository_SelectedDatastore_MigratesSeedsAndPersistsTransactions(string datastore)
    {
        // Arrange
        var connection = Environment.GetEnvironmentVariable($"OccupancyTests__{datastore}");
        if (string.IsNullOrWhiteSpace(connection))
            Assert.Fail($"Set OccupancyTests__{datastore} to a disposable database connection string.");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Datastore"] = datastore,
            [$"ConnectionStrings:{datastore}"] = connection
        }).Build();
        await using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddOccupancyDatastore().BuildServiceProvider();
        var repositories = services.GetRequiredService<IRepositorySessionFactory>();
        var initializer = new OccupancyDbInitializer(repositories, services.GetRequiredService<IDatabaseMigrator>());
        var sqid = $"Ab{Guid.NewGuid():N}";
        var expires = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var auditDate = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Local);
        long organizationId = 0;
        long locationId = 0;
        var initialized = false;

        try
        {
            // Act
            await initializer.RunAsync();
            initialized = true;
            await initializer.RunAsync();
            await using (var session = await repositories.CreateAsync())
            {
                await using var transaction = await session.BeginTransactionAsync(IsolationLevel.Serializable);
                var organization = new Organization { OrganizationSqid = sqid, CreatedDate = auditDate, ModifiedDate = expires };
                session.Organizations.Add(organization);
                session.SsoExchangeCodes.Add(new SsoExchangeCode { CodeHash = sqid, Challenge = "challenge", ProtectedToken = "token", ExpiresUtc = expires });
                await session.SaveChangesAsync();
                organizationId = organization.OrganizationId;
                var location = new Location { OrganizationId = organizationId, LocationSqid = sqid };
                session.Locations.Add(location);
                await session.SaveChangesAsync();
                locationId = location.LocationId;
                await transaction.CommitAsync();
            }
            await using (var rollback = await repositories.CreateAsync())
            {
                await using var transaction = await rollback.BeginTransactionAsync(IsolationLevel.Serializable);
                var organization = await rollback.Organizations.SingleAsync(x => x.OrganizationId == organizationId);
                organization.OrganizationName = "Must roll back";
                await rollback.SaveChangesAsync();
            }
            await using var check = await repositories.CreateAsync();
            var stored = await check.Organizations.SingleAsync(x => x.OrganizationSqid == sqid);
            var wrongCase = await check.Organizations.AnyAsync(x => x.OrganizationSqid == sqid.ToLowerInvariant());
            var exchange = await check.SsoExchangeCodes.SingleAsync(x => x.CodeHash == sqid && x.ExpiresUtc > expires.AddSeconds(-1));
            var wrongCodeCase = await check.SsoExchangeCodes.AnyAsync(x => x.CodeHash == sqid.ToLowerInvariant());
            var locationStored = await check.Locations.AnyAsync(x => x.LocationId == locationId && x.OrganizationId == organizationId);
            var pointerCount = (await check.EmailProcessorPointers.ListAsync()).Count;

            // Assert
            (stored.OrganizationName != "Must roll back", stored.CreatedDate == auditDate, stored.ModifiedDate == expires,
                wrongCase, exchange.ExpiresUtc == expires, wrongCodeCase, locationStored, pointerCount)
                .Should().Be((true, true, true, false, true, false, true, 1));
        }
        finally
        {
            if (initialized)
            {
                await using var cleanup = await repositories.CreateAsync();
                await cleanup.SsoExchangeCodes.DeleteAsync(x => x.CodeHash == sqid);
                await cleanup.Locations.DeleteAsync(x => x.LocationId == locationId);
                await cleanup.Organizations.DeleteAsync(x => x.OrganizationId == organizationId);
            }
        }
    }
}
