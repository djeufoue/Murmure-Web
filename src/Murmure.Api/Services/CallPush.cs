using System.Net;
using System.Threading.Channels;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Services;

// Each delivery requires a valid session, current consent and an accepted conversation.
public sealed class CallPush(
    IConfiguration settings,
    IServiceScopeFactory scopes,
    CallPushStore store,
    CallRegistry calls
) : BackgroundService
{
    private readonly Channel<(CallRegistry.Call Call, bool Missed)> queue = Channel.CreateBounded<(
        CallRegistry.Call,
        bool
    )>(128);
    private readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(5),
    };
    public string? PublicKey =>
        string.IsNullOrWhiteSpace(settings["Push:PrivateKey"])
        || string.IsNullOrWhiteSpace(settings["Push:Subject"])
            ? null
            : settings["Push:PublicKey"];

    public static bool Allowed(string? endpoint)
    {
        if (
            endpoint == null
            || endpoint.Length > 2048
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            || uri.Scheme != "https"
            || !uri.IsDefaultPort
            || uri.UserInfo != ""
            || uri.Fragment != ""
            || uri.AbsolutePath == "/"
        )
        {
            return false;
        }
        var host = uri.IdnHost;
        return host
                is "fcm.googleapis.com"
                    or "updates.push.services.mozilla.com"
                    or "web.push.apple.com"
                    or "push.apple.com"
                    or "wns2.notify.windows.com"
            || host.EndsWith(".notify.windows.com", StringComparison.Ordinal)
            || host.EndsWith(".push.apple.com", StringComparison.Ordinal);
    }

    public bool Register(string session, string user, CallSubscription request)
    {
        if (
            PublicKey == null
            || !Allowed(request.Endpoint)
            || request.Auth?.Length != 22
            || request.P256dh?.Length != 87
        )
        {
            return false;
        }
        try
        {
            if (
                WebEncoders.Base64UrlDecode(request.Auth).Length != 16
                || WebEncoders.Base64UrlDecode(request.P256dh)[0] != 4
            )
            {
                return false;
            }
        }
        catch (FormatException)
        {
            return false;
        }
        store.Register(new(session, user, request));
        return true;
    }

    public void Forget(string id) => store.Forget(id);

    public void Notify(CallRegistry.Call call, bool missed)
    {
        if (PublicKey != null && store.ForUser(call.Receiver).Length > 0)
        {
            queue.Writer.TryWrite((call, missed));
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var sender = new PushServiceClient(client);
        await foreach (var item in queue.Reader.ReadAllAsync(stoppingToken))
        {
            foreach (var entry in store.ForUser(item.Call.Receiver))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    if (
                        !await db.Sessions.AnyAsync(
                            s =>
                                s.Id == entry.Session
                                && s.UserId == item.Call.Receiver
                                && s.ExpiresAt > Security.UtcNow,
                            stoppingToken
                        )
                    )
                    {
                        store.Forget(entry.Session, entry);
                        continue;
                    }
                    if (
                        !await db.Conversations.AnyAsync(
                            c => c.Id == item.Call.ConversationId && c.Status == "Accepted",
                            stoppingToken
                        )
                    )
                    {
                        continue;
                    }
                    if (!item.Missed && calls.Pending(item.Call.Receiver)?.Id != item.Call.Id)
                    {
                        continue;
                    }
                    if (
                        !Allowed(entry.Address.Endpoint)
                        || !store.ForUser(entry.User).Contains(entry)
                    )
                    {
                        continue;
                    }
                    var endpoint = new PushSubscription { Endpoint = entry.Address.Endpoint };
                    endpoint.SetKey(PushEncryptionKeyName.P256DH, entry.Address.P256dh);
                    endpoint.SetKey(PushEncryptionKeyName.Auth, entry.Address.Auth);
                    using var auth = new VapidAuthentication(
                        PublicKey!,
                        settings["Push:PrivateKey"]!
                    )
                    {
                        Subject = settings["Push:Subject"],
                    };
                    // Identical generic notice for every event. No identity, call metadata or device data in the payload.
                    var message = new PushMessage("activity")
                    {
                        TimeToLive = 30,
                        Urgency = PushMessageUrgency.High,
                    };
                    await sender.RequestPushMessageDeliveryAsync(
                        endpoint,
                        message,
                        auth,
                        stoppingToken
                    );
                }
                catch (PushServiceClientException e)
                    when (e.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
                {
                    store.Forget(entry.Session, entry);
                }
                catch (Exception) when (!stoppingToken.IsCancellationRequested)
                {
                    // Optional delivery must never interrupt the call or log provider payloads.
                }
            }
        }
    }

    public override void Dispose()
    {
        client.Dispose();
        base.Dispose();
    }
}
