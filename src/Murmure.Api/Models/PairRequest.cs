using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.Models;

public class PairRequest
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UserId { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string PublicKey { get; set; } = "";
    public string Envelope { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
}
