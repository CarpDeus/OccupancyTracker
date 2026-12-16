using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace OccupancyTracker.Tests.Components;

[NonParallelizable]
public class StaticAssetTests
{
    [Test]
    [TestCase("Development")]
    [TestCase("Production")]
    public async Task StaticFiles_SvgAddedAfterBuild_ServesFile(string environment)
    {
        // Arrange
        const string expected = "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>";
        var webRoot = Path.Combine(Path.GetTempPath(), $"occupancy-assets-{Guid.NewGuid():N}");
        var oldApi = Environment.GetEnvironmentVariable("Api__BaseAddress");
        var oldKeys = Environment.GetEnvironmentVariable("DataProtection__KeyPath");
        Directory.CreateDirectory(webRoot);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(webRoot, "runtime-logo.svg"), expected);
            var configForTest = new Dictionary<string, string?>
            {
                ["Api:BaseAddress"] = "https://127.0.0.1:1/",
                ["DataProtection:KeyPath"] = webRoot
            };
            var config = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
            Environment.SetEnvironmentVariable("Api__BaseAddress", config["Api:BaseAddress"]);
            Environment.SetEnvironmentVariable("DataProtection__KeyPath", config["DataProtection:KeyPath"]);
            using var app = new WebApplicationFactory<OccupancyTracker.Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment(environment);
                builder.UseWebRoot(webRoot);
                builder.ConfigureAppConfiguration((_, configuration) => configuration.AddConfiguration(config));
                builder.ConfigureServices(services =>
                    services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));
            });
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://ui.example"), AllowAutoRedirect = false
            });

            // Act
            using var response = await client.GetAsync("/runtime-logo.svg");

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.Should().Be("image/svg+xml");
            (await response.Content.ReadAsStringAsync()).Should().Be(expected);
        }
        finally
        {
            Environment.SetEnvironmentVariable("Api__BaseAddress", oldApi);
            Environment.SetEnvironmentVariable("DataProtection__KeyPath", oldKeys);
            Directory.Delete(webRoot, recursive: true);
        }
    }

    [Test]
    [TestCase("/occupancy-tracker-logo-tight.svg", "image/svg+xml")]
    [TestCase("/favicon.svg", "image/svg+xml")]
    [TestCase("/favicon.ico", "image/x-icon")]
    public async Task StaticAssets_BrandImages_ServesContent(string path, string contentType)
    {
        // Arrange
        var configForTest = new Dictionary<string, string?>
        {
            ["Api:BaseAddress"] = "https://127.0.0.1:1/",
            ["DataProtection:KeyPath"] = Path.GetTempPath()
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(configForTest).Build();
        var oldApi = Environment.GetEnvironmentVariable("Api__BaseAddress");
        var oldKeys = Environment.GetEnvironmentVariable("DataProtection__KeyPath");
        try
        {
            Environment.SetEnvironmentVariable("Api__BaseAddress", config["Api:BaseAddress"]);
            Environment.SetEnvironmentVariable("DataProtection__KeyPath", config["DataProtection:KeyPath"]);
            using var app = new WebApplicationFactory<OccupancyTracker.Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, configuration) => configuration.AddConfiguration(config));
                builder.ConfigureServices(services =>
                    services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));
            });
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://ui.example"), AllowAutoRedirect = false
            });

            // Act
            using var response = await client.GetAsync(path);

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            response.Content.Headers.ContentType!.MediaType.Should().Be(contentType);
            (await response.Content.ReadAsByteArrayAsync()).Should().NotBeEmpty();
        }
        finally
        {
            Environment.SetEnvironmentVariable("Api__BaseAddress", oldApi);
            Environment.SetEnvironmentVariable("DataProtection__KeyPath", oldKeys);
        }
    }
}
