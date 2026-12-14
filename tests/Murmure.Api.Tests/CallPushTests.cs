using Murmure.Api.DTOs;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public class CallPushTests
{
    [Fact]
    public void PersistConsentAcrossRestartAndRemoveItOnRevocation()
    {
        var folder = Directory.CreateTempSubdirectory("murmure-push-");
        try
        {
            var address = new CallSubscription(
                "https://web.push.apple.com/test-device",
                "public",
                "auth"
            );
            var store = new CallPushStore(folder.FullName);
            var original = new CallPushStore.Entry("session", "alice", address);
            store.Register(original);
            store.Register(original);
            Assert.DoesNotContain(
                "test-device",
                File.ReadAllText(Path.Combine(folder.FullName, "push-subscriptions.bin"))
            );
            var restored = new CallPushStore(folder.FullName);
            Assert.Equal(original, Assert.Single(restored.ForUser("alice")));
            Assert.Empty(restored.ForUser("bob"));
            restored.Register(new("second", "bob", address));
            Assert.Empty(restored.ForUser("alice"));
            var next = new CallPushStore.Entry(
                "second",
                "bob",
                address with
                {
                    Endpoint = address.Endpoint + "-new",
                }
            );
            restored.Register(next);
            restored.Forget("second", new("second", "bob", address));
            Assert.Equal(next, Assert.Single(restored.ForUser("bob")));
            new Connections(restored).Revoke("second");
            Assert.Empty(new CallPushStore(folder.FullName).ForUser("bob"));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData("https://web.push.apple.com/example", true)]
    [InlineData("https://fcm.googleapis.com/example", true)]
    [InlineData("https://push.apple.com.example.org/push", false)]
    [InlineData("https://127.0.0.1/private", false)]
    [InlineData("https://fcm.googleapis.com@localhost/private", false)]
    [InlineData("http://web.push.apple.com/example", false)]
    [InlineData("https://web.push.apple.com:8443/example", false)]
    public void OnlyTrustedPushServices(string address, bool allowed)
    {
        Assert.Equal(allowed, CallPush.Allowed(address));
    }
}
