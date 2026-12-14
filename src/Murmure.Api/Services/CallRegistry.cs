namespace Murmure.Api.Services;

// Single server. All transitions are atomic; no SDP, candidates or media retained.
public sealed class CallRegistry(TimeProvider clock)
{
    public sealed record Call(
        Guid Id,
        string ConversationId,
        string Caller,
        string Receiver,
        string Origin,
        bool Video,
        DateTimeOffset StartedAt,
        int CallerVersion,
        int ReceiverVersion
    )
    {
        public string? Answerer { get; set; }
        public int Round { get; set; }
        public bool AwaitingAnswer { get; set; }
        public int Signals { get; set; }
        public DateTimeOffset Limit { get; set; } = StartedAt.AddSeconds(40);
        public DateTimeOffset? ConnectedAt { get; set; }
        public CallRecord? Summary { get; set; }

        public CallSignal Event(string action) => new(ConversationId, Id, action, Video);
    }

    public record Delivery(
        string Result,
        string? Target = null,
        bool Group = false,
        Call? Call = null
    );

    private readonly Lock gate = new();
    private readonly Dictionary<Guid, Call> active = [];
    private readonly Dictionary<string, Queue<DateTimeOffset>> invitations = [];
    private readonly Dictionary<Guid, DateTimeOffset> recent = [];

    public Delivery Apply(
        Conversation conversation,
        string user,
        string connection,
        CallSignal signal,
        int callerVersion = 0,
        int receiverVersion = 0
    )
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (
                conversation.Id != signal.ConversationId
                || conversation.Status != "Accepted"
                || (conversation.A != user && conversation.B != user)
                || signal.Id == Guid.Empty
            )
            {
                return new("forbidden");
            }
            if (signal.Action == "invite")
            {
                var peer = conversation.A == user ? conversation.B : conversation.A;
                if (active.TryGetValue(signal.Id, out var duplicate))
                {
                    return new(
                        duplicate.Origin == connection
                        && duplicate.ConversationId == conversation.Id
                            ? "ok"
                            : "busy"
                    );
                }
                if (recent.ContainsKey(signal.Id))
                {
                    return new("expired");
                }
                if (!invitations.TryGetValue(user, out var times))
                {
                    invitations[user] = times = new();
                }
                while (times.TryPeek(out var time) && time <= now.AddMinutes(-1))
                {
                    times.Dequeue();
                }
                if (times.Count >= 5)
                {
                    return new("limited");
                }
                times.Enqueue(now);
                if (
                    active.Values.Any(c =>
                        c.Caller == user
                        || c.Receiver == user
                        || c.Caller == peer
                        || c.Receiver == peer
                    )
                )
                {
                    return new("busy");
                }
                var call = new Call(
                    signal.Id,
                    conversation.Id,
                    user,
                    peer,
                    connection,
                    signal.Video,
                    now,
                    callerVersion,
                    receiverVersion
                );
                active.Add(call.Id, call);
                return new("ok", peer, true, call);
            }
            if (
                !active.TryGetValue(signal.Id, out var current)
                || current.ConversationId != conversation.Id
                || current.Limit <= now
            )
            {
                return new("expired");
            }
            var caller = user == current.Caller;
            if (
                caller
                    ? current.Origin != connection
                    : user != current.Receiver
                        || (current.Answerer != null && current.Answerer != connection)
            )
            {
                return new("forbidden");
            }
            if (current.Answerer == null)
            {
                if (!caller && signal.Action == "accept")
                {
                    current.Answerer = connection;
                    current.Limit = now.AddSeconds(40);
                    return new("ok", current.Origin, false, current);
                }
                if (signal.Action != (caller ? "cancel" : "reject"))
                {
                    return new("invalid");
                }
                Remove(current, declined: !caller);
                return new("ok", caller ? current.Receiver : current.Origin, caller, current);
            }
            var target = caller ? current.Answerer : current.Origin;
            switch (signal.Action)
            {
                case "accept" when !caller:
                    return new("ok");
                case "connected" when current.Round > 0 && !current.AwaitingAnswer:
                    // Confirm actual inbound media, not merely an accepted invitation.
                    current.ConnectedAt ??= now;
                    return new("ok");
                case "hangup":
                case "cancel" when caller:
                    Remove(current);
                    return new("ok", target, false, current);
                case "offer" when caller && !current.AwaitingAnswer && current.Round < 5:
                    current.Round++;
                    current.AwaitingAnswer = true;
                    break;
                case "answer" when !caller && current.AwaitingAnswer:
                    current.AwaitingAnswer = false;
                    current.Limit = now.AddHours(2);
                    break;
                case "ice" when current.Round > 0:
                    break;
                case "camera" when current.Video:
                    break;
                default:
                    return new("invalid");
            }
            if (++current.Signals > 300)
            {
                return new("limited");
            }
            return new("ok", target, false, current);
        }
    }

    private void Remove(Call call, bool declined = false)
    {
        var end = clock.GetUtcNow();
        if (end > call.Limit)
        {
            end = call.Limit;
        }
        call.Summary = new CallRecord
        {
            ConversationId = call.ConversationId,
            CallerId = call.Caller,
            CallerVersion = call.CallerVersion,
            ReceiverVersion = call.ReceiverVersion,
            CreatedAt = call.StartedAt,
            Video = call.Video,
            Outcome =
                declined ? "declined"
                : call.Answerer == null ? "missed"
                : call.ConnectedAt == null ? "failed"
                : "completed",
            DurationSeconds = call.ConnectedAt is { } start
                ? Math.Max(1, (int)(end - start).TotalSeconds)
                : 0,
        };
        active.Remove(call.Id);
        recent[call.Id] = clock.GetUtcNow().AddMinutes(2);
    }

    public bool IsInCall(string connection)
    {
        lock (gate)
        {
            return active.Values.Any(c =>
                c.Answerer != null
                && c.Limit > clock.GetUtcNow()
                && (c.Origin == connection || c.Answerer == connection)
            );
        }
    }

    public Call? Pending(string receiver)
    {
        lock (gate)
        {
            return active.Values.FirstOrDefault(c =>
                c.Receiver == receiver && c.Answerer == null && c.Limit > clock.GetUtcNow()
            );
        }
    }

    public Call[] End(string? connection = null, string? conversation = null)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            var ended = active
                .Values.Where(c =>
                    connection != null ? c.Origin == connection || c.Answerer == connection
                    : conversation != null ? c.ConversationId == conversation
                    : c.Limit <= now
                )
                .ToArray();
            foreach (var call in ended)
            {
                Remove(call);
            }
            if (connection == null && conversation == null)
            {
                foreach (var id in recent.Where(x => x.Value <= now).Select(x => x.Key).ToArray())
                {
                    recent.Remove(id);
                }
                foreach (
                    var user in invitations
                        .Where(x => x.Value.Last() <= now.AddMinutes(-1))
                        .Select(x => x.Key)
                        .ToArray()
                )
                {
                    invitations.Remove(user);
                }
            }
            return ended;
        }
    }
}
