using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

public abstract class MurmureControllerBase : ControllerBase
{
    protected IResult Error(string message, int status = 400) =>
        Results.Json(new { error = message }, statusCode: status);

    protected object ToPublicProfile(Account account) =>
        new
        {
            account.Id,
            account.Handle,
            account.DisplayName,
            account.PublicKey,
            account.KeyVersion,
        };

    protected async Task<bool> IsConversationMemberAsync(
        ApplicationDbContext database,
        string id,
        string user
    ) =>
        await database.Conversations.AnyAsync(x =>
            x.Id == id && x.Status == "Accepted" && (x.A == user || x.B == user)
        );

    protected async Task NotifyConversationChangedAsync(
        ApplicationDbContext database,
        IHubContext<ChatHub> hub,
        string id,
        string? messageId = null
    )
    {
        var conversation = await database.Conversations.FindAsync(id);

        if (conversation is not null)
        {
            await hub
                .Clients.Groups(conversation.A, conversation.B)
                .SendAsync("Changed", new { conversationId = id, messageId });
        }
    }
}
