using Manhwa.Core;
using Manhwa.Core.Studio;

/// <summary>
/// Once a minute, carries on any part queue that was waiting for a rate limit to reset, or that was running when the
/// app stopped.
/// </summary>
internal sealed class QueueWatcher(IServiceProvider services, ILogger<QueueWatcher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            if (services.GetService<StudioService>() is { } studio)
            {
                var store = services.GetRequiredService<ProjectStore>();
                try
                {
                    foreach (var p in await store.ListAsync(stoppingToken))
                    {
                        var due = p.Queue is { Status: "running" } ||
                                  p.Queue is { Status: "waiting", ResumeAt: { } at } && at <= DateTimeOffset.UtcNow;
                        if (due && !studio.QueueRunning(p.Id) && !studio.IsRunning(p.Id))
                        {
                            SpendLedger.CurrentProject = p.Id;
                            log.LogInformation("Carrying on the part queue for {Title}", p.Title);
                            await studio.ResumeQueueAsync(p.Id, stoppingToken);
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning("Queue check failed: {Message}", ex.Message);
                }
            }
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
