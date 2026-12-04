namespace OccupancyTracker.Service;

public sealed class ApiReadinessMonitor(
    IHttpClientFactory clients,
    ILogger<ApiReadinessClient> logger,
    TimeSpan? pollInterval = null) : BackgroundService
{
    private const string HttpClientName = "readiness";
    private readonly TimeSpan interval = pollInterval ?? TimeSpan.FromSeconds(3);
    private bool ready;

    public bool IsReady => Volatile.Read(ref ready);

    public event Action<bool>? ReadinessChanged;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval);
        do
        {
            using var http = clients.CreateClient(HttpClientName);
            var current = await new ApiReadinessClient(http, logger).IsReadyAsync(stoppingToken);
            if (current != IsReady)
            {
                Volatile.Write(ref ready, current);
                ReadinessChanged?.Invoke(current);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
