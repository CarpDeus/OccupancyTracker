using Enyim.Caching;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using NUnit.Framework;
using OccupancyTracker.Service;
using OccupancyTracker.Worker;

namespace OccupancyTracker.Tests.Services;

public sealed class WorkerHostTests
{
    [Test]
    public async Task CreateBuilder_ValidConfiguration_StartsBothProcessors()
    {
        // Arrange
        var configForTest = new Dictionary<string, string?>
        {
            ["Datastore"] = "SqlServer",
            ["ConnectionStrings:SqlServer"] = "Server=unused;Database=unused;TrustServerCertificate=True",
            ["Email:Provider"] = "SMTP",
            ["Email:Smtp:Host"] = "localhost",
            ["Email:Smtp:Port"] = "587",
            ["Email:Smtp:EnableSsl"] = "true",
            ["Email:Smtp:Username"] = "",
            ["Email:Smtp:Password"] = "",
            ["Email:FromAddress"] = "worker@example.test"
        };
        var builder = WorkerHost.CreateBuilder([]);
        builder.Configuration.AddConfiguration(new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build());
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = Microsoft.EntityFrameworkCore.SqliteDbContextOptionsBuilderExtensions.UseSqlite(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<OccupancyTracker.Models.OccupancyContext>(),
            connection).Options;
        var factory = new Mock<Microsoft.EntityFrameworkCore.IDbContextFactory<OccupancyTracker.Models.OccupancyContext>>();
        factory.Setup(x => x.CreateDbContext()).Returns(() => new OccupancyTracker.Models.OccupancyContext(options));
        await using (var context = new OccupancyTracker.Models.OccupancyContext(options))
        {
            await context.Database.EnsureCreatedAsync();
        }
        builder.Services.RemoveAll<Microsoft.EntityFrameworkCore.IDbContextFactory<OccupancyTracker.Models.OccupancyContext>>();
        builder.Services.AddSingleton(factory.Object);
        using var host = builder.Build();

        // Act
        await host.StartAsync();
        var processors = host.Services.GetServices<IHostedService>().Select(service => service.GetType()).ToArray();
        await host.StopAsync();

        // Assert
        processors.Should().Contain([typeof(OccupancyLogProcessor), typeof(OccupancyEmailProcessor)]);
    }

    [Test]
    public async Task CreateBuilder_InvalidEmailConfiguration_FailsStartup()
    {
        // Arrange
        const string expectedMessage = "Email:Smtp:Host must be configured for the selected email provider.";
        var configForTest = new Dictionary<string, string?>
        {
            ["Datastore"] = "SqlServer",
            ["ConnectionStrings:SqlServer"] = "Server=unused;Database=unused;TrustServerCertificate=True",
            ["Email:Provider"] = "SMTP",
            ["Email:Smtp:Host"] = "",
            ["Email:FromAddress"] = "worker@example.test"
        };
        var builder = WorkerHost.CreateBuilder([]);
        builder.Configuration.AddConfiguration(new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build());
        using var host = builder.Build();

        // Act
        Func<Task> start = () => host.StartAsync();

        // Assert
        await start.Should().ThrowAsync<InvalidOperationException>().WithMessage(expectedMessage);
    }

    [Test]
    public void Api_BackgroundProcessorsEnabled_DoesNotHostProcessors()
    {
        // Arrange
        var keyPath = Path.Combine(Path.GetTempPath(), $"occupancy-worker-test-{Guid.NewGuid():N}");
        var configForTest = new Dictionary<string, string?>
        {
            ["BackgroundProcessors:Enabled"] = "true",
            ["DatabaseInitialization:Enabled"] = "false",
            ["ConnectionStrings:SqlServer"] = "Server=unused;Database=unused;TrustServerCertificate=True",
            ["Datastore"] = "SqlServer",
            ["Oidc:Authority"] = "https://issuer.example",
            ["Oidc:ClientId"] = "test-client",
            ["Oidc:ClientSecret"] = "test-secret",
            ["Oidc:CallbackPath"] = "/signin-oidc",
            ["Oidc:PublicOrigin"] = "https://api.example",
            ["Oidc:UiCallback"] = "https://ui.example/sso-callback",
            ["Oidc:SuperAdminGroup"] = "admins",
            ["Jwt:Issuer"] = "issuer",
            ["Jwt:Audience"] = "audience",
            ["Jwt:SigningKey"] = Convert.ToBase64String(new byte[32]),
            ["DataProtection:KeyPath"] = keyPath
        };
        try
        {
            using var app = new WebApplicationFactory<global::Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, configuration) => configuration.AddConfiguration(
                    new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build()));
                builder.ConfigureServices(services =>
                {
                    foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IHostedService) &&
                        d.ImplementationType == typeof(DatabaseInitializationService)).ToList())
                        services.Remove(descriptor);
                    services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                    services.RemoveAll<IMemcachedClient>();
                    services.AddSingleton(Mock.Of<IMemcachedClient>());
                });
            });
            using var client = app.CreateClient();

            // Act
            var processors = app.Services.GetServices<IHostedService>().Select(service => service.GetType());

            // Assert
            processors.Should().NotContain(type => type == typeof(OccupancyLogProcessor) || type == typeof(OccupancyEmailProcessor));
        }
        finally
        {
            if (Directory.Exists(keyPath))
                Directory.Delete(keyPath, recursive: true);
        }
    }
}
