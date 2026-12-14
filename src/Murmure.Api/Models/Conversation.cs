using Microsoft.EntityFrameworkCore;
using Murmure.Api.Models;

namespace Murmure.Api.Models;

public class Conversation
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public string Pair { get; set; } = "";
    public string Status { get; set; } = "NotRequested";
    public string RequestedBy { get; set; } = "";
    public string BlockedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
