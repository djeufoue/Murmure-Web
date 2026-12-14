using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Murmure.Api.Services;

public sealed class AccountPasswords
{
    private readonly PasswordHasher<Account> hasher = new(
        Options.Create(new PasswordHasherOptions { IterationCount = 220_000 })
    );
    private readonly Account dummy = new();

    public AccountPasswords()
    {
        // Do the same expensive verification for unknown and pre-migration accounts.
        dummy.PasswordHash = hasher.HashPassword(dummy, Guid.NewGuid().ToString());
    }

    public static bool IsAllowed(string? password, string email)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length > 256)
        {
            return false;
        }

        var normalized = password.Normalize();
        if (normalized.EnumerateRunes().Count() is < 6 or > 128)
        {
            return false;
        }

        var candidate = normalized.Trim().ToLowerInvariant();
        return candidate != email
            && candidate != email.Split('@')[0]
            && candidate
                is not (
                    "123456"
                    or "654321"
                    or "012345"
                    or "1234567"
                    or "12345678"
                    or "123456789"
                    or "1234567890"
                    or "password"
                    or "motdepasse"
                    or "murmure"
                    or "123456789012345"
                    or "1234567890123456"
                    or "password123456789"
                    or "motdepasse123456"
                    or "murmure123456789"
                )
            && candidate.Distinct().Take(2).Count() > 1;
    }

    public void SetPassword(Account account, string password)
    {
        account.PasswordHash = hasher.HashPassword(account, password.Normalize());
        ClearFailures(account);
    }

    public bool TryLogin(Account? account, string password, DateTimeOffset now)
    {
        var target =
            account?.PasswordHash is null || account.LoginBlockedUntil > now ? dummy : account;
        var result = hasher.VerifyHashedPassword(
            target,
            target.PasswordHash!,
            password.Normalize()
        );
        if (target == dummy)
        {
            return false;
        }
        if (result == PasswordVerificationResult.Failed)
        {
            if (++target.FailedLogins >= 5)
            {
                target.LoginBlockedUntil = now.AddMinutes(5);
                target.FailedLogins = 0;
            }
            return false;
        }
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            SetPassword(target, password);
        }
        ClearFailures(target);
        return true;
    }

    private static void ClearFailures(Account account)
    {
        account.FailedLogins = 0;
        account.LoginBlockedUntil = null;
    }
}
