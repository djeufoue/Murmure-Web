namespace Murmure.Api.Models;

// Only the summary is persisted. Signalling IDs and WebRTC data never enter this table.
public sealed class CallRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string ConversationId { get; set; }
    public required string CallerId { get; set; }
    public int CallerVersion { get; set; }
    public int ReceiverVersion { get; set; }
    public bool Video { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string Outcome { get; set; }
    public int DurationSeconds { get; set; }
    public DateTimeOffset? SeenAt { get; set; }
}
