using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Hubs;

public class ChatHub(
    ApplicationDbContext database,
    Connections connections,
    CallRegistry calls,
    CallEvents events,
    CallPush push,
    CallIce ice
) : Hub
{
    private string UserId => Security.GetCurrentUserId(Context.GetHttpContext()!);

    public override async Task OnConnectedAsync()
    {
        var httpContext = Context.GetHttpContext()!;
        connections.Add(
            Context.ConnectionId,
            UserId,
            Security.GetCurrentSessionId(httpContext),
            Context.Abort
        );
        await Groups.AddToGroupAsync(Context.ConnectionId, UserId);
        await NotifyPresenceAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? e)
    {
        connections.Remove(Context.ConnectionId);
        await events.End(connection: Context.ConnectionId);
        await NotifyPresenceAsync();
    }

    private async Task<bool> HasValidSessionAsync()
    {
        var sessionId = Security.GetCurrentSessionId(Context.GetHttpContext()!);

        if (
            !await database.Sessions.AnyAsync(x =>
                x.Id == sessionId && x.ExpiresAt > Security.UtcNow
            )
        )
        {
            Context.Abort();

            return false;
        }

        return true;
    }

    public async Task<CallSignal?> PendingCall()
    {
        if (!await HasValidSessionAsync() || calls.Pending(UserId) is not { } call)
        {
            return null;
        }
        return await database.Conversations.AnyAsync(c =>
            c.Id == call.ConversationId
            && c.Status == "Accepted"
            && (c.A == UserId || c.B == UserId)
        )
            ? call.Event("invite")
            : null;
    }

    public async Task<object> SignalCall(CallSignal signal)
    {
        if (
            signal == null
            || !Guid.TryParse(signal.ConversationId, out _)
            || !await HasValidSessionAsync()
        )
        {
            return new { result = "forbidden" };
        }
        if (signal.Action is "offer" or "answer" or "ice")
        {
            if (
                signal.Data == null
                || !Security.IsArmoredPayload(
                    signal.Data,
                    "MESSAGE",
                    signal.Action == "ice" ? 6144 : 48000
                )
            )
            {
                return new { result = "invalid" };
            }
        }
        else if (signal.Action == "camera")
        {
            if (signal.Data is not ("on" or "off"))
            {
                return new { result = "invalid" };
            }
        }
        else if (signal.Data != null)
        {
            return new { result = "invalid" };
        }
        var conversation = await database
            .Conversations.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == signal.ConversationId);
        if (conversation == null)
        {
            return new { result = "forbidden" };
        }
        int callerVersion = 0,
            receiverVersion = 0;
        if (signal.Action == "invite")
        {
            if (
                conversation.Status != "Accepted"
                || (conversation.A != UserId && conversation.B != UserId)
            )
            {
                return new { result = "forbidden" };
            }
            var peer = conversation.A == UserId ? conversation.B : conversation.A;
            var versions = await database
                .Accounts.Where(x => x.Id == UserId || x.Id == peer)
                .ToDictionaryAsync(x => x.Id, x => x.KeyVersion);
            callerVersion = versions[UserId];
            receiverVersion = versions[peer];
        }
        var delivery = calls.Apply(
            conversation,
            UserId,
            Context.ConnectionId,
            signal,
            callerVersion,
            receiverVersion
        );
        if (delivery.Target == null || delivery.Call is not { } call)
        {
            return new { result = delivery.Result };
        }
        var target = delivery.Group
            ? Clients.Group(delivery.Target)
            : Clients.Client(delivery.Target);
        try
        {
            if (signal.Action is "accept" or "reject")
            {
                await Clients
                    .GroupExcept(UserId, Context.ConnectionId)
                    .SendAsync("Call", call.Event("taken"));
            }
            await target.SendAsync("Call", signal with { Video = call.Video });
            if (signal.Action == "invite")
            {
                push.Notify(call, false);
            }
            if (signal.Action == "cancel" && call.Answerer == null)
            {
                push.Notify(call, true);
            }
        }
        finally
        {
            if (signal.Action is "cancel" or "reject" or "hangup")
            {
                await events.RecordAsync(call);
            }
        }
        return new
        {
            result = delivery.Result,
            settings = signal.Action is "accept" or "invite" ? ice.Settings() : null,
        };
    }

    public async Task Ping()
    {
        if (!await HasValidSessionAsync())
        {
            return;
        }

        connections.Touch(Context.ConnectionId);
        await NotifyPresenceAsync();
    }

    public async Task Typing(string conversationId, bool typing)
    {
        if (!await HasValidSessionAsync())
        {
            return;
        }

        var conversation = await database.Conversations.FindAsync(conversationId);

        if (
            conversation is null
            || conversation.Status != "Accepted"
            || (conversation.A != UserId && conversation.B != UserId)
        )
        {
            return;
        }

        await Clients
            .Group(conversation.A == UserId ? conversation.B : conversation.A)
            .SendAsync(
                "Typing",
                new
                {
                    conversationId,
                    userId = UserId,
                    typing,
                }
            );
    }

    private async Task NotifyPresenceAsync()
    {
        var user = UserId;

        var conversations = await database
            .Conversations.Where(x => x.Status == "Accepted" && (x.A == user || x.B == user))
            .ToListAsync();
        foreach (var conversation in conversations)
        {
            await Clients
                .Group(conversation.A == user ? conversation.B : conversation.A)
                .SendAsync("Presence", new { userId = user, online = connections.Online(user) });
        }
    }
}
