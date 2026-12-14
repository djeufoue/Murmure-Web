using Murmure.Api.Models;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public sealed class AccountPasswordsTests
{
    [Fact]
    public void Policy_CountsUnicodeCharactersAndRejectsWeakChoices()
    {
        const string email = "alice@example.test";
        Assert.False(AccountPasswords.IsAllowed(email, email));
        Assert.False(AccountPasswords.IsAllowed("123456", email));
        Assert.False(AccountPasswords.IsAllowed("05379", email));
        Assert.True(AccountPasswords.IsAllowed("053798", email));
        Assert.True(AccountPasswords.IsAllowed("cerise", email));
        Assert.False(AccountPasswords.IsAllowed(new string('a', 6), email));
        Assert.False(AccountPasswords.IsAllowed(new string('a', 4) + "🌿", email));
        Assert.True(AccountPasswords.IsAllowed(new string('a', 5) + "🌿", email));
        Assert.True(AccountPasswords.IsAllowed(new string('a', 127) + "🌿", email));
        Assert.False(AccountPasswords.IsAllowed(new string('a', 128) + "🌿", email));
    }

    [Fact]
    public void LegacyAndMissingAccountsCannotLoginUntilPasswordIsSet()
    {
        var passwords = new AccountPasswords();
        var input = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        Assert.False(passwords.TryLogin(null, input, now));
        Assert.False(passwords.TryLogin(new Account(), input, now));
    }

    [Fact]
    public void HashesAreSaltedAndLoginResumesAfterCooldown()
    {
        var passwords = new AccountPasswords();
        var account = new Account();
        var other = new Account();
        var input = Guid.NewGuid().ToString();
        var now = DateTimeOffset.UtcNow;
        passwords.SetPassword(account, input);
        passwords.SetPassword(other, input);
        Assert.True(account.PasswordHash != input && account.PasswordHash != other.PasswordHash);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.False(passwords.TryLogin(account, input + "x", now));
        }
        Assert.False(passwords.TryLogin(account, input, now.AddMinutes(4)));
        Assert.True(passwords.TryLogin(account, input, now.AddMinutes(5)));
        Assert.Null(account.LoginBlockedUntil);
        Assert.Equal(0, account.FailedLogins);
    }
}
