using Murmure.Api.DTOs;
using Murmure.Api.Models;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public class BackgroundCallTests
{
    [Fact]
    public void StaleTabIsIsolatedButRevocationStillClosesTheCall()
    {
        var tabs = new Connections();
        bool oldClosed = false,
            liveClosed = false;
        tabs.Add("old", "alice", "shared", () => oldClosed = true);
        tabs.Add("live", "alice", "shared", () => liveClosed = true);
        tabs.DisconnectIfIdle("old", Security.UtcNow);
        Assert.True(oldClosed);
        Assert.False(liveClosed);
        tabs.DisconnectIfIdle("live", Security.UtcNow.AddSeconds(-45));
        Assert.False(liveClosed);
        tabs.Revoke("shared");
        Assert.True(liveClosed);
    }

    [Fact]
    public void OnlyAcceptedParticipantsUseTransportTimeout()
    {
        var calls = new CallRegistry(TimeProvider.System);
        var chat = new Conversation
        {
            A = "alice",
            B = "bob",
            Status = "Accepted",
        };
        var invite = new CallSignal(chat.Id, Guid.NewGuid(), "invite");
        calls.Apply(chat, "alice", "a", invite);
        Assert.False(calls.IsInCall("a"));
        calls.Apply(chat, "bob", "b", invite with { Action = "accept" });
        Assert.True(calls.IsInCall("a"));
        Assert.True(calls.IsInCall("b"));
        Assert.False(calls.IsInCall("other"));
        calls.End(conversation: chat.Id);
        Assert.False(calls.IsInCall("a"));
        Assert.False(calls.IsInCall("b"));
    }
}
