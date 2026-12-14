using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class MessagesController : MurmureControllerBase
{
    [HttpGet("/api/conversations/{id}/messages")]
    public async Task<IResult> ListMessages(
        [FromRoute] string id,
        [FromQuery] long? before,
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        if (!await IsConversationMemberAsync(database, id, Security.GetCurrentUserId(httpContext)))
        {
            return Results.NotFound();
        }

        var query = database
            .VisibleMessages(Security.GetCurrentUserId(HttpContext))
            .Include(message => message.Reactions)
            .Where(x => x.ConversationId == id);

        if (before.HasValue)
        {
            query = query.Where(x =>
                x.CreatedAt < DateTimeOffset.FromUnixTimeMilliseconds(before.Value)
            );
        }

        return Results.Ok(
            await query
                .OrderByDescending(x => x.CreatedAt)
                .Take(100)
                .OrderBy(x => x.CreatedAt)
                .ToListAsync()
        );
    }

    [HttpGet("/api/conversations/{id}/messages/{mid}")]
    public async Task<IResult> GetMessage(
        [FromRoute] string id,
        [FromRoute(Name = "mid")] string messageId,
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        if (!await IsConversationMemberAsync(database, id, Security.GetCurrentUserId(httpContext)))
        {
            return Results.NotFound();
        }

        var message = await database
            .VisibleMessages(Security.GetCurrentUserId(HttpContext))
            .SingleOrDefaultAsync(item => item.Id == messageId);

        if (message is not null && message.ConversationId == id)
        {
            await database.Entry(message).Collection(item => item.Reactions).LoadAsync();
        }
        return message is null || message.ConversationId != id
            ? Results.NotFound()
            : Results.Ok(message);
    }

    [RequestSizeLimit(14 * 1024 * 1024)]
    [HttpPost("/api/conversations/{id}/messages")]
    public async Task<IResult> SendMessageAsync(
        [FromRoute] string id,
        [FromBody] SendMessage request,
        [FromServices] ApplicationDbContext database,
        [FromServices] IHubContext<ChatHub> hub
    )
    {
        var httpContext = HttpContext;

        var currentUserId = Security.GetCurrentUserId(httpContext);

        if (!await IsConversationMemberAsync(database, id, currentUserId))
        {
            return Results.NotFound();
        }

        if (
            !Guid.TryParseExact(request.Id, "D", out var messageGuid)
            || request.Id != messageGuid.ToString("D")
            || request.Revision != 1
            || !Security.IsArmoredPayload(request.Ciphertext ?? "", "MESSAGE", 64000)
        )
        {
            return Error("Message invalide.");
        }

        var conversation = (await database.Conversations.FindAsync(id))!;
        var peerId = conversation.A == currentUserId ? conversation.B : conversation.A;
        if (
            request.SenderVersion != (await database.Accounts.FindAsync(currentUserId))!.KeyVersion
            || request.RecipientVersion != (await database.Accounts.FindAsync(peerId))!.KeyVersion
        )
        {
            return Error(
                "La clé a changé. Actualisez et vérifiez les empreintes avant de renvoyer.",
                409
            );
        }
        var existingMessage = await database.Messages.FindAsync(request.Id);

        if (existingMessage is not null)
        {
            return
                existingMessage.ConversationId == id
                && existingMessage.SenderId == currentUserId
                && existingMessage.Ciphertext == request.Ciphertext
                ? Results.Ok(existingMessage)
                : Error("Identifiant de message déjà utilisé.", 409);
        }
        // Strict monotonic sequence for paging, including messages sent in the same millisecond.

        var fileStorage = HttpContext.RequestServices.GetRequiredService<EncryptedFileStorage>();
        if (request.AudioCiphertext is not null && request.AttachmentCiphertext is not null)
        {
            return Error("Un seul fichier par message.");
        }
        var fileCiphertext = request.AttachmentCiphertext ?? request.AudioCiphertext;
        if (fileCiphertext is not null)
        {
            if (
                !Security.IsArmoredPayload(
                    fileCiphertext,
                    "MESSAGE",
                    EncryptedFileStorage.MaximumCiphertextLength
                ) || fileCiphertext.Any(character => character > 127)
            )
            {
                return Error("Fichier chiffré invalide ou trop volumineux.");
            }
            var usedBytes = await database
                .Messages.Where(message => message.SenderId == currentUserId)
                .SumAsync(message => (long)message.AudioBytes + message.AttachmentBytes);
            if (usedBytes + fileCiphertext.Length > 100L * 1024 * 1024)
            {
                return Error("Limite de stockage des fichiers atteinte (100 Mo par compte).", 413);
            }
        }

        var latestMessageTimestamp = await database.Messages.MaxAsync(x =>
            (DateTimeOffset?)x.CreatedAt
        ) ?? DateTimeOffset.MinValue;

        var sentAt = DateTimeOffset.FromUnixTimeMilliseconds(
            Security.UtcNow.ToUnixTimeMilliseconds()
        );
        var message = new ChatMessage
        {
            Id = request.Id,
            ConversationId = id,
            SenderId = currentUserId,
            SenderVersion = request.SenderVersion,
            RecipientVersion = request.RecipientVersion,
            Ciphertext = request.Ciphertext!,
            AttachmentBytes = request.AttachmentCiphertext?.Length ?? 0,
            AudioBytes = request.AudioCiphertext?.Length ?? 0,
            CreatedAt =
                sentAt > latestMessageTimestamp
                    ? sentAt
                    : latestMessageTimestamp.AddMilliseconds(1),
        };
        database.Messages.Add(message);

        if (fileCiphertext is not null)
        {
            await fileStorage.SaveAsync(message.Id, fileCiphertext);
        }

        try
        {
            await database.SaveChangesAsync();
        }
        catch
        {
            if (fileCiphertext is not null)
            {
                fileStorage.Remove(message.Id);
            }
            throw;
        }

        await NotifyConversationChangedAsync(database, hub, id, request.Id);

        return Results.Ok(message);
    }

    [HttpDelete("/api/conversations/{id}/messages/{messageId}")]
    public async Task<IResult> DeleteMessageAsync(
        string id,
        string messageId,
        [FromServices] ApplicationDbContext database,
        [FromServices] IHubContext<ChatHub> hub,
        [FromServices] EncryptedFileStorage storage
    )
    {
        var currentUserId = Security.GetCurrentUserId(HttpContext);
        if (!await IsConversationMemberAsync(database, id, currentUserId))
        {
            return Results.NotFound();
        }

        var message = await database
            .VisibleMessages(currentUserId)
            .Include(item => item.Reactions)
            .SingleOrDefaultAsync(item => item.Id == messageId && item.ConversationId == id);
        if (message is null || message.SenderId != currentUserId)
        {
            return Results.NotFound();
        }

        if (message.DeletedAt is null)
        {
            message.DeletedAt = Security.UtcNow;
            message.Ciphertext = "";
            message.AudioBytes = 0;
            message.AttachmentBytes = 0;
            message.Revision++;
            database.MessageReactions.RemoveRange(message.Reactions);
            await database.SaveChangesAsync();
        }

        storage.Remove(messageId);
        await NotifyConversationChangedAsync(database, hub, id, messageId);
        return Results.NoContent();
    }

    [HttpPut("/api/conversations/{id}/messages/{mid}")]
    public async Task<IResult> EditMessageAsync(
        [FromRoute] string id,
        [FromRoute(Name = "mid")] string messageId,
        [FromBody] SendMessage request,
        [FromServices] ApplicationDbContext database,
        [FromServices] IHubContext<ChatHub> hub
    )
    {
        var httpContext = HttpContext;

        if (!await IsConversationMemberAsync(database, id, Security.GetCurrentUserId(httpContext)))
        {
            return Results.NotFound();
        }

        var message = await database
            .VisibleMessages(Security.GetCurrentUserId(HttpContext))
            .SingleOrDefaultAsync(item => item.Id == messageId);

        if (
            message is null
            || message.ConversationId != id
            || message.SenderId != Security.GetCurrentUserId(httpContext)
        )
        {
            return Results.NotFound();
        }

        if (message.DeletedAt is not null)
        {
            return Results.NotFound();
        }

        if (
            message.AudioBytes > 0
            || message.AttachmentBytes > 0
            || request.AttachmentCiphertext is not null
            || request.AudioCiphertext is not null
        )
        {
            return Error("Les messages avec un fichier ne sont pas modifiables.");
        }

        if (
            message.SenderVersion != request.SenderVersion
            || message.RecipientVersion != request.RecipientVersion
            || !await IsCurrentMessageAsync(database, id, messageId)
        )
        {
            return Error("Ce message appartient à un ancien coffre.", 409);
        }

        if (request.Id != messageId || request.Revision != message.Revision + 1)
        {
            return Error("Version de message périmée.", 409);
        }

        if (!Security.IsArmoredPayload(request.Ciphertext ?? "", "MESSAGE", 64000))
        {
            return Error("Message invalide.");
        }

        message.Ciphertext = request.Ciphertext!;
        message.Revision++;
        message.EditedAt = Security.UtcNow;

        await database.SaveChangesAsync();

        await NotifyConversationChangedAsync(database, hub, id, request.Id);

        return Results.Ok(message);
    }

    [HttpPost("/api/conversations/{id}/receipts")]
    public async Task<IResult> AcknowledgeMessagesAsync(
        string id,
        [FromBody] MessageReceipt request,
        [FromServices] ApplicationDbContext database,
        [FromServices] IHubContext<ChatHub> hub
    )
    {
        var userId = Security.GetCurrentUserId(HttpContext);
        if (!await IsConversationMemberAsync(database, id, userId))
        {
            return Results.NotFound();
        }
        if (request.MessageIds is null || request.MessageIds.Length is < 1 or > 100)
        {
            return Results.BadRequest();
        }
        var now = Security.UtcNow;
        var query = database
            .VisibleMessages(userId)
            .Where(message =>
                message.ConversationId == id
                && message.SenderId != userId
                && request.MessageIds.Contains(message.Id)
            );
        var updated =
            request.Played
                ? await query
                    .Where(message => message.AudioBytes > 0 && message.PlayedAt == null)
                    .ExecuteUpdateAsync(setters =>
                        setters
                            .SetProperty(message => message.PlayedAt, now)
                            .SetProperty(
                                message => message.ReadAt,
                                message => message.ReadAt ?? now
                            )
                            .SetProperty(
                                message => message.DeliveredAt,
                                message => message.DeliveredAt ?? now
                            )
                    )
            : request.Read
                ? await query
                    .Where(message => message.ReadAt == null)
                    .ExecuteUpdateAsync(setters =>
                        setters
                            .SetProperty(
                                message => message.DeliveredAt,
                                message => message.DeliveredAt ?? now
                            )
                            .SetProperty(message => message.ReadAt, now)
                    )
            : await query
                .Where(message => message.DeliveredAt == null)
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(message => message.DeliveredAt, now)
                );
        if (updated > 0)
        {
            await NotifyConversationChangedAsync(database, hub, id, "");
        }
        return Results.NoContent();
    }

    [HttpGet("/api/conversations/{id}/messages/{messageId}/attachment")]
    [HttpGet("/api/conversations/{id}/messages/{messageId}/audio")]
    public async Task<IResult> GetEncryptedFileAsync(
        string id,
        string messageId,
        [FromServices] ApplicationDbContext database,
        [FromServices] EncryptedFileStorage storage
    )
    {
        if (!await IsConversationMemberAsync(database, id, Security.GetCurrentUserId(HttpContext)))
        {
            return Results.NotFound();
        }
        var message = await database
            .VisibleMessages(Security.GetCurrentUserId(HttpContext))
            .SingleOrDefaultAsync(item => item.Id == messageId);
        if (
            message is null
            || message.ConversationId != id
            || message.DeletedAt != null
            || (
                Request
                    .Path.Value!.TrimEnd('/')
                    .EndsWith("/attachment", StringComparison.OrdinalIgnoreCase)
                    ? message.AttachmentBytes
                    : message.AudioBytes
            ) == 0
        )
        {
            return Results.NotFound();
        }
        var path = storage.FilePath(messageId);
        if (!System.IO.File.Exists(path))
            return Results.NotFound();
        return Results.Json(new { ciphertext = await System.IO.File.ReadAllTextAsync(path) });
    }

    private static Task<bool> IsCurrentMessageAsync(
        ApplicationDbContext database,
        string id,
        string messageId
    ) =>
        (
            from message in database.Messages
            join conversation in database.Conversations
                on message.ConversationId equals conversation.Id
            join sender in database.Accounts on message.SenderId equals sender.Id
            join recipient in database.Accounts
                on (
                    message.SenderId == conversation.A ? conversation.B : conversation.A
                ) equals recipient.Id
            where
                message.Id == messageId
                && message.ConversationId == id
                && message.DeletedAt == null
                && message.SenderVersion == sender.KeyVersion
                && message.RecipientVersion == recipient.KeyVersion
            select message.Id
        ).AnyAsync();

    [HttpPut("/api/conversations/{id}/messages/{messageId}/reaction")]
    public async Task<IResult> SetReactionAsync(
        string id,
        string messageId,
        [FromBody] ReactionRequest request,
        [FromServices] ApplicationDbContext database,
        [FromServices] IHubContext<ChatHub> hub
    )
    {
        var userId = Security.GetCurrentUserId(HttpContext);
        if (
            !await IsConversationMemberAsync(database, id, userId)
            || !await IsCurrentMessageAsync(database, id, messageId)
        )
        {
            return Results.NotFound();
        }
        if (
            request.Ciphertext is not null
            && !Security.IsArmoredPayload(request.Ciphertext, "MESSAGE", 16000)
        )
        {
            return Error("Réaction invalide.");
        }
        var reaction = await database.MessageReactions.FindAsync(messageId, userId);
        if (request.Ciphertext is null)
        {
            if (reaction is not null)
                database.MessageReactions.Remove(reaction);
        }
        else if (reaction is null)
        {
            database.MessageReactions.Add(
                new MessageReaction
                {
                    MessageId = messageId,
                    UserId = userId,
                    Ciphertext = request.Ciphertext,
                }
            );
        }
        else
        {
            reaction.Ciphertext = request.Ciphertext;
        }
        await database.SaveChangesAsync();
        await NotifyConversationChangedAsync(database, hub, id);
        return Results.NoContent();
    }
}
