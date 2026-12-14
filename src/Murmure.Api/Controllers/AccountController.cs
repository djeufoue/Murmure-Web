using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class AccountController : MurmureControllerBase
{
    [HttpGet("/api/me")]
    public async Task<IResult> GetCurrentAccountAsync([FromServices] ApplicationDbContext database)
    {
        var httpContext = HttpContext;

        var account = (await database.Accounts.FindAsync(Security.GetCurrentUserId(httpContext)))!;

        return Results.Ok(
            new
            {
                account.Id,
                account.Handle,
                account.DisplayName,
                account.PublicKey,
                account.KeyVersion,
                account.KeyBackup,
                account.BackupAt,
                account.ReminderEnabled,
                account.ReminderHours,
                account.ReminderSubject,
                account.ReminderBody,
                defaultReminderSubject = Account.DefaultReminderSubject,
                reminderSender = VerificationEmail.ReminderSender,
                sessionId = Security.GetCurrentSessionId(httpContext),
                localMode = true,
            }
        );
    }

    [HttpPut("/api/me/reminders")]
    public async Task<IResult> SaveRemindersAsync(
        [FromBody] ReminderPreferences preferences,
        [FromServices] ApplicationDbContext database
    )
    {
        if (!preferences.ValidHours())
        {
            return Error("Choisissez un délai de 1 à 72 heures.");
        }

        if (!preferences.ValidText())
        {
            return Error(
                "Objet sur une ligne de 100 caractères maximum et message de 500 caractères maximum."
            );
        }

        var account = (await database.Accounts.FindAsync(Security.GetCurrentUserId(HttpContext)))!;
        preferences.ApplyText(account);

        if (preferences.Enabled && !account.ReminderEnabled)
        {
            account.ReminderThrough = Security.UtcNow;
        }
        account.ReminderEnabled = preferences.Enabled;
        account.ReminderHours = preferences.Hours;
        await database.SaveChangesAsync();
        return Results.NoContent();
    }

    [HttpPost("/api/account/setup")]
    public async Task<IResult> SetupAccountAsync(
        [FromBody] SetupAccount request,
        [FromServices] ApplicationDbContext database
    )
    {
        var httpContext = HttpContext;

        var account = (await database.Accounts.FindAsync(Security.GetCurrentUserId(httpContext)))!;

        if (account.PublicKey.Length > 0)
        {
            return Error("Le coffre existe déjà.", 409);
        }

        var handle = ContactHandle.Normalize(request.Handle);

        if (!Regex.IsMatch(handle, "^[a-z][a-z0-9._-]{2,29}$"))
        {
            return Error("Pseudonyme : 3 à 30 caractères, lettres, chiffres, point, tiret.");
        }

        if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Length > 60)
        {
            return Error("Nom affiché invalide.");
        }

        if (
            !Security.IsArmoredPayload(request.PublicKey ?? "", "PUBLIC KEY BLOCK", 16000)
            || !Security.IsArmoredPayload(request.KeyBackup ?? "", "PRIVATE KEY BLOCK", 24000)
        )
        {
            return Error("Clés invalides.");
        }

        if (await database.Accounts.AnyAsync(x => x.Handle == handle))
        {
            return Error("Ce pseudonyme est déjà utilisé.", 409);
        }

        account.Handle = handle;
        account.DisplayName = request.DisplayName.Trim();
        account.PublicKey = request.PublicKey!;
        account.KeyBackup = request.KeyBackup!;
        account.BackupAt = Security.UtcNow;

        await database.SaveChangesAsync();

        return Results.Ok(ToPublicProfile(account));
    }
}
