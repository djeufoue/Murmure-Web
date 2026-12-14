using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class SessionsController : MurmureControllerBase
{
    [HttpPost("/api/activity")]
    public async Task<IResult> RenewActiveSessionAsync([FromServices] ApplicationDbContext database)
    {
        var httpContext = HttpContext;

        var session = (
            await database.Sessions.FindAsync(Security.GetCurrentSessionId(httpContext))
        )!;

        if (session.RenewedAt <= Security.UtcNow.AddSeconds(-86400))
        {
            session.RenewedAt = Security.UtcNow;
            session.ExpiresAt = Security.UtcNow.AddSeconds(Security.SessionLifetimeSeconds);

            var renewedToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            session.TokenHash = Security.Hash(renewedToken);

            await database.SaveChangesAsync();
            Security.SetCookie(httpContext, renewedToken, session.ExpiresAt);
        }

        return Results.Ok(new { session.ExpiresAt });
    }

    [HttpGet("/api/sessions")]
    public async Task<IResult> ListSessionsAsync([FromServices] ApplicationDbContext database)
    {
        var httpContext = HttpContext;

        return Results.Ok(
            await database
                .Sessions.Where(x =>
                    x.UserId == Security.GetCurrentUserId(httpContext)
                    && x.ExpiresAt > Security.UtcNow
                )
                .Select(x => new
                {
                    x.Id,
                    x.Label,
                    x.CreatedAt,
                    x.RenewedAt,
                    x.ExpiresAt,
                })
                .ToListAsync()
        );
    }

    [HttpDelete("/api/sessions/{id}")]
    public async Task<IResult> RevokeSessionAsync(
        [FromRoute] string id,
        [FromServices] ApplicationDbContext database,
        [FromServices] Connections connections
    )
    {
        var httpContext = HttpContext;

        var session = await database.Sessions.FindAsync(id);

        if (session is null || session.UserId != Security.GetCurrentUserId(httpContext))
        {
            return Results.NotFound();
        }

        database.Sessions.Remove(session);

        await database.SaveChangesAsync();
        connections.Revoke(id);

        if (id == Security.GetCurrentSessionId(httpContext))
        {
            httpContext.Response.Cookies.Delete(Security.Cookie);
        }

        return Results.NoContent();
    }

    [HttpPost("/api/logout")]
    public async Task<IResult> Logout(
        [FromServices] ApplicationDbContext database,
        [FromServices] Connections connections
    )
    {
        var httpContext = HttpContext;

        var id = Security.GetCurrentSessionId(httpContext);

        var session = await database.Sessions.FindAsync(id);

        if (session is not null)
        {
            database.Sessions.Remove(session);

            await database.SaveChangesAsync();
        }

        connections.Revoke(id);
        httpContext.Response.Cookies.Delete(Security.Cookie);

        return Results.NoContent();
    }
}
