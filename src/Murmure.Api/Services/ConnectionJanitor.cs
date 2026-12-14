using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Services;

// The loopback server reaps stale sockets, even if a client stops invoking Ping.
public sealed class ConnectionJanitor(
    IServiceScopeFactory scopes,
    Connections connections,
    CallRegistry calls
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                using var scope = scopes.CreateScope();

                var database = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                foreach (var entry in connections.Snapshot())
                {
                    if (
                        !await database.Sessions.AnyAsync(
                            x => x.Id == entry.Session && x.ExpiresAt > Security.UtcNow,
                            stoppingToken
                        )
                    )
                    {
                        connections.Revoke(entry.Session);
                    }
                    else if (!calls.IsInCall(entry.Id))
                    {
                        // Active calls rely on SignalR transport liveness, not JS presence timers.
                        connections.DisconnectIfIdle(entry.Id, Security.UtcNow.AddSeconds(-45));
                    }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
