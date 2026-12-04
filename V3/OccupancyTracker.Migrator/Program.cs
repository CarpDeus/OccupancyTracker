using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OccupancyTracker.Models;
using OccupancyTracker.Repository;

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddOccupancyDatastore();
    builder.Services.AddTransient<OccupancyDbInitializer>();

    using var host = builder.Build();
    await host.Services.GetRequiredService<OccupancyDbInitializer>().RunAsync();
    Console.WriteLine("Database migrations and seeding completed.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Database initialization failed: {exception}");
    return 1;
}
