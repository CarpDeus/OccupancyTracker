using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OccupancyTracker.Models;
using OccupancyTracker.Repository;
using OccupancyTracker.Service;

namespace OccupancyTracker.Worker;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WorkerHost.CreateBuilder(args);
        using var host = builder.Build();
        _ = host.Services.GetRequiredService<IDbContextFactory<OccupancyContext>>();
        await host.RunAsync();
    }
}

public static class WorkerHost
{
    public static HostApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddOccupancyDatastore();
        builder.Services.AddOccupancyEmail();
        builder.Services.AddHostedService<OccupancyLogProcessor>();
        builder.Services.AddHostedService<OccupancyEmailProcessor>();
        return builder;
    }
}
