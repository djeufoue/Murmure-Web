namespace Murmure.Api.Models;

public sealed class PreviousKey
{
    public string UserId { get; set; } = "";
    public int Version { get; set; }
    public string PublicKey { get; set; } = "";
}
