using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.Models;

public class ChatMessage
{
    public string Id { get; set; } = "";
    public string ConversationId { get; set; } = "";
    public int SenderVersion { get; set; }
    public int RecipientVersion { get; set; }
    public string SenderId { get; set; } = "";
    public string Ciphertext { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset? PlayedAt { get; set; }
    public List<MessageReaction> Reactions { get; set; } = [];
    public int AttachmentBytes { get; set; }
    public int AudioBytes { get; set; }
    public int Revision { get; set; } = 1;
}
