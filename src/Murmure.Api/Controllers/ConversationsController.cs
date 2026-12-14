using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class ConversationsController : MurmureControllerBase
{
    [HttpGet("/api/conversations")]
    public async Task<IResult> ListConversationsAsync(
        [FromServices] ApplicationDbContext database,
        [FromServices] Connections connections
    )
    {
        var httpContext = HttpContext;

        var currentUserId = Security.GetCurrentUserId(httpContext);

        var conversations = await database
            .Conversations.Where(x => x.A == currentUserId || x.B == currentUserId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync();

        var histories = await database
            .VisibleCalls(currentUserId)
            .GroupBy(c => c.ConversationId)
            .Select(group => new
            {
                Id = group.Key,
                Last = group.Max(c => c.CreatedAt),
                Missed = group.Count(c =>
                    c.Outcome == "missed" && c.CallerId != currentUserId && c.SeenAt == null
                ),
            })
            .ToDictionaryAsync(summary => summary.Id);
        var result = new List<object>();

        foreach (var conversation in conversations)
        {
            var peer = (
                await database.Accounts.FindAsync(
                    conversation.A == currentUserId ? conversation.B : conversation.A
                )
            )!;

            var lastMessageTimestamp = await database
                .VisibleMessages(currentUserId)
                .Where(x => x.ConversationId == conversation.Id)
                .MaxAsync(x => (DateTimeOffset?)x.CreatedAt);

            var unreadCount =
                conversation.Status == "Accepted"
                    ? await database
                        .VisibleMessages(currentUserId)
                        .CountAsync(message =>
                            message.ConversationId == conversation.Id
                            && message.SenderId != currentUserId
                            && message.ReadAt == null
                            && message.DeletedAt == null
                        )
                    : 0;

            var history = histories.GetValueOrDefault(conversation.Id);
            var lastAt = lastMessageTimestamp ?? conversation.CreatedAt;
            if (history != null && history.Last > lastAt)
            {
                lastAt = history.Last;
            }
            result.Add(
                new
                {
                    conversation.Id,

                    peer = ToPublicProfile(peer),
                    previousKeys = peer.KeyVersion > 0 && conversation.Status == "Accepted"
                        ? await database
                            .PreviousKeys.Where(key => key.UserId == peer.Id)
                            .Select(key => new { key.Version, key.PublicKey })
                            .ToListAsync()
                        : null,

                    status = conversation.Status,

                    requestedBy = conversation.RequestedBy,

                    blockedByMe = conversation.BlockedBy == currentUserId,

                    online = conversation.Status == "Accepted" && connections.Online(peer.Id),

                    unreadCount,

                    lastAt,
                    lastCallAt = history?.Last,
                    missedCallCount = history?.Missed ?? 0,
                }
            );
        }

        return Results.Ok(result);
    }

    [HttpPost("/api/conversations")]
    public async Task<IResult> CreateConversationAsync(
        [FromBody] StartConversation request,
        [FromServices] ApplicationDbContext database,
        [FromServices] IHubContext<ChatHub> hub
    )
    {
        var httpContext = HttpContext;

        var currentUserId = Security.GetCurrentUserId(httpContext);

        if ((await database.Accounts.FindAsync(currentUserId))!.PublicKey.Length == 0)
        {
            return Error("Créez votre coffre.");
        }

        var peer = await database.Accounts.SingleOrDefaultAsync(x =>
            x.Handle == ContactHandle.Normalize(request.Handle) && x.PublicKey != ""
        );

        if (peer is null || peer.Id == currentUserId)
        {
            return Error("Ce contact est indisponible.", 404);
        }

        var participantIds = new[] { currentUserId, peer.Id }.Order().ToArray();

        var pair = string.Join(":", participantIds);

        var conversation = await database.Conversations.SingleOrDefaultAsync(x => x.Pair == pair);

        if (conversation is null)
        {
            conversation = new Conversation
            {
                A = participantIds[0],

                B = participantIds[1],

                Pair = pair,

                Status = "Pending",

                RequestedBy = currentUserId,

                CreatedAt = Security.UtcNow,
            };

            database.Conversations.Add(conversation);

            await database.SaveChangesAsync();
        }

        if (conversation.Status == "Blocked" || conversation.Status == "Declined")
        {
            return Error("Cette conversation est indisponible.", 409);
        }

        if (conversation.Status == "NotRequested")
        {
            conversation.Status = "Pending";

            conversation.RequestedBy = currentUserId;

            await database.SaveChangesAsync();
        }

        await NotifyConversationChangedAsync(database, hub, conversation.Id);

        return Results.Ok(new { conversation.Id });
    }

    [HttpPost("/api/conversations/{id}/decision")]
    public async Task<IResult> DecideConversationAsync(
        [FromRoute] string id,
        [FromBody] ConversationDecision request,
        [FromServices] CallEvents events,
        [FromServices] ApplicationDbContext database,
        [FromServices] IHubContext<ChatHub> hub
    )
    {
        var currentUserId = Security.GetCurrentUserId(HttpContext);

        var conversation = await database.Conversations.FindAsync(id);

        if (
            conversation is null
            || (conversation.A != currentUserId && conversation.B != currentUserId)
        )
        {
            return Results.NotFound();
        }

        if (request.Action == "block")
        {
            if (conversation.Status == "Blocked")
                return Results.NoContent();

            conversation.Status = "Blocked";

            conversation.BlockedBy = currentUserId;
        }
        else
        {
            if (conversation.Status != "Pending" || conversation.RequestedBy == currentUserId)
            {
                return Error("Cette demande ne peut pas être traitée.", 409);
            }

            if (request.Action != "accept" && request.Action != "decline")
            {
                return Error("Décision invalide.");
            }

            conversation.Status = request.Action == "accept" ? "Accepted" : "Declined";
        }

        await database.SaveChangesAsync();
        if (conversation.Status == "Blocked")
        {
            await events.End(conversation: id);
        }
        await NotifyConversationChangedAsync(database, hub, conversation.Id);
        return Results.NoContent();
    }
}
