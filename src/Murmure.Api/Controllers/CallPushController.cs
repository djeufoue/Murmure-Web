using Microsoft.AspNetCore.Mvc;

namespace Murmure.Api.Controllers;

[ApiController]
[Route("api/call-push")]
public sealed class CallPushController(CallPush push, CallRegistry calls) : MurmureControllerBase
{
    [HttpGet("pending")]
    public IResult Pending() =>
        Results.Ok(new { ringing = calls.Pending(Security.GetCurrentUserId(HttpContext)) != null });

    [HttpGet]
    public IResult Settings() => Results.Ok(new { push.PublicKey });

    [HttpPost]
    public IResult Subscribe([FromBody] CallSubscription request) =>
        push.Register(
            Security.GetCurrentSessionId(HttpContext),
            Security.GetCurrentUserId(HttpContext),
            request
        )
            ? Results.NoContent()
            : Results.BadRequest();

    [HttpDelete]
    public IResult Disable()
    {
        push.Forget(Security.GetCurrentSessionId(HttpContext));
        return Results.NoContent();
    }
}
