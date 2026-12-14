using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class ContactsController : MurmureControllerBase
{
    [HttpGet("/api/contacts/{handle}")]
    public async Task<IResult> FindContact(
        [FromRoute] string handle,
        [FromServices] ApplicationDbContext database
    )
    {
        var normalizedHandle = handle.TrimStart('@').ToLowerInvariant();

        var account = await database.Accounts.SingleOrDefaultAsync(x =>
            x.Handle == normalizedHandle && x.PublicKey != ""
        );

        return account is null ? Results.NotFound() : Results.Ok(ToPublicProfile(account));
    }
}
