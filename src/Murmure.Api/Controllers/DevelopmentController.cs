using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class DevelopmentController : MurmureControllerBase
{
    [HttpGet("/api/health")]
    public IResult Health(
        [FromServices] VerificationEmail emailDelivery,
        [FromServices] CallPush push,
        [FromServices] CallIce relay,
        [FromServices] IWebHostEnvironment environment
    )
    {
        return Results.Ok(
            new
            {
                status = "ok",
                callRelayConfigured = relay.Configured,
                callPushConfigured = !string.IsNullOrEmpty(push.PublicKey),
                mode = environment.IsDevelopment() ? "local-development" : "production",
                emailDelivery = emailDelivery.IsDemo ? "local" : "email",
            }
        );
    }

    [HttpGet("/api/dev/inbox")]
    public IResult Inbox(
        [FromServices] DevInbox inbox,
        [FromServices] VerificationEmail emailDelivery
    )
    {
        return emailDelivery.IsDemo ? Results.Ok(inbox.Read()) : Results.NotFound();
    }
}
