namespace Murmure.Api.Models;

public sealed class MessageReaction
{
    public string MessageId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Ciphertext { get; set; } = "";
}
