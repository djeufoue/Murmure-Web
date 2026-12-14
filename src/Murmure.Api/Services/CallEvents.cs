using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Services;

public sealed class CallEvents(
    CallRegistry calls,
    CallPush push,
    IServiceScopeFactory scopes,
    ILogger<CallEvents> logger,
    IHubContext<ChatHub> hub
) : BackgroundService
{
    // The registry chooses one terminal transition. A retry keeps the same server-generated ID.
    public async Task RecordAsync(CallRegistry.Call call)
    {
        if (call.Summary is not { } record)
        {
            return;
        }
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                if (attempt == 0 || !await db.CallRecords.AnyAsync(x => x.Id == record.Id))
                {
                    db.CallRecords.Add(record);
                    await db.SaveChangesAsync();
                }
                await hub
                    .Clients.Groups(call.Caller, call.Receiver)
                    .SendAsync("CallsChanged", call.ConversationId);
                return;
            }
            catch (Exception error)
            {
                if (attempt == 2)
                {
                    logger.LogError(
                        "Historique d’appel non confirmé ({Type})",
                        error.GetType().Name
                    );
                    return;
                }
                await Task.Delay(250 * (attempt + 1));
            }
        }
    }

    public async Task End(string? connection = null, string? conversation = null)
    {
        foreach (var call in calls.End(connection, conversation))
        {
            var missed = conversation == null && call.Answerer == null;
            if (missed)
            {
                push.Notify(call, true);
            }
            var message = call.Event(missed ? "missed" : "ended");
            try
            {
                await hub.Clients.Client(call.Origin).SendAsync("Call", message);
                var recipient =
                    call.Answerer == null
                        ? hub.Clients.Group(call.Receiver)
                        : hub.Clients.Client(call.Answerer);
                await recipient.SendAsync("Call", message);
            }
            finally
            {
                await RecordAsync(call);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await End();
        }
    }
}
