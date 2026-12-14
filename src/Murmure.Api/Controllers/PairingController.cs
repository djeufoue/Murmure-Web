using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class PairingController : MurmureControllerBase
{
    [HttpPost("/api/pairing")]
    public async Task<IResult> StartPairingAsync(
        [FromBody] PairStart request,
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        if (!Security.IsArmoredPayload(request.PublicKey ?? "", "PUBLIC KEY BLOCK", 16000))
        {
            return Error("Clé invalide.");
        }

        var obsoleteRequests = await database
            .PairRequests.Where(x =>
                x.SessionId == Security.GetCurrentSessionId(httpContext)
                || x.ExpiresAt < Security.UtcNow
            )
            .ToListAsync();
        database.PairRequests.RemoveRange(obsoleteRequests);

        var pairingRequest = new PairRequest
        {
            UserId = Security.GetCurrentUserId(httpContext),
            SessionId = Security.GetCurrentSessionId(httpContext),
            PublicKey = request.PublicKey!,
            ExpiresAt = Security.UtcNow.AddSeconds(600),
        };
        database.PairRequests.Add(pairingRequest);

        await database.SaveChangesAsync();

        return Results.Ok(pairingRequest);
    }

    [HttpGet("/api/pairing")]
    public async Task<IResult> ListPendingPairingsAsync(
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        return Results.Ok(
            await database
                .PairRequests.Where(x =>
                    x.UserId == Security.GetCurrentUserId(httpContext)
                    && x.ExpiresAt > Security.UtcNow
                    && x.Envelope == ""
                )
                .ToListAsync()
        );
    }

    [HttpGet("/api/pairing/{id}")]
    public async Task<IResult> GetPairingAsync(
        [FromRoute] string id,
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        var pairingRequest = await database.PairRequests.FindAsync(id);
        return
            pairingRequest is null
            || pairingRequest.UserId != Security.GetCurrentUserId(httpContext)
            || pairingRequest.SessionId != Security.GetCurrentSessionId(httpContext)
            || pairingRequest.ExpiresAt <= Security.UtcNow
            ? Results.NotFound()
            : Results.Ok(pairingRequest);
    }

    [HttpPost("/api/pairing/{id}/approve")]
    public async Task<IResult> ApprovePairingAsync(
        [FromRoute] string id,
        [FromBody] PairApprove request,
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        var pairingRequest = await database.PairRequests.FindAsync(id);

        if (
            pairingRequest is null
            || pairingRequest.UserId != Security.GetCurrentUserId(httpContext)
            || pairingRequest.SessionId == Security.GetCurrentSessionId(httpContext)
            || pairingRequest.ExpiresAt <= Security.UtcNow
            || pairingRequest.Envelope != ""
        )
        {
            return Results.NotFound();
        }

        if (!Security.IsArmoredPayload(request.Envelope ?? "", "MESSAGE", 48000))
        {
            return Error("Transfert invalide.");
        }

        pairingRequest.Envelope = request.Envelope!;

        await database.SaveChangesAsync();

        return Results.NoContent();
    }

    [HttpDelete("/api/pairing/{id}")]
    public async Task<IResult> DeletePairingAsync(
        [FromRoute] string id,
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        var pairingRequest = await database.PairRequests.FindAsync(id);

        if (
            pairingRequest is null
            || pairingRequest.UserId != Security.GetCurrentUserId(httpContext)
        )
        {
            return Results.NotFound();
        }

        database.PairRequests.Remove(pairingRequest);

        await database.SaveChangesAsync();

        return Results.NoContent();
    }
}
