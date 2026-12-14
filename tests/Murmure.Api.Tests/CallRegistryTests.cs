using Murmure.Api.DTOs;
using Murmure.Api.Models;
using Murmure.Api.Services;
using Xunit;

namespace Murmure.Api.Tests;

public class CallRegistryTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Clock clock = new();
    private readonly CallRegistry calls;
    private readonly Conversation chat = new()
    {
        A = "alice",
        B = "bob",
        Status = "Accepted",
    };
    private readonly Guid id = Guid.NewGuid();

    public CallRegistryTests()
    {
        calls = new(clock);
    }

    private string Act(
        string action,
        string user = "alice",
        string connection = "a",
        Guid? other = null
    ) => calls.Apply(chat, user, connection, new CallSignal(chat.Id, other ?? id, action)).Result;

    [Fact]
    public void OnlyAcceptedParticipantsCanInvite()
    {
        Assert.Equal("forbidden", Act("invite", "eve"));
        chat.Status = "Pending";
        Assert.Equal("forbidden", Act("invite"));
        chat.Status = "Blocked";
        Assert.Equal("forbidden", Act("invite"));
    }

    [Fact]
    public void OneCallOneDeviceAndOneOffer()
    {
        Assert.Equal("ok", Act("invite"));
        Assert.Equal("busy", Act("invite", "bob", "b", Guid.NewGuid()));
        Assert.Equal("invalid", Act("offer"));
        Assert.Equal("invalid", Act("accept"));
        Assert.Equal("forbidden", Act("accept", "eve", "b"));
        Assert.Equal("ok", Act("accept", "bob", "b"));
        Assert.Equal("forbidden", Act("accept", "bob", "b2"));
        Assert.Equal("invalid", Act("answer", "bob", "b"));
        Assert.Equal("ok", Act("offer"));
        Assert.Equal("invalid", Act("offer"));
        Assert.Equal("ok", Act("ice", "bob", "b"));
        Assert.Equal("ok", Act("answer", "bob", "b"));
        Assert.Equal("forbidden", Act("hangup", "alice", "a2"));
        Assert.Empty(calls.End(connection: "b2"));
        Assert.Single(calls.End(connection: "b"));
        Assert.Equal("expired", Act("ice"));
    }

    [Fact]
    public void ExpiredAndCancelledInvitationsCannotReopen()
    {
        Assert.Equal("ok", Act("invite"));
        Assert.NotNull(calls.Pending("bob"));
        clock.Now = clock.Now.AddSeconds(41);
        Assert.Null(calls.Pending("bob"));
        Assert.Equal("expired", Act("accept", "bob", "b"));
        Assert.Single(calls.End());
        Assert.Equal("expired", Act("invite"));
        var other = Guid.NewGuid();
        Assert.Equal("ok", Act("invite", other: other));
        Assert.Equal("ok", Act("cancel", other: other));
        Assert.Equal("expired", Act("accept", "bob", "b", other));
    }

    [Fact]
    public void BlockingStopsSignals()
    {
        Act("invite");
        Act("accept", "bob", "b");
        chat.Status = "Blocked";
        Assert.Equal("forbidden", Act("offer"));
        Assert.Single(calls.End(conversation: chat.Id));
    }

    [Fact]
    public void RapidInvitationsAreLimited()
    {
        for (int i = 0; i < 5; i++)
        {
            var other = Guid.NewGuid();
            Assert.Equal("ok", Act("invite", other: other));
            Assert.Equal("ok", Act("reject", "bob", "b", other));
        }
        Assert.Equal("limited", Act("invite"));
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal("ok", Act("invite"));
    }

    [Theory]
    [InlineData("cancel", "missed")]
    [InlineData("disconnect", "missed")]
    [InlineData("timeout", "missed")]
    [InlineData("reject", "declined")]
    [InlineData("failure", "failed")]
    public void TerminalEventIsRecordedOnlyOnce(string action, string expected)
    {
        var call = calls
            .Apply(chat, "alice", "a", new CallSignal(chat.Id, id, "invite", true), 3, 4)
            .Call!;
        var start = clock.Now;
        clock.Now = clock.Now.AddSeconds(5);
        switch (action)
        {
            case "timeout":
                clock.Now = clock.Now.AddSeconds(40);
                calls.End();
                break;
            case "disconnect":
                calls.End(connection: "a");
                break;
            case "failure":
                Act("accept", "bob", "b");
                Act("hangup");
                break;
            case "reject":
                Act("reject", "bob", "b");
                break;
            default:
                Act("cancel");
                break;
        }
        var history = Assert.IsType<CallRecord>(call.Summary);
        Assert.Equal(expected, history.Outcome);
        Assert.Equal(0, history.DurationSeconds);
        Assert.True(history.Video);
        Assert.Equal(start, history.CreatedAt);
        Assert.Equal(3, history.CallerVersion);
        Assert.Equal(4, history.ReceiverVersion);
        Assert.NotEqual(id, history.Id);
        Assert.Equal("expired", Act("hangup"));
        Assert.Empty(calls.End(connection: "a"));
        Assert.Same(history, call.Summary);
    }

    [Fact]
    public void DurationExcludesRingingAndIsNotResetOnReconnection()
    {
        var call = calls.Apply(chat, "alice", "a", new CallSignal(chat.Id, id, "invite")).Call!;
        clock.Now = clock.Now.AddSeconds(20);
        Act("accept", "bob", "b");
        Assert.Equal("invalid", Act("connected"));
        Act("offer");
        Act("answer", "bob", "b");
        clock.Now = clock.Now.AddSeconds(3);
        Assert.Equal("ok", Act("connected", "bob", "b"));
        clock.Now = clock.Now.AddMinutes(2);
        Act("connected");
        clock.Now = clock.Now.AddMinutes(5);
        Act("hangup", "bob", "b");
        Assert.Equal("completed", call.Summary!.Outcome);
        Assert.Equal(420, call.Summary.DurationSeconds);
    }
}
