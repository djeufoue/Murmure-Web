using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
[Route("api/conversations/{id}/calls")]
public sealed class CallsController(ApplicationDbContext database, IHubContext<ChatHub> hub)
    : MurmureControllerBase
{
    [HttpGet]
    public async Task<IResult> List(string id, [FromQuery] Guid? before)
    {
        var user = Security.GetCurrentUserId(HttpContext);
        if (!await IsConversationMemberAsync(database, id, user))
        {
            return Results.NotFound();
        }
        var query = database.VisibleCalls(user).Where(c => c.ConversationId == id).AsNoTracking();
        if (before is { } cursor)
        {
            var marker = await query.SingleOrDefaultAsync(c => c.Id == cursor);
            if (marker == null)
            {
                return Results.NotFound();
            }
            query = query.Where(c =>
                c.CreatedAt < marker.CreatedAt
                || (c.CreatedAt == marker.CreatedAt && c.Id.CompareTo(cursor) < 0)
            );
        }
        var calls = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Take(101)
            .Select(c => new
            {
                c.Id,
                c.CreatedAt,
                c.Video,
                c.Outcome,
                c.DurationSeconds,
                outgoing = c.CallerId == user,
                unseen = c.CallerId != user && c.Outcome == "missed" && c.SeenAt == null,
            })
            .ToListAsync();
        return Results.Ok(new { items = calls.Take(100), hasMore = calls.Count > 100 });
    }

    [HttpPost("seen")]
    public async Task<IResult> Seen(string id, [FromBody] Guid[] ids)
    {
        var user = Security.GetCurrentUserId(HttpContext);
        if (ids.Length is 0 or > 100)
        {
            return Results.BadRequest();
        }
        if (!await IsConversationMemberAsync(database, id, user))
        {
            return Results.NotFound();
        }
        var calls = await database
            .VisibleCalls(user)
            .Where(c =>
                c.ConversationId == id
                && c.CallerId != user
                && c.Outcome == "missed"
                && c.SeenAt == null
                && ids.Contains(c.Id)
            )
            .ToListAsync();
        if (calls.Count > 0)
        {
            foreach (var call in calls)
            {
                call.SeenAt = Security.UtcNow;
            }
            await database.SaveChangesAsync();
            await hub.Clients.Group(user).SendAsync("CallsChanged", id);
        }
        return Results.NoContent();
    }
}
