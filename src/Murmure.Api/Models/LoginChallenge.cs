using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.Models;

public class LoginChallenge
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string? SessionId { get; set; }
    public string? Purpose { get; set; }
    public string Email { get; set; } = "";
    public string CodeHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    public bool CanVerify(string purpose, string? sessionId, DateTimeOffset now) =>
        Purpose == purpose && SessionId == sessionId && !Used && ExpiresAt > now && Attempts < 5;

    public int Attempts { get; set; }
    public bool Used { get; set; }
}
