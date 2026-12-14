using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Murmure.Api.Controllers;

[ApiController]
public sealed class AuthController : MurmureControllerBase
{
    [HttpPost("/api/auth/login")]
    [EnableRateLimiting("password-login")]
    public async Task<IResult> Login(
        [FromBody] PasswordLogin request,
        [FromServices] ApplicationDbContext database,
        [FromServices] AccountPasswords passwords
    )
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (email.Length > 254 || request.Password.Length > 256)
        {
            return InvalidLogin();
        }
        var account = await database.Accounts.SingleOrDefaultAsync(x => x.Email == email);
        if (!passwords.TryLogin(account, request.Password, Security.UtcNow))
        {
            await database.SaveChangesAsync();
            return InvalidLogin();
        }

        return await StartSessionAsync(database, account!);
    }

    private IResult InvalidLogin() =>
        Error("Email ou mot de passe incorrect. Après cinq échecs, patientez cinq minutes.", 401);

    [HttpPost("/api/auth/request")]
    public async Task<IResult> RequestCode(
        [FromBody] RequestCode request,
        [FromServices] ApplicationDbContext database,
        [FromServices] VerificationEmail emailDelivery,
        [FromServices] OtpHasher otp
    )
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();

        if (
            email.Length > 254
            || !MailAddress.TryCreate(email, out var parsedAddress)
            || parsedAddress.Address != email
        )
        {
            return Error("Adresse email invalide.");
        }

        if (request.Purpose is not ("register" or "reset"))
        {
            return Error("Demande de code invalide.");
        }

        return await SendCodeAsync(email, request.Purpose, null, database, emailDelivery, otp);
    }

    [HttpPost("/api/account/vault/request")]
    public async Task<IResult> RequestVaultReset(
        [FromServices] ApplicationDbContext database,
        [FromServices] VerificationEmail emailDelivery,
        [FromServices] OtpHasher otp
    )
    {
        var account = (await database.Accounts.FindAsync(Security.GetCurrentUserId(HttpContext)))!;
        if (account.PublicKey.Length == 0)
        {
            return Error("Aucun coffre existant.");
        }
        return await SendCodeAsync(
            account.Email,
            "vault",
            Security.GetCurrentSessionId(HttpContext),
            database,
            emailDelivery,
            otp
        );
    }

    private async Task<IResult> SendCodeAsync(
        string email,
        string purpose,
        string? sessionId,
        ApplicationDbContext database,
        VerificationEmail emailDelivery,
        OtpHasher otp
    )
    {
        var now = Security.UtcNow;

        var recentChallenges = await database
            .Challenges.Where(x => x.Email == email && x.CreatedAt > now.AddSeconds(-3600))
            .ToListAsync();

        if (
            recentChallenges.Count >= 5
            || recentChallenges.Any(x =>
                (x.Purpose == "vault") == (purpose == "vault") && x.CreatedAt > now.AddSeconds(-60)
            )
        )
        {
            return Error(
                "Patientez avant de demander un nouveau code (60 secondes ; 5 envois par heure).",
                429
            );
        }

        foreach (
            var previousChallenge in await database
                .Challenges.Where(x =>
                    x.Email == email && !x.Used && (x.Purpose == "vault") == (purpose == "vault")
                )
                .ToListAsync()
        )
        {
            previousChallenge.Used = true;
        }

        var challenge = new LoginChallenge
        {
            Email = email,
            Purpose = purpose,
            SessionId = sessionId,
            CreatedAt = now,
            ExpiresAt = now.AddSeconds(600),
        };

        var code = RandomNumberGenerator.GetInt32(10000, 100000).ToString();
        challenge.CodeHash = otp.Hash(challenge.Id, code);
        database.Challenges.Add(challenge);

        await database.SaveChangesAsync();
        try
        {
            await emailDelivery.SendAsync(challenge, code, HttpContext.RequestAborted);
        }
        catch
        {
            // Never expose SMTP exceptions: they can contain addresses or credentials.
            challenge.Used = true;
            await database.SaveChangesAsync();
            return Error(
                "L’envoi du code a échoué. Vérifiez la configuration email puis réessayez après 60 secondes.",
                503
            );
        }

        return Results.Ok(
            new
            {
                challengeId = challenge.Id,
                expiresAt = challenge.ExpiresAt,
                delivery = emailDelivery.IsDemo ? "local" : "email",
            }
        );
    }

    [HttpPost("/api/auth/verify")]
    public async Task<IResult> VerifyCode(
        [FromBody] VerifyCode request,
        [FromServices] ApplicationDbContext database,
        [FromServices] DevInbox inbox,
        [FromServices] AccountPasswords passwords,
        [FromServices] Connections connections,
        [FromServices] OtpHasher otp
    )
    {
        var challenge = await database.Challenges.FindAsync(request.ChallengeId);

        if (
            challenge is null
            || challenge.Purpose is not ("register" or "reset")
            || challenge.Used
            || challenge.ExpiresAt <= Security.UtcNow
            || challenge.Attempts >= 5
        )
        {
            return Error("Code expiré ou invalide.", 400);
        }

        if (!AccountPasswords.IsAllowed(request.Password, challenge.Email))
        {
            return Error(
                "Choisissez un mot de passe moins courant, de 6 à 128 caractères, différent de votre adresse."
            );
        }

        if (!await ConsumeCodeAsync(challenge, request.Code, database, otp, inbox))
        {
            return Error("Code expiré ou invalide.");
        }

        var account = await database.Accounts.SingleOrDefaultAsync(x => x.Email == challenge.Email);

        if (challenge.Purpose == "reset")
        {
            if (account is null || account.Email != challenge.Email)
            {
                await database.SaveChangesAsync();
                return Error("Aucun compte associé à cette adresse. Choisissez Créer un compte.");
            }

            passwords.SetPassword(account, request.Password);
            var sessions = await database.Sessions.Where(s => s.UserId == account.Id).ToListAsync();
            database.Sessions.RemoveRange(sessions);
            database.PairRequests.RemoveRange(
                await database.PairRequests.Where(p => p.UserId == account.Id).ToListAsync()
            );
            // Consume the challenge, replace the hash and revoke access in one transaction.
            await database.SaveChangesAsync();
            foreach (var session in sessions)
            {
                connections.Revoke(session.Id);
            }

            return Results.NoContent();
        }

        if (account is not null)
        {
            await database.SaveChangesAsync();
            return Error(
                "Compte existant. Utilisez « Mot de passe oublié » pour définir un mot de passe.",
                409
            );
        }

        account = new Account
        {
            Email = challenge.Email,
            Handle = "nouveau-" + Guid.NewGuid().ToString("N"),
            CreatedAt = Security.UtcNow,
        };
        passwords.SetPassword(account, request.Password);
        database.Accounts.Add(account);
        return await StartSessionAsync(database, account);
    }

    private static async Task<bool> ConsumeCodeAsync(
        LoginChallenge challenge,
        string code,
        ApplicationDbContext database,
        OtpHasher otp,
        DevInbox inbox
    )
    {
        challenge.Attempts++;

        if (
            code is null
            || code.Length != 5
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(challenge.CodeHash),
                Encoding.ASCII.GetBytes(otp.Hash(challenge.Id, code))
            )
        )
        {
            await database.SaveChangesAsync();

            return false;
        }

        challenge.Used = true;
        inbox.Remove(challenge.Id);

        return true;
    }

    [HttpPost("/api/account/vault/reset")]
    public async Task<IResult> ResetVaultAsync(
        [FromBody] ResetVault request,
        [FromServices] ApplicationDbContext database,
        [FromServices] DevInbox inbox,
        [FromServices] Connections connections,
        [FromServices] OtpHasher otp,
        [FromServices] IHubContext<ChatHub> hub
    )
    {
        var userId = Security.GetCurrentUserId(HttpContext);
        var sessionId = Security.GetCurrentSessionId(HttpContext);
        var account = (await database.Accounts.FindAsync(userId))!;
        if (
            !request.ConfirmLoss
            || account.PublicKey.Length == 0
            || account.KeyVersion != request.KeyVersion
            || account.PublicKey == request.PublicKey
            || account.KeyBackup == request.KeyBackup
            || !Security.IsArmoredPayload(request.PublicKey, "PUBLIC KEY BLOCK", 16000)
            || !Security.IsArmoredPayload(request.KeyBackup, "PRIVATE KEY BLOCK", 24000)
        )
        {
            return Error("Confirmez la perte d’accès et préparez un nouveau coffre valide.");
        }
        var challenge = await database.Challenges.FindAsync(request.ChallengeId);
        if (
            challenge is null
            || challenge.Email != account.Email
            || !challenge.CanVerify("vault", sessionId, Security.UtcNow)
            || !await ConsumeCodeAsync(challenge, request.Code, database, otp, inbox)
        )
        {
            return Error(
                "Code expiré ou invalide. Utilisez le code de réinitialisation du coffre sur ce navigateur."
            );
        }

        database.PreviousKeys.Add(
            new PreviousKey
            {
                UserId = userId,
                Version = account.KeyVersion,
                PublicKey = account.PublicKey,
            }
        );
        account.KeyVersion++;
        account.PublicKey = request.PublicKey;
        account.KeyBackup = request.KeyBackup;
        account.BackupAt = Security.UtcNow;
        var otherSessions = await database
            .Sessions.Where(s => s.UserId == userId && s.Id != sessionId)
            .ToListAsync();
        database.Sessions.RemoveRange(otherSessions);
        database.PairRequests.RemoveRange(
            await database.PairRequests.Where(p => p.UserId == userId).ToListAsync()
        );
        foreach (
            var pending in await database
                .Challenges.Where(c => c.Email == account.Email && !c.Used)
                .ToListAsync()
        )
        {
            pending.Used = true;
            inbox.Remove(pending.Id);
        }

        // The code, new keys and revocations commit together. Only the old public key is archived.
        await database.SaveChangesAsync();
        foreach (var session in otherSessions)
        {
            connections.Revoke(session.Id);
        }
        var conversations = await database
            .Conversations.Where(c => (c.A == userId || c.B == userId) && c.Status == "Accepted")
            .ToListAsync();
        foreach (var conversation in conversations)
        {
            await NotifyConversationChangedAsync(database, hub, conversation.Id);
        }
        return Results.NoContent();
    }

    private async Task<IResult> StartSessionAsync(ApplicationDbContext database, Account account)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        var session = new DeviceSession
        {
            UserId = account.Id,
            TokenHash = Security.Hash(token),
            Label = BrowserLabel(Request.Headers.UserAgent.ToString()),
            CreatedAt = Security.UtcNow,
            RenewedAt = Security.UtcNow,
            ExpiresAt = Security.UtcNow.AddSeconds(Security.SessionLifetimeSeconds),
        };
        database.Sessions.Add(session);

        await database.SaveChangesAsync();
        Security.SetCookie(HttpContext, token, session.ExpiresAt);

        return Results.Ok(new { userId = account.Id });
    }

    private static string BrowserLabel(string agent)
    {
        if (agent.Contains("Edg/") || agent.Contains("EdgA/") || agent.Contains("EdgiOS/"))
        {
            return "Edge";
        }
        if (agent.Contains("Firefox/") || agent.Contains("FxiOS/"))
        {
            return "Firefox";
        }
        if (agent.Contains("Chrome/") || agent.Contains("CriOS/"))
        {
            return "Chrome";
        }
        return agent.Contains("Safari/") ? "Safari" : "Navigateur";
    }
}
