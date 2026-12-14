using Murmure.Api.Models;
using Xunit;

namespace Murmure.Api.Tests;

public sealed class VaultChallengeTests
{
    [Fact]
    public void VaultCodeRequiresCorrectPurposeSessionAndLifetime()
    {
        var now = DateTimeOffset.UtcNow;
        var challenge = new LoginChallenge
        {
            Purpose = "vault",
            SessionId = "one",
            ExpiresAt = now.AddMinutes(10),
        };
        Assert.True(challenge.CanVerify("vault", "one", now));
        Assert.False(challenge.CanVerify("reset", "one", now));
        Assert.False(challenge.CanVerify("vault", "two", now));
        Assert.False(challenge.CanVerify("vault", "one", challenge.ExpiresAt));
        challenge.Attempts = 5;
        Assert.False(challenge.CanVerify("vault", "one", now));
        challenge.Attempts = 0;
        challenge.Used = true;
        Assert.False(challenge.CanVerify("vault", "one", now));
    }
}
